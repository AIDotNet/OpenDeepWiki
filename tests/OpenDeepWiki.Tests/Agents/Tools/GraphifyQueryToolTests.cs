using OpenDeepWiki.Agents.Tools;
using Xunit;

namespace OpenDeepWiki.Tests.Agents.Tools;

public class GraphifyQueryToolTests
{
    [Fact]
    public async Task QueryGraphAsync_InvokesGraphifyCliWithExpectedArguments()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (tempRoot, graphPath, reportPath, stubPath, capturePath) = await CreateStubEnvAsync("""
#!/usr/bin/env bash
for arg in "$@"; do
  echo "$arg" >> "$GRAPHIFY_TOOL_CAPTURE"
done
echo "NODE OrderService [src=src/OrderService.cs]"
""");

        try
        {
            Environment.SetEnvironmentVariable("GRAPHIFY_TOOL_CAPTURE", capturePath);
            var tool = new GraphifyQueryTool(graphPath, reportPath, stubPath);

            var result = await tool.QueryGraphAsync("OrderService", depth: 99, budget: 99999, useDfs: true);
            var captured = await File.ReadAllLinesAsync(capturePath);

            Assert.Contains("NODE OrderService [src=src/OrderService.cs]", result);
            Assert.Equal(["query", "OrderService", "--graph", graphPath, "--depth", "6", "--budget", "6000", "--dfs"], captured);
        }
        finally
        {
            Environment.SetEnvironmentVariable("GRAPHIFY_TOOL_CAPTURE", null);
            CleanupDir(tempRoot);
        }
    }

    [Theory]
    [InlineData(3, "Ambiguous match: CandidateA, CandidateB")]
    [InlineData(4, "No matching nodes found.")]
    public async Task QueryGraphAsync_WhenExitCodeIs3Or4_ReturnsStdoutWithoutError(int exitCode, string output)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (tempRoot, graphPath, reportPath, stubPath, _) = await CreateStubEnvAsync($$"""
#!/usr/bin/env bash
echo "{{output}}"
exit {{exitCode}}
""");

        try
        {
            var tool = new GraphifyQueryTool(graphPath, reportPath, stubPath);
            var result = await tool.QueryGraphAsync("MissingSymbol");

            Assert.Equal(output, result);
            Assert.DoesNotContain("Graphify CLI error", result);
        }
        finally
        {
            CleanupDir(tempRoot);
        }
    }

    [Fact]
    public async Task ExplainAndPathAsync_PassExpectedCliArguments()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (tempRoot, graphPath, reportPath, stubPath, capturePath) = await CreateStubEnvAsync("""
#!/usr/bin/env bash
echo "---" >> "$GRAPHIFY_TOOL_CAPTURE"
for arg in "$@"; do
  echo "$arg" >> "$GRAPHIFY_TOOL_CAPTURE"
done
echo "ok"
""");

        try
        {
            Environment.SetEnvironmentVariable("GRAPHIFY_TOOL_CAPTURE", capturePath);
            var tool = new GraphifyQueryTool(graphPath, reportPath, stubPath);

            var explainResult = await tool.ExplainGraphNodeAsync("SafetyEvaluationTask", showAll: true);
            var pathResult = await tool.FindGraphPathAsync("ControllerA", "ServiceB", undirected: true);

            Assert.Equal("ok", explainResult);
            Assert.Equal("ok", pathResult);

            var captured = await File.ReadAllLinesAsync(capturePath);
            Assert.Equal(
            [
                "---", "explain", "SafetyEvaluationTask", "--graph", graphPath, "--all",
                "---", "path", "ControllerA", "ServiceB", "--graph", graphPath, "--undirected"
            ],
            captured);
        }
        finally
        {
            Environment.SetEnvironmentVariable("GRAPHIFY_TOOL_CAPTURE", null);
            CleanupDir(tempRoot);
        }
    }

    [Fact]
    public async Task ReadGraphReportAsync_ReturnsRequestedLineRangeAndValidatesBounds()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        var graphPath = Path.Combine(tempRoot, "graph.json");
        var reportPath = Path.Combine(tempRoot, "GRAPH_REPORT.md");

        await File.WriteAllTextAsync(graphPath, "{\"nodes\":[],\"links\":[]}");
        await File.WriteAllLinesAsync(reportPath, Enumerable.Range(1, 250).Select(i => $"Line {i}"));

        try
        {
            var tool = new GraphifyQueryTool(graphPath, reportPath);

            var valid = await tool.ReadGraphReportAsync(2, 4);
            Assert.Contains("GRAPH_REPORT.md lines 2-4 of 250:", valid);
            Assert.Contains("2: Line 2", valid);
            Assert.Contains("4: Line 4", valid);
            Assert.DoesNotContain("5: Line 5", valid);

            var invalidStart = await tool.ReadGraphReportAsync(0, 10);
            Assert.Contains("Error:", invalidStart);

            var invalidOrder = await tool.ReadGraphReportAsync(10, 5);
            Assert.Contains("Error:", invalidOrder);

            var tooLarge = await tool.ReadGraphReportAsync(1, 205);
            Assert.Contains("Error:", tooLarge);

            var outOfRange = await tool.ReadGraphReportAsync(300, 310);
            Assert.Contains("Error:", outOfRange);
        }
        finally
        {
            CleanupDir(tempRoot);
        }
    }

    private static async Task<(string TempRoot, string GraphPath, string ReportPath, string StubPath, string CapturePath)>
        CreateStubEnvAsync(string scriptContent)
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        var graphPath = Path.Combine(tempRoot, "graph.json");
        var reportPath = Path.Combine(tempRoot, "GRAPH_REPORT.md");
        var stubPath = Path.Combine(tempRoot, "fake-graphify.sh");
        var capturePath = Path.Combine(tempRoot, "capture.txt");

        await File.WriteAllTextAsync(graphPath, "{\"nodes\":[],\"links\":[]}");
        await File.WriteAllTextAsync(reportPath, "# Report\n");
        await File.WriteAllTextAsync(stubPath, scriptContent);
        File.SetUnixFileMode(
            stubPath,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        return (tempRoot, graphPath, reportPath, stubPath, capturePath);
    }

    private static void CleanupDir(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }
}
