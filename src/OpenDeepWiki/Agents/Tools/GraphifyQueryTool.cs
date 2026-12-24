using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.AI;

namespace OpenDeepWiki.Agents.Tools;

/// <summary>
/// Read-only AI tool for querying a repository's prebuilt Graphify knowledge graph.
/// Provides graph search, node explanation, shortest-path lookup, and report reading.
/// </summary>
public class GraphifyQueryTool
{
    private const int MaxOutputChars = 16_000;
    private const int MaxReportLinesPerRead = 200;

    private readonly string _graphJsonPath;
    private readonly string? _reportPath;
    private readonly string _graphifyCommand;
    private readonly int _commandTimeoutSeconds;

    public GraphifyQueryTool(
        string graphJsonPath,
        string? reportPath = null,
        string graphifyCommand = "graphify",
        int commandTimeoutSeconds = 30)
    {
        if (string.IsNullOrWhiteSpace(graphJsonPath))
        {
            throw new ArgumentException("Graph JSON path cannot be empty.", nameof(graphJsonPath));
        }

        _graphJsonPath = Path.GetFullPath(graphJsonPath);
        if (!File.Exists(_graphJsonPath))
        {
            throw new FileNotFoundException($"Graphify graph file does not exist: {_graphJsonPath}", _graphJsonPath);
        }

        _reportPath = string.IsNullOrWhiteSpace(reportPath) ? null : Path.GetFullPath(reportPath);
        _graphifyCommand = string.IsNullOrWhiteSpace(graphifyCommand) ? "graphify" : graphifyCommand.Trim();
        _commandTimeoutSeconds = commandTimeoutSeconds <= 0 ? 30 : commandTimeoutSeconds;
    }

    public List<AITool> GetTools()
    {
        return
        [
            AIFunctionFactory.Create(
                QueryGraphAsync,
                name: "QueryGraph",
                description:
                    "Query the repository code knowledge graph (Graphify) via BFS/DFS traversal. " +
                    "IMPORTANT: Code graph nodes use source-code identifiers, so translate non-English concepts " +
                    "into English code keywords (e.g. 'SafetyEvaluation', 'ScoreCalculator', 'OrderService'). " +
                    "Returns matching symbols, source file paths, line locations, and community names."),
            AIFunctionFactory.Create(
                ExplainGraphNodeAsync,
                name: "ExplainGraphNode",
                description:
                    "Explain a specific symbol or node in the Graphify code knowledge graph and list its neighbors/relationships."),
            AIFunctionFactory.Create(
                FindGraphPathAsync,
                name: "FindGraphPath",
                description:
                    "Find the shortest relationship path between two nodes/symbols in the Graphify code knowledge graph."),
            AIFunctionFactory.Create(
                ReadGraphReportAsync,
                name: "ReadGraphReport",
                description:
                    "Read a line range from the Graphify GRAPH_REPORT.md overview, listing top-level architectural communities, " +
                    "hub/god nodes, and module navigation summaries.")
        ];
    }

    public async Task<string> QueryGraphAsync(
        [Description("Search keywords matching code identifiers (use English names like 'SafetyEvaluation' or 'OrderService')")]
        string query,
        [Description("Traversal depth from 1 to 6 (default 2)")]
        int depth = 2,
        [Description("Approximate output token budget from 400 to 6000 (default 2000)")]
        int budget = 2000,
        [Description("Use DFS instead of BFS traversal (default false)")]
        bool useDfs = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return "Error: query cannot be empty.";
        }

        var clampedDepth = Math.Clamp(depth, 1, 6);
        var clampedBudget = Math.Clamp(budget, 400, 6000);

        var args = new List<string>
        {
            "query",
            query.Trim(),
            "--graph",
            _graphJsonPath,
            "--depth",
            clampedDepth.ToString(),
            "--budget",
            clampedBudget.ToString()
        };

        if (useDfs)
        {
            args.Add("--dfs");
        }

