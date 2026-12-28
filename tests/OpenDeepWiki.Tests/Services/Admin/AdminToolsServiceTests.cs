using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using OpenDeepWiki.EFCore;
using OpenDeepWiki.Entities;
using OpenDeepWiki.Services.Admin;
using OpenDeepWiki.Services.AI;
using Xunit;

namespace OpenDeepWiki.Tests.Services.Admin;

public class AdminToolsServiceTests
{
    [Fact]
    public async Task DiscoverAiModelsAsync_ParsesExplicitAndAliasPrices()
    {
        await using var context = CreateContext();
        var provider = CreateProvider();
        context.AiProviderConfigs.Add(provider);
        await context.SaveChangesAsync();

        using var handler = new StubHttpMessageHandler("""
            {
              "data": [
                {
                  "id": "model-a",
                  "name": "Model A",
                  "inputPrice": 1.2,
                  "outputPrice": 3.4,
                  "cacheHitPrice": 0.5,
                  "cacheCreationPrice": 0.25
                },
                {
                  "id": "model-b",
                  "promptPrice": 2.5,
                  "completionPrice": 5.5
                }
              ]
            }
            """);
        var service = CreateService(context, handler);

        var models = await service.DiscoverAiModelsAsync(provider.Id);

        var explicitPriceModel = Assert.Single(models, model => model.ModelId == "model-a");
        Assert.Equal("Model A", explicitPriceModel.Name);
        Assert.Equal(1.2m, explicitPriceModel.InputTokenPrice);
        Assert.Equal(3.4m, explicitPriceModel.OutputTokenPrice);
        Assert.Equal(0.5m, explicitPriceModel.CacheHitTokenPrice);
        Assert.Equal(0.25m, explicitPriceModel.CacheCreationTokenPrice);

        var aliasPriceModel = Assert.Single(models, model => model.ModelId == "model-b");
        Assert.Equal(2.5m, aliasPriceModel.InputTokenPrice);
        Assert.Equal(5.5m, aliasPriceModel.OutputTokenPrice);
        Assert.Null(aliasPriceModel.CacheHitTokenPrice);
        Assert.Null(aliasPriceModel.CacheCreationTokenPrice);
    }

    [Fact]
    public async Task DiscoverAiModelsAsync_SupportsStringListsAndMissingPrices()
    {
        await using var context = CreateContext();
        var provider = CreateProvider();
        context.AiProviderConfigs.Add(provider);
        await context.SaveChangesAsync();

        using var handler = new StubHttpMessageHandler("""
            [
              "model-a",
              { "id": "model-b" },
              "model-a"
            ]
            """);
        var service = CreateService(context, handler);

        var models = await service.DiscoverAiModelsAsync(provider.Id);

        Assert.Equal(2, models.Count);
        Assert.All(models, model =>
        {
            Assert.Null(model.InputTokenPrice);
            Assert.Null(model.OutputTokenPrice);
            Assert.Null(model.CacheHitTokenPrice);
            Assert.Null(model.CacheCreationTokenPrice);
        });
    }

    [Theory]
    [InlineData("xindu", "   ")]
    [InlineData("openai", null)]
    public async Task DiscoverAiModelsAsync_RejectsMissingApiKeyBeforeNetwork(string name, string? apiKey)
    {
        await using var context = CreateContext();
        var provider = CreateProvider();
        provider.Name = name;
        provider.IsBuiltIn = true;
        provider.ApiKey = apiKey;
        context.AiProviderConfigs.Add(provider);
        await context.SaveChangesAsync();

        using var handler = new StubHttpMessageHandler("{\"data\":[]}");
        var service = CreateService(context, handler);

        Assert.False(Assert.Single(await service.GetAiProvidersAsync()).HasApiKey);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.DiscoverAiModelsAsync(provider.Id));

