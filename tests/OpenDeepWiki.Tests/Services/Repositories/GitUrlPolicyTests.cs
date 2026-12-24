using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OpenDeepWiki.Entities;
using OpenDeepWiki.Services.Repositories;
using Xunit;

namespace OpenDeepWiki.Tests.Services.Repositories;

public class GitUrlPolicyTests
{
    private const string Url = "https://git.example.org/team/repo.git";
    private static readonly IPAddress PublicAddress = IPAddress.Parse("93.184.216.34");

    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("127.0.0.1")]
    [InlineData("10.1.2.3")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.1.2")]
    [InlineData("169.254.1.2")]
    [InlineData("100.64.0.1")]
    [InlineData("224.0.0.1")]
    [InlineData("::")]
    [InlineData("::1")]
    [InlineData("::ffff:10.1.2.3")]
    [InlineData("fd12::1")]
    [InlineData("fe80::1")]
    [InlineData("ff02::1")]
    public async Task ResolveAsync_RejectsEntireDnsResultIfAnyAddressIsBlocked(string blockedAddress)
    {
        var policy = new GitUrlPolicy(new(), (_, _) => Task.FromResult<IPAddress[]>([PublicAddress, IPAddress.Parse(blockedAddress)]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ResolveAsync(Url, false));
    }

    [Fact]
    public async Task ResolveAsync_FailsClosedOnEmptyOrFailedDns()
    {
        var empty = new GitUrlPolicy(new(), (_, _) => Task.FromResult<IPAddress[]>([]));
        var failed = new GitUrlPolicy(new(), (_, _) => throw new SocketException());
        await Assert.ThrowsAsync<InvalidOperationException>(() => empty.ResolveAsync(Url, false));
        await Assert.ThrowsAsync<InvalidOperationException>(() => failed.ResolveAsync(Url, false));
    }

    [Fact]
    public async Task ResolveAsync_AllowsPrivateAddressesOnlyForConfiguredOrigin()
    {
        var options = new RepositoryAnalyzerOptions { AllowedPrivateGitOrigins = ["https://git.example.org"] };
        var policy = new GitUrlPolicy(options, (_, _) => Task.FromResult<IPAddress[]>([IPAddress.Parse("10.1.2.3")]));
        await policy.ResolveAsync(Url, true);
        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ResolveAsync("http://git.example.org/team/repo.git", false));
        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ResolveAsync("https://git.example.org:8443/team/repo.git", false));
        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ResolveAsync("https://other.example.org/team/repo.git", false));
        var loopback = new GitUrlPolicy(options, (_, _) => Task.FromResult<IPAddress[]>([IPAddress.Loopback]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => loopback.ResolveAsync(Url, false));
    }

    [Fact]
    public async Task ResolveAsync_BindsValidatedTargetsWithoutRedirectsProxiesOrCertificateOverride()
    {
        var policy = new GitUrlPolicy(new(), (_, _) => Task.FromResult<IPAddress[]>([PublicAddress]));
        var remote = await policy.ResolveAsync(Url, true);
        Assert.Equal(PublicAddress, Assert.Single(remote.Addresses));
        using var handler = remote.CreateHandler();
        Assert.NotNull(handler.ConnectCallback);
        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseProxy);
        Assert.Null(handler.SslOptions.RemoteCertificateValidationCallback);
        await policy.ResolveAsync("http://git.example.org/demo.git", false);
        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ResolveAsync("http://git.example.org/demo.git", true));
    }

    [Fact]
    public async Task Analyzer_RechecksDnsBeforeWorkspaceOrHeadLookup()
    {
        var options = new RepositoryAnalyzerOptions { RepositoriesDirectory = Directory.CreateTempSubdirectory().FullName };
        var result = PublicAddress;
        var policy = new GitUrlPolicy(options, (_, _) => Task.FromResult<IPAddress[]>([result]));
        await policy.ResolveAsync(Url, false);
        result = IPAddress.Loopback;
        var analyzer = new RepositoryAnalyzer(Options.Create(options), NullLogger<RepositoryAnalyzer>.Instance, policy);
        var repository = new Repository { GitUrl = Url, OrgName = "team", RepoName = "repo" };
        await Assert.ThrowsAsync<InvalidOperationException>(() => analyzer.PrepareWorkspaceAsync(repository, "main"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => analyzer.GetRemoteBranchHeadCommitAsync(repository, "main"));
        Assert.Empty(Directory.EnumerateFileSystemEntries(options.RepositoriesDirectory));
        Directory.Delete(options.RepositoriesDirectory);
    }
}