        return await RunGraphifyCliAsync(args, cancellationToken);
    }

    public async Task<string> ExplainGraphNodeAsync(
        [Description("Node label or symbol name (e.g. 'SafetyEvaluationTask' or 'OrderService')")]
        string nodeName,
        [Description("List every connection instead of only the top 20 (default false)")]
        bool showAll = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(nodeName))
        {
            return "Error: nodeName cannot be empty.";
        }

        var args = new List<string>
        {
            "explain",
            nodeName.Trim(),
            "--graph",
            _graphJsonPath
        };

        if (showAll)
        {
            args.Add("--all");
        }

        return await RunGraphifyCliAsync(args, cancellationToken);
    }

    public async Task<string> FindGraphPathAsync(
        [Description("Source node name or symbol")]
        string fromNode,
        [Description("Target node name or symbol")]
        string toNode,
        [Description("Ignore edge direction when finding the shortest path (default false)")]
        bool undirected = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(fromNode) || string.IsNullOrWhiteSpace(toNode))
        {
            return "Error: fromNode and toNode cannot be empty.";
        }

        var args = new List<string>
        {
            "path",
            fromNode.Trim(),
            toNode.Trim(),
            "--graph",
            _graphJsonPath
        };

        if (undirected)
        {
            args.Add("--undirected");
        }

        return await RunGraphifyCliAsync(args, cancellationToken);
    }

    public async Task<string> ReadGraphReportAsync(
        [Description("Starting line number, 1-based inclusive (default 1)")]
        int startLine = 1,
        [Description("Ending line number, 1-based inclusive (default 120, max 200 lines per call)")]
        int endLine = 120,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_reportPath) || !File.Exists(_reportPath))
        {
            return "Graphify report file is not available for this repository branch.";
        }

        if (startLine < 1)
        {
            return "Error: startLine must be >= 1.";
        }

        if (endLine < startLine)
        {
            return "Error: endLine must be >= startLine.";
        }

        if (endLine - startLine + 1 > MaxReportLinesPerRead)
        {
            return $"Error: requested range exceeds the limit of {MaxReportLinesPerRead} lines per call.";
        }

        var lines = await File.ReadAllLinesAsync(_reportPath, cancellationToken);
        if (lines.Length == 0)
        {
            return "Graphify report is empty.";
        }

        if (startLine > lines.Length)
        {
            return $"Error: startLine {startLine} exceeds report length ({lines.Length} lines).";
        }

        var actualEnd = Math.Min(endLine, lines.Length);
        var sb = new StringBuilder();
        sb.AppendLine($"GRAPH_REPORT.md lines {startLine}-{actualEnd} of {lines.Length}:");
        for (var lineNumber = startLine; lineNumber <= actualEnd; lineNumber++)
        {
            sb.Append(lineNumber).Append(": ").AppendLine(lines[lineNumber - 1]);
        }

        return Truncate(sb.ToString());
    }

    private async Task<string> RunGraphifyCliAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = _graphifyCommand,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        foreach (var arg in arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            return $"Error: failed to start graphify command '{_graphifyCommand}'.";
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(_commandTimeoutSeconds));

        try
        {
            var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);

            await process.WaitForExitAsync(timeoutCts.Token);
            var stdout = (await stdoutTask).Trim();
            var stderr = (await stderrTask).Trim();

            // graphify CLI exits 0 on success, 3 on ambiguous node match, and 4 on no matching node.
            if (process.ExitCode is 0 or 3 or 4)
            {
                if (!string.IsNullOrEmpty(stdout))
                {
                    return Truncate(stdout);
                }

                return string.IsNullOrEmpty(stderr) ? "No matching nodes found." : Truncate(stderr);
            }

            var detail = !string.IsNullOrEmpty(stderr) ? stderr : stdout;
            return Truncate($"Graphify CLI error (exit code {process.ExitCode}): {detail}");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            TryKill(process);
            throw;
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            return $"Error: graphify command timed out after {_commandTimeoutSeconds}s.";
        }
    }

    private static string Truncate(string value)
    {
        if (value.Length <= MaxOutputChars)
        {
            return value;
        }

        return value[..MaxOutputChars] + "\n... (output truncated)";
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Best-effort cleanup on cancellation or timeout.
        }
    }
}