        Assert.Contains("API key", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, handler.CallCount);
    }

    [Theory]
    [InlineData("ollama", true, "ApiKey")]
    [InlineData("self-hosted", false, "ApiKey")]
    [InlineData("xindu", false, "ApiKey")]
    [InlineData("xindu", true, "None")]
    [InlineData("xindu", true, "OAuth")]
    [InlineData("xindu", true, "Channel")]
    public async Task DiscoverAiModelsAsync_AllowsKeylessDiscoveryWhenNoApiKeyIsRequired(
        string name, bool isBuiltIn, string authType)
    {
        await using var context = CreateContext();
        var provider = CreateProvider();
        provider.Name = name;
        provider.IsBuiltIn = isBuiltIn;
        provider.AuthType = authType;
        provider.ApiKey = null;
        context.AiProviderConfigs.Add(provider);
        await context.SaveChangesAsync();

        using var handler = new StubHttpMessageHandler("""{"data":[{"id":"local-model"}]}""");
        var service = CreateService(context, handler);

        var models = await service.DiscoverAiModelsAsync(provider.Id);

        Assert.Equal("local-model", Assert.Single(models).ModelId);
        Assert.Equal(1, handler.CallCount);
        Assert.Null(handler.LastAuthorization);
    }

    [Theory]
    [InlineData("gpt-6.3-astra", "OpenAIResponses", "/v1/responses")]
    [InlineData("claude-opus-5-6", "OpenAI", "/v1/chat/completions")]
    [InlineData("gemini-4-argon", "OpenAI", "/v1/chat/completions")]
    public async Task TestAiProviderConnectivityAsync_UsesConfiguredModelProtocol(
        string modelId,
        string modelProviderType,
        string expectedPath)
    {
        await using var context = CreateContext();
        var provider = CreateProvider();
        provider.Name = "xindu";
        provider.DisplayName = "Xindu";
        provider.BaseUrl = "https://xindu.xyz/v1";
        provider.ApiKey = "xindu-key";
        context.AiProviderConfigs.Add(provider);
        context.AiModelConfigs.Add(new AiModelConfig
        {
            Id = Guid.NewGuid().ToString(),
            ProviderId = provider.Id,
            ModelId = modelId,
            Name = modelId,
            ModelType = "chat",
            ProviderType = modelProviderType,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        using var handler = new StubHttpMessageHandler("{}");
        var service = CreateService(context, handler);

        var result = await service.TestAiProviderConnectivityAsync(
            provider.Id,
            new() { ModelId = modelId });

        Assert.True(result.Success);
        Assert.Equal(expectedPath, handler.LastRequestUri?.AbsolutePath);
        Assert.Equal("Bearer xindu-key", handler.LastAuthorization);
    }

    private static AdminToolsService CreateService(IContext context, HttpMessageHandler handler)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Skills:BasePath"] = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))
            })
            .Build();

        return new AdminToolsService(
            context,
            NullLogger<AdminToolsService>.Instance,
            configuration,
            new StubHttpClientFactory(handler),
            new AiProviderPresetCatalog());
    }

    private static TestDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var context = new TestDbContext(options);
        context.Database.EnsureCreated();
        return context;
    }

    private static AiProviderConfig CreateProvider()
    {
        return new AiProviderConfig
        {
            Id = Guid.NewGuid().ToString(),
            Name = "test-provider",
            DisplayName = "Test Provider",
            ProviderType = "OpenAI",
            BaseUrl = "https://provider.example/v1",
            ApiKey = "test-key",
            SupportsModelDiscovery = true,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
    }

    private sealed class TestDbContext(DbContextOptions<TestDbContext> options)
        : MasterDbContext(options);

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class StubHttpMessageHandler(string responseBody) : HttpMessageHandler
    {
        public int CallCount { get; private set; }
        public Uri? LastRequestUri { get; private set; }
        public string? LastAuthorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            LastRequestUri = request.RequestUri;
            LastAuthorization = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody)
            });
        }
    }
}
