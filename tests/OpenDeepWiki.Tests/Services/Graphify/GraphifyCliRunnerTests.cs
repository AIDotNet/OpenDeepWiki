using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Net;
using System.Text;
using OpenDeepWiki.Agents;
using OpenDeepWiki.Entities;
using OpenDeepWiki.Models.Admin;
using OpenDeepWiki.Services.AI;
using OpenDeepWiki.Services.Admin;
using OpenDeepWiki.Services.Graphify;
using OpenDeepWiki.Services.Repositories;
using Xunit;

namespace OpenDeepWiki.Tests.Services.Graphify;

public class GraphifyCliRunnerTests
{
    [Fact]
    public async Task GenerateAsync_WithOpenAiOverrides_UsesPythonLauncherAndPassesApiKey()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var tempRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var workspace = Path.Combine(tempRoot, "workspace");
        var outputRoot = Path.Combine(tempRoot, "artifacts");
        var captureFile = Path.Combine(tempRoot, "capture.txt");
        Directory.CreateDirectory(workspace);

        var fakePython = Path.Combine(tempRoot, "fake-python.sh");
        await File.WriteAllTextAsync(fakePython, """
#!/usr/bin/env bash
{
  echo "CALL"
  for arg in "$@"; do
    echo "$arg"
  done
  echo "ENV_OPENAI_API_KEY=$OPENAI_API_KEY"
  echo "ENV_GRAPHIFY_OUT=$GRAPHIFY_OUT"
} >> "$GRAPHIFY_CAPTURE_FILE"

out=""
previous=""
for arg in "$@"; do
  if [ "$previous" = "--out" ]; then
    out="$arg"
  fi
  previous="$arg"
done

if [ -n "$out" ]; then
  mkdir -p "$out/graphify-out"
  echo '{"nodes":[],"edges":[]}' > "$out/graphify-out/graph.json"
  echo '{"communities":{"0":["a"],"1":["b"]}}' > "$out/graphify-out/.graphify_analysis.json"
  echo '# Report' > "$out/graphify-out/GRAPH_REPORT.md"
fi

previous=""
is_cluster_only=""
for arg in "$@"; do
  if [ "$arg" = "cluster-only" ]; then
    is_cluster_only="1"
  fi
  if [ "$previous" = "--graph" ]; then
    dir="$(dirname "$arg")"
    mkdir -p "$dir"
    echo '<html></html>' > "$dir/graph.html"
  fi
  previous="$arg"
done

if [ -n "$is_cluster_only" ]; then
  echo '# Report from cluster-only' > "$dir/GRAPH_REPORT.md"
fi
""");
        File.SetUnixFileMode(
            fakePython,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        try
        {
            Environment.SetEnvironmentVariable("GRAPHIFY_CAPTURE_FILE", captureFile);
            var runner = new GraphifyCliRunner(
                Options.Create(new GraphifyOptions
                {
                    PythonCommand = fakePython,
                    OutputRoot = outputRoot,
                    EnableLlmCommunityLabels = false,
                    TimeoutMinutes = 1
                }),
                NullLogger<GraphifyCliRunner>.Instance,
                new StubAiProviderResolver(),
                new StubAdminSettingsService());

            var result = await runner.GenerateAsync(new RepositoryWorkspace
            {
                WorkingDirectory = workspace,
                Organization = "owner",
                RepositoryName = "repo",
                BranchName = "main",
                CommitId = "commit"
            });

            var capture = await File.ReadAllTextAsync(captureFile);
            Assert.Contains("https://openai-compatible.example/v1", capture);
            Assert.Contains("ENV_OPENAI_API_KEY=test-openai-key", capture);
            Assert.Contains($"ENV_GRAPHIFY_OUT={Path.Combine(result.OutputRoot, "graphify-out")}", capture);
            Assert.Contains("--backend", capture);
            Assert.Contains("openai", capture);
            Assert.Contains("cluster-only", capture);
            Assert.True(File.Exists(result.GraphJsonPath));
            Assert.True(File.Exists(result.EntryFilePath));
            Assert.True(File.Exists(result.ReportPath));
            var labelsPath = Path.Combine(result.OutputRoot, "graphify-out", ".graphify_labels.json");
            var labels = await File.ReadAllTextAsync(labelsPath);
            Assert.Contains("\"0\": \"Community 0\"", labels);
            Assert.Contains("\"1\": \"Community 1\"", labels);
        }
        finally
        {
            Environment.SetEnvironmentVariable("GRAPHIFY_CAPTURE_FILE", null);
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    public static IEnumerable<object[]> LlmCommunityLabelResponseFormats()
    {
        yield return
        [
            """
            {"choices":[{"message":{"content":"{\"labels\":{\"0\":\"Tasklet Workflow\",\"1\":\"Arc Client\"}}"}}]}
            """
        ];
        yield return
        [
            """
            {"choices":[{"text":"{\"labels\":{\"0\":\"Tasklet Workflow\",\"1\":\"Arc Client\"}}"}]}
            """
        ];
        yield return
        [
            """
            {"content":"{\"labels\":{\"0\":\"Tasklet Workflow\",\"1\":\"Arc Client\"}}"}
            """
        ];
        yield return
        [
            """
            {"labels":{"0":"Tasklet Workflow","1":"Arc Client"}}
            """
        ];
        yield return
        [
            """
            {"content":"The labels are:\n```json\n{\"labels\":{\"0\":\"Tasklet Workflow\",\"1\":\"Arc Client\"}}\n```"}
            """
        ];
    }

    [Theory]
    [MemberData(nameof(LlmCommunityLabelResponseFormats))]
    public async Task GenerateAsync_WithOpenAiOverrides_UsesLlmCommunityLabels(string responseJson)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var tempRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var workspace = Path.Combine(tempRoot, "workspace");
        var outputRoot = Path.Combine(tempRoot, "artifacts");
        Directory.CreateDirectory(workspace);

        var fakePython = Path.Combine(tempRoot, "fake-python.sh");
        await File.WriteAllTextAsync(fakePython, """
#!/usr/bin/env bash
out=""
previous=""
for arg in "$@"; do
  if [ "$previous" = "--out" ]; then
    out="$arg"
  fi
  previous="$arg"
done

if [ -n "$out" ]; then
  mkdir -p "$out/graphify-out"
  cat > "$out/graphify-out/graph.json" <<'JSON'
{"nodes":[{"id":"tasklet_node","label":"ClaudeCodeTasklet","source_file":"app/src/tasklet.ts","file_type":"code"},{"id":"arc_node","label":"ArcClient","source_file":"app/src/arc/client.ts","file_type":"code"}],"links":[{"source":"tasklet_node","target":"arc_node"}]}
JSON
  echo '{"communities":{"0":["tasklet_node"],"1":["arc_node"]}}' > "$out/graphify-out/.graphify_analysis.json"
  echo '{"0":"Community 0","1":"Community 1"}' > "$out/graphify-out/.graphify_labels.json"
fi

previous=""
is_cluster_only=""
for arg in "$@"; do
  if [ "$arg" = "cluster-only" ]; then
    is_cluster_only="1"
  fi
  if [ "$previous" = "--graph" ]; then
    dir="$(dirname "$arg")"
    mkdir -p "$dir"
    echo '<html></html>' > "$dir/graph.html"
  fi
  previous="$arg"
done

if [ -n "$is_cluster_only" ]; then
  echo '# Report from cluster-only' > "$dir/GRAPH_REPORT.md"
fi
""");
        File.SetUnixFileMode(
            fakePython,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        try
        {
            using var httpClient = new HttpClient(new StubHttpMessageHandler(responseJson));
            var runner = new GraphifyCliRunner(
                Options.Create(new GraphifyOptions
                {
                    PythonCommand = fakePython,
                    OutputRoot = outputRoot,
                    TimeoutMinutes = 1
                }),
                NullLogger<GraphifyCliRunner>.Instance,
                new StubAiProviderResolver(),
                new StubAdminSettingsService(),
                httpClient);

            var result = await runner.GenerateAsync(new RepositoryWorkspace
            {
                WorkingDirectory = workspace,
                Organization = "owner",
                RepositoryName = "repo",
                BranchName = "main",
                CommitId = "commit"
            });

            var labels = await File.ReadAllTextAsync(
                Path.Combine(result.OutputRoot, "graphify-out", ".graphify_labels.json"));
            Assert.Contains("\"0\": \"Tasklet Workflow\"", labels);
            Assert.Contains("\"1\": \"Arc Client\"", labels);
            Assert.True(File.Exists(result.ReportPath));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public async Task GenerateAsync_WhenLlmResponseCannotBeParsed_FallsBackToHeuristicLabels()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var tempRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var workspace = Path.Combine(tempRoot, "workspace");
        var outputRoot = Path.Combine(tempRoot, "artifacts");
        Directory.CreateDirectory(workspace);

        var fakePython = Path.Combine(tempRoot, "fake-python.sh");
        await File.WriteAllTextAsync(fakePython, """
#!/usr/bin/env bash
out=""
previous=""
for arg in "$@"; do
  if [ "$previous" = "--out" ]; then
    out="$arg"
  fi
  previous="$arg"
done

if [ -n "$out" ]; then
  mkdir -p "$out/graphify-out"
  cat > "$out/graphify-out/graph.json" <<'JSON'
{"nodes":[{"id":"tasklet_node","label":"ClaudeCodeTasklet","source_file":"app/src/tasklet.ts","file_type":"code"},{"id":"arc_node","label":"ArcClient","source_file":"app/src/arc/client.ts","file_type":"code"}],"links":[{"source":"tasklet_node","target":"arc_node"}]}
JSON
  echo '{"communities":{"0":["tasklet_node"],"1":["arc_node"]}}' > "$out/graphify-out/.graphify_analysis.json"
fi

previous=""
is_cluster_only=""
for arg in "$@"; do
  if [ "$arg" = "cluster-only" ]; then
    is_cluster_only="1"
  fi
  if [ "$previous" = "--graph" ]; then
    dir="$(dirname "$arg")"
    mkdir -p "$dir"
    echo '<html></html>' > "$dir/graph.html"
  fi
  previous="$arg"
done

if [ -n "$is_cluster_only" ]; then
  echo '# Report from cluster-only' > "$dir/GRAPH_REPORT.md"
fi
""");
        File.SetUnixFileMode(
            fakePython,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        try
        {
            using var httpClient = new HttpClient(new StubHttpMessageHandler("""{"unexpected":true}"""));
            var runner = new GraphifyCliRunner(
                Options.Create(new GraphifyOptions
                {
                    PythonCommand = fakePython,
                    OutputRoot = outputRoot,
                    TimeoutMinutes = 1
                }),
                NullLogger<GraphifyCliRunner>.Instance,
                new StubAiProviderResolver(),
                new StubAdminSettingsService(),
                httpClient);

            var result = await runner.GenerateAsync(new RepositoryWorkspace
            {
                WorkingDirectory = workspace,
                Organization = "owner",
                RepositoryName = "repo",
                BranchName = "main",
                CommitId = "commit"
            });

            var labels = await File.ReadAllTextAsync(
                Path.Combine(result.OutputRoot, "graphify-out", ".graphify_labels.json"));
            Assert.Contains("ClaudeCodeTasklet", labels);
            Assert.Contains("ArcClient", labels);
            Assert.True(File.Exists(result.ReportPath));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public async Task GenerateAsync_WhenCodeOnlyEnabled_PassesCodeOnlyAndSkipsSemanticArgs()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var tempRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var workspace = Path.Combine(tempRoot, "workspace");
        var outputRoot = Path.Combine(tempRoot, "artifacts");
        var captureFile = Path.Combine(tempRoot, "capture.txt");
        Directory.CreateDirectory(workspace);

        var fakePython = Path.Combine(tempRoot, "fake-python.sh");
        await File.WriteAllTextAsync(fakePython, """
#!/usr/bin/env bash
{
  echo "CALL"
  for arg in "$@"; do
    echo "$arg"
  done
} >> "$GRAPHIFY_CAPTURE_FILE"

out=""
previous=""
for arg in "$@"; do
  if [ "$previous" = "--out" ]; then
    out="$arg"
  fi
  previous="$arg"
done

if [ -n "$out" ]; then
  mkdir -p "$out/graphify-out"
  echo '{"nodes":[],"links":[]}' > "$out/graphify-out/graph.json"
  echo '{"communities":{}}' > "$out/graphify-out/.graphify_analysis.json"
fi

previous=""
is_cluster_only=""
for arg in "$@"; do
  if [ "$arg" = "cluster-only" ]; then
    is_cluster_only="1"
  fi
  if [ "$previous" = "--graph" ]; then
    dir="$(dirname "$arg")"
    mkdir -p "$dir"
    echo '<html></html>' > "$dir/graph.html"
  fi
  previous="$arg"
done

if [ -n "$is_cluster_only" ]; then
  echo '# Report from cluster-only' > "$dir/GRAPH_REPORT.md"
fi
""");
        File.SetUnixFileMode(
            fakePython,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        try
        {
            Environment.SetEnvironmentVariable("GRAPHIFY_CAPTURE_FILE", captureFile);
            var runner = new GraphifyCliRunner(
                Options.Create(new GraphifyOptions
                {
                    PythonCommand = fakePython,
                    OutputRoot = outputRoot,
                    CodeOnly = true,
                    ExtractTokenBudget = 16000,
                    ExtractMaxConcurrency = 2,
                    ExtractApiTimeoutSeconds = 180,
                    EnableLlmCommunityLabels = false,
                    TimeoutMinutes = 1
                }),
                NullLogger<GraphifyCliRunner>.Instance,
                new StubAiProviderResolver(),
                new StubAdminSettingsService());

            await runner.GenerateAsync(new RepositoryWorkspace
            {
                WorkingDirectory = workspace,
                Organization = "owner",
                RepositoryName = "repo",
                BranchName = "main",
                CommitId = "commit"
            });

            var capture = await File.ReadAllTextAsync(captureFile);
            Assert.Contains("--code-only", capture);
            Assert.DoesNotContain("--backend", capture);
            Assert.DoesNotContain("--model", capture);
            Assert.DoesNotContain("--token-budget", capture);
            Assert.DoesNotContain("--max-concurrency", capture);
            Assert.DoesNotContain("--api-timeout", capture);
        }
        finally
        {
            Environment.SetEnvironmentVariable("GRAPHIFY_CAPTURE_FILE", null);
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public async Task GenerateAsync_WithExtractLimits_PassesTokenBudgetConcurrencyAndApiTimeout()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var tempRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var workspace = Path.Combine(tempRoot, "workspace");
        var outputRoot = Path.Combine(tempRoot, "artifacts");
        var captureFile = Path.Combine(tempRoot, "capture.txt");
        Directory.CreateDirectory(workspace);

        var fakePython = Path.Combine(tempRoot, "fake-python.sh");
        await File.WriteAllTextAsync(fakePython, """
#!/usr/bin/env bash
{
  echo "CALL"
  for arg in "$@"; do
    echo "$arg"
  done
} >> "$GRAPHIFY_CAPTURE_FILE"

out=""
previous=""
for arg in "$@"; do
  if [ "$previous" = "--out" ]; then
    out="$arg"
  fi
  previous="$arg"
done

if [ -n "$out" ]; then
  mkdir -p "$out/graphify-out"
  echo '{"nodes":[],"links":[]}' > "$out/graphify-out/graph.json"
  echo '{"communities":{}}' > "$out/graphify-out/.graphify_analysis.json"
fi

previous=""
is_cluster_only=""
for arg in "$@"; do
  if [ "$arg" = "cluster-only" ]; then
    is_cluster_only="1"
  fi
  if [ "$previous" = "--graph" ]; then
    dir="$(dirname "$arg")"
    mkdir -p "$dir"
    echo '<html></html>' > "$dir/graph.html"
  fi
  previous="$arg"
done

if [ -n "$is_cluster_only" ]; then
  echo '# Report from cluster-only' > "$dir/GRAPH_REPORT.md"
fi
""");
        File.SetUnixFileMode(
            fakePython,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        try
        {
            Environment.SetEnvironmentVariable("GRAPHIFY_CAPTURE_FILE", captureFile);
            var runner = new GraphifyCliRunner(
                Options.Create(new GraphifyOptions
                {
                    PythonCommand = fakePython,
                    OutputRoot = outputRoot,
                    CodeOnly = false,
                    ExtractTokenBudget = 16000,
                    ExtractMaxConcurrency = 2,
                    ExtractApiTimeoutSeconds = 180,
                    EnableLlmCommunityLabels = false,
                    TimeoutMinutes = 1
                }),
                NullLogger<GraphifyCliRunner>.Instance,
                new StubAiProviderResolver(),
                new StubAdminSettingsService());

            await runner.GenerateAsync(new RepositoryWorkspace
            {
                WorkingDirectory = workspace,
                Organization = "owner",
                RepositoryName = "repo",
                BranchName = "main",
                CommitId = "commit"
            });

            var lines = (await File.ReadAllTextAsync(captureFile)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.DoesNotContain("--code-only", lines);
            Assert.Contains("--backend", lines);
            Assert.Contains("openai", lines);
            Assert.Contains("--token-budget", lines);
            Assert.Contains("16000", lines);
            Assert.Contains("--max-concurrency", lines);
            Assert.Contains("2", lines);
            Assert.Contains("--api-timeout", lines);
            Assert.Contains("180", lines);
        }
        finally
        {
            Environment.SetEnvironmentVariable("GRAPHIFY_CAPTURE_FILE", null);
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public async Task GenerateAsync_WithManyCommunities_BatchesLlmRequestsAndFallsBackForSmallAndTailCommunities()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var tempRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var workspace = Path.Combine(tempRoot, "workspace");
        var outputRoot = Path.Combine(tempRoot, "artifacts");
        Directory.CreateDirectory(workspace);

        var fakePython = Path.Combine(tempRoot, "fake-python.sh");
        await File.WriteAllTextAsync(fakePython, """
#!/usr/bin/env bash
out=""
previous=""
for arg in "$@"; do
  if [ "$previous" = "--out" ]; then
    out="$arg"
  fi
  previous="$arg"
done

if [ -n "$out" ]; then
  mkdir -p "$out/graphify-out"
  cat > "$out/graphify-out/graph.json" <<'JSON'
{
  "nodes": [
    {"id":"c0_n1","label":"OrderService","source_file":"src/order/OrderService.cs","file_type":"code"},
    {"id":"c0_n2","label":"OrderController","source_file":"src/order/OrderController.cs","file_type":"code"},
    {"id":"c0_n3","label":"OrderRepo","source_file":"src/order/OrderRepo.cs","file_type":"code"},
    {"id":"c0_n4","label":"OrderDto","source_file":"src/order/OrderDto.cs","file_type":"code"},
    {"id":"c0_n5","label":"OrderValidator","source_file":"src/order/OrderValidator.cs","file_type":"code"},
    {"id":"c0_n6","label":"OrderMapper","source_file":"src/order/OrderMapper.cs","file_type":"code"},
    {"id":"c1_n1","label":"BillingService","source_file":"src/billing/BillingService.cs","file_type":"code"},
    {"id":"c1_n2","label":"BillingController","source_file":"src/billing/BillingController.cs","file_type":"code"},
    {"id":"c1_n3","label":"BillingRepo","source_file":"src/billing/BillingRepo.cs","file_type":"code"},
    {"id":"c1_n4","label":"BillingDto","source_file":"src/billing/BillingDto.cs","file_type":"code"},
    {"id":"c1_n5","label":"BillingValidator","source_file":"src/billing/BillingValidator.cs","file_type":"code"},
    {"id":"c1_n6","label":"BillingMapper","source_file":"src/billing/BillingMapper.cs","file_type":"code"},
    {"id":"c2_n1","label":"TailService","source_file":"src/tail/TailService.cs","file_type":"code"},
    {"id":"c2_n2","label":"TailController","source_file":"src/tail/TailController.cs","file_type":"code"},
    {"id":"c2_n3","label":"TailRepo","source_file":"src/tail/TailRepo.cs","file_type":"code"},
    {"id":"c2_n4","label":"TailDto","source_file":"src/tail/TailDto.cs","file_type":"code"},
    {"id":"c2_n5","label":"TailValidator","source_file":"src/tail/TailValidator.cs","file_type":"code"},
    {"id":"c2_n6","label":"TailMapper","source_file":"src/tail/TailMapper.cs","file_type":"code"},
    {"id":"c3_n1","label":"TinyHelperA","source_file":"src/tiny/TinyA.cs","file_type":"code"},
    {"id":"c3_n2","label":"TinyHelperB","source_file":"src/tiny/TinyB.cs","file_type":"code"},
    {"id":"c4_n1","label":"MiniUtilA","source_file":"src/mini/MiniA.cs","file_type":"code"},
    {"id":"c4_n2","label":"MiniUtilB","source_file":"src/mini/MiniB.cs","file_type":"code"}
  ],
  "links": [
    {"source":"c0_n1","target":"c0_n2"},
    {"source":"c1_n1","target":"c1_n2"},
    {"source":"c2_n1","target":"c2_n2"}
  ]
}
JSON
  cat > "$out/graphify-out/.graphify_analysis.json" <<'JSON'
{
  "communities": {
    "0": ["c0_n1","c0_n2","c0_n3","c0_n4","c0_n5","c0_n6"],
    "1": ["c1_n1","c1_n2","c1_n3","c1_n4","c1_n5","c1_n6"],
    "2": ["c2_n1","c2_n2","c2_n3","c2_n4","c2_n5","c2_n6"],
    "3": ["c3_n1","c3_n2"],
    "4": ["c4_n1","c4_n2"]
  }
}
JSON
fi

previous=""
is_cluster_only=""
for arg in "$@"; do
  if [ "$arg" = "cluster-only" ]; then
    is_cluster_only="1"
  fi
  if [ "$previous" = "--graph" ]; then
    dir="$(dirname "$arg")"
    mkdir -p "$dir"
    echo '<html></html>' > "$dir/graph.html"
  fi
  previous="$arg"
done

if [ -n "$is_cluster_only" ]; then
  echo '# Report from cluster-only' > "$dir/GRAPH_REPORT.md"
fi
""");
        File.SetUnixFileMode(
            fakePython,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        try
        {
            var capturedBodies = new List<string>();
            using var httpClient = new HttpClient(new CallbackHttpMessageHandler(async (request, ct) =>
            {
                var body = await request.Content!.ReadAsStringAsync(ct);
                capturedBodies.Add(body);
                var labelJson = capturedBodies.Count == 1
                    ? """{"labels":{"0":"Order Management"}}"""
                    : """{"labels":{"1":"Billing Engine"}}""";
                var payload = System.Text.Json.JsonSerializer.Serialize(new
                {
                    choices = new[]
                    {
                        new { message = new { content = labelJson } }
                    }
                });
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                };
            }));

            var runner = new GraphifyCliRunner(
                Options.Create(new GraphifyOptions
                {
                    PythonCommand = fakePython,
                    OutputRoot = outputRoot,
                    CommunityLabelBatchSize = 1,
                    CommunityLabelMaxCommunities = 2,
                    CommunityLabelMinNodes = 5,
                    CommunityLabelMaxNodes = 2,
                    CommunityLabelMaxSourceFiles = 1,
                    TimeoutMinutes = 1
                }),
                NullLogger<GraphifyCliRunner>.Instance,
                new StubAiProviderResolver(),
                new StubAdminSettingsService(),
                httpClient);

            var result = await runner.GenerateAsync(new RepositoryWorkspace
            {
                WorkingDirectory = workspace,
                Organization = "owner",
                RepositoryName = "repo",
                BranchName = "main",
                CommitId = "commit"
            });

            Assert.Equal(2, capturedBodies.Count);

            foreach (var body in capturedBodies)
            {
                using var doc = System.Text.Json.JsonDocument.Parse(body);
                var userContent = doc.RootElement
                    .GetProperty("messages")[1]
                    .GetProperty("content")
                    .GetString()!;
                var jsonStart = userContent.IndexOf('[');
                using var communitiesDoc = System.Text.Json.JsonDocument.Parse(userContent[jsonStart..]);
                Assert.Equal(1, communitiesDoc.RootElement.GetArrayLength());
                var community = communitiesDoc.RootElement[0];
                Assert.True(community.GetProperty("topNodes").GetArrayLength() <= 2);
                Assert.True(community.GetProperty("sourceFiles").GetArrayLength() <= 1);
            }

            var labels = await File.ReadAllTextAsync(
                Path.Combine(result.OutputRoot, "graphify-out", ".graphify_labels.json"));
            Assert.Contains("\"0\": \"Order Management\"", labels);
            Assert.Contains("\"1\": \"Billing Engine\"", labels);
            Assert.Contains("\"2\": \"TailController TailService\"", labels);
            Assert.Contains("\"3\": \"TinyHelperA TinyHelperB\"", labels);
            Assert.Contains("\"4\": \"MiniUtilA MiniUtilB\"", labels);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public async Task GenerateAsync_WhenLlmCommunityLabelTimesOut_FallsBackToHeuristicLabelsWithoutFailing()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var tempRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var workspace = Path.Combine(tempRoot, "workspace");
        var outputRoot = Path.Combine(tempRoot, "artifacts");
        Directory.CreateDirectory(workspace);

        var fakePython = Path.Combine(tempRoot, "fake-python.sh");
        await File.WriteAllTextAsync(fakePython, """
#!/usr/bin/env bash
out=""
previous=""
for arg in "$@"; do
  if [ "$previous" = "--out" ]; then
    out="$arg"
  fi
  previous="$arg"
done

if [ -n "$out" ]; then
  mkdir -p "$out/graphify-out"
  cat > "$out/graphify-out/graph.json" <<'JSON'
{"nodes":[{"id":"tasklet_node","label":"ClaudeCodeTasklet","source_file":"app/src/tasklet.ts","file_type":"code"},{"id":"arc_node","label":"ArcClient","source_file":"app/src/arc/client.ts","file_type":"code"}],"links":[{"source":"tasklet_node","target":"arc_node"}]}
JSON
  echo '{"communities":{"0":["tasklet_node"],"1":["arc_node"]}}' > "$out/graphify-out/.graphify_analysis.json"
fi

previous=""
is_cluster_only=""
for arg in "$@"; do
  if [ "$arg" = "cluster-only" ]; then
    is_cluster_only="1"
  fi
  if [ "$previous" = "--graph" ]; then
    dir="$(dirname "$arg")"
    mkdir -p "$dir"
    echo '<html></html>' > "$dir/graph.html"
  fi
  previous="$arg"
done

if [ -n "$is_cluster_only" ]; then
  echo '# Report from cluster-only' > "$dir/GRAPH_REPORT.md"
fi
""");
        File.SetUnixFileMode(
            fakePython,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        try
        {
            using var httpClient = new HttpClient(new CallbackHttpMessageHandler((_, _) =>
                throw new TaskCanceledException(
                    "The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing.")));

            var runner = new GraphifyCliRunner(
                Options.Create(new GraphifyOptions
                {
                    PythonCommand = fakePython,
                    OutputRoot = outputRoot,
                    TimeoutMinutes = 1
                }),
                NullLogger<GraphifyCliRunner>.Instance,
                new StubAiProviderResolver(),
                new StubAdminSettingsService(),
                httpClient);

            var result = await runner.GenerateAsync(new RepositoryWorkspace
            {
                WorkingDirectory = workspace,
                Organization = "owner",
                RepositoryName = "repo",
                BranchName = "main",
                CommitId = "commit"
            });

            var labels = await File.ReadAllTextAsync(
                Path.Combine(result.OutputRoot, "graphify-out", ".graphify_labels.json"));
            Assert.Contains("ClaudeCodeTasklet", labels);
            Assert.Contains("ArcClient", labels);
            Assert.True(File.Exists(result.ReportPath));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    private sealed class CallbackHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return handler(request, cancellationToken);
        }
    }

    private sealed class StubHttpMessageHandler(string responseJson) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://openai-compatible.example/v1/chat/completions", request.RequestUri?.ToString());
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("test-openai-key", request.Headers.Authorization?.Parameter);

            var requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            Assert.Contains("test-model", requestBody);
            Assert.Contains("ClaudeCodeTasklet", requestBody);
            Assert.Contains("ArcClient", requestBody);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class StubAiProviderResolver : IAiProviderResolver
    {
        public Task<ResolvedAiModel> ResolveAsync(
            string? providerId,
            string? modelId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new ResolvedAiModel(
                providerId ?? "graphify-provider",
                "Graphify Provider",
                "OpenAI",
                modelId ?? "test-model",
                modelId ?? "test-model",
                "https://openai-compatible.example/v1",
                "test-openai-key",
                AiRequestType.OpenAI,
                null,
                null,
                null,
                null,
                null,
                null,
                false,
                null,
                null,
                null));
        }

        public Task<ResolvedAiModel> ResolveModelConfigAsync(
            ModelConfig modelConfig,
            CancellationToken cancellationToken = default)
        {
            return ResolveAsync(modelConfig.AiProviderId, modelConfig.ModelId, cancellationToken);
        }
    }

    private sealed class StubAdminSettingsService : IAdminSettingsService
    {
        public Task<List<SystemSettingDto>> GetSettingsAsync(string? category)
        {
            return Task.FromResult(new List<SystemSettingDto>());
        }

        public Task<SystemSettingDto?> GetSettingByKeyAsync(string key)
        {
            var value = key switch
            {
                SystemSettingDefaults.GraphifyProviderId => "graphify-provider",
                SystemSettingDefaults.GraphifyModelId => "test-model",
                _ => null
            };

            return Task.FromResult(value == null
                ? null
                : new SystemSettingDto
                {
                    Id = key,
                    Key = key,
                    Value = value,
                    Category = "ai"
                });
        }

        public Task UpdateSettingsAsync(List<UpdateSettingRequest> requests)
        {
            return Task.CompletedTask;
        }
    }
}
