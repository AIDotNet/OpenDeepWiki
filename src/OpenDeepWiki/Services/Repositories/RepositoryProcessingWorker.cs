using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenDeepWiki.EFCore;
using OpenDeepWiki.Entities;
using OpenDeepWiki.Services.Wiki;

namespace OpenDeepWiki.Services.Repositories;

/// <summary>
/// Background worker that processes pending repositories.
/// Polls for pending repositories and generates wiki content using AI.
/// </summary>
public class RepositoryProcessingWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<RepositoryProcessingWorker> logger,
    IOptionsMonitor<WikiGeneratorOptions> wikiOptions) : BackgroundService
{
    private static readonly TimeSpan PollingInterval = TimeSpan.FromSeconds(30);
    private readonly ConcurrentDictionary<string, Task> _inFlight = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "Repository processing worker started. Polling interval: {PollingInterval}s, MaxConcurrentGenerations: {MaxConcurrent}",
            PollingInterval.TotalSeconds,
            wikiOptions.CurrentValue.GetMaxConcurrentGenerations());

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await DispatchPendingAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    logger.LogInformation("Repository processing worker is shutting down");
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Repository processing loop failed unexpectedly");
                }

                await Task.Delay(PollingInterval, stoppingToken);
            }
        }
        finally
        {
            await WaitForInFlightAsync();
        }

        logger.LogInformation("Repository processing worker stopped");
    }

    private async Task DispatchPendingAsync(CancellationToken stoppingToken)
    {
        PruneCompletedJobs();

        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetService<IContext>();
        var coordinator = scope.ServiceProvider.GetService<IWikiGenerationCoordinator>();

        if (context is null)
        {
            logger.LogWarning("IContext is not registered, skip repository processing");
            return;
        }

        if (coordinator is null)
        {
            logger.LogWarning("IWikiGenerationCoordinator is not registered, skip repository processing");
            return;
        }

        await coordinator.RecoverStaleWorkAsync(context, stoppingToken);

        var inFlightIds = _inFlight.Keys.ToHashSet();
        var candidates = await context.Repositories
            .AsNoTracking()
            .Where(item =>
                !item.IsDeleted &&
                (item.Status == RepositoryStatus.Pending || item.Status == RepositoryStatus.Processing) &&
                !inFlightIds.Contains(item.Id))
            .OrderBy(item => item.CreatedAt)
            .Take(50)
            .Select(item => item.Id)
            .ToListAsync(stoppingToken);

        if (candidates.Count == 0)
        {
            logger.LogDebug("No pending repositories found");
            return;
        }

        foreach (var repositoryId in candidates)
        {
            stoppingToken.ThrowIfCancellationRequested();

            var (status, lease) = await coordinator.TryBeginAsync(
                context,
                repositoryId,
                RepositoryGenerationLockOwnerType.Repository,
                repositoryId,
                RepositoryGenerationLockScope.Repository,
                WikiGenerationWorkType.Repository,
                stoppingToken);

            if (status == WikiGenerationAcquireStatus.ClusterFull)
            {
                logger.LogInformation(
                    "Wiki generation cluster is full. MaxConcurrentGenerations: {MaxConcurrent}",
                    wikiOptions.CurrentValue.GetMaxConcurrentGenerations());
                break;
            }

            if (status != WikiGenerationAcquireStatus.Acquired || lease is null)
            {
                logger.LogDebug(
                    "Skipping repository because another worker holds it. RepositoryId: {RepositoryId}",
                    repositoryId);
                continue;
            }

            var job = ProcessRepositoryJobAsync(repositoryId, lease, stoppingToken);
            if (!_inFlight.TryAdd(repositoryId, job))
            {
                await ReleaseLeaseAsync(lease);
                continue;
            }

            _ = job.ContinueWith(
                _ => _inFlight.TryRemove(repositoryId, out var _),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
    }

    private async Task ProcessRepositoryJobAsync(
        string repositoryId,
        WikiGenerationWorkLease lease,
        CancellationToken stoppingToken)
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IContext>();
        var coordinator = scope.ServiceProvider.GetRequiredService<IWikiGenerationCoordinator>();
        var wikiGenerator = scope.ServiceProvider.GetRequiredService<IWikiGenerator>();
        var branchProcessor = scope.ServiceProvider.GetRequiredService<IRepositoryBranchProcessor>();
        var processingLogService = scope.ServiceProvider.GetService<IProcessingLogService>();

        var repository = await context.Repositories
            .FirstOrDefaultAsync(item => item.Id == repositoryId && !item.IsDeleted, stoppingToken);

        if (repository is null)
        {
            await coordinator.ReleaseAsync(context, lease, CancellationToken.None);
            return;
        }

        await using var heartbeat = WikiGenerationHeartbeat.Start(
            scopeFactory,
            lease,
            wikiOptions.CurrentValue,
            logger,
            stoppingToken);

        try
        {
            if (processingLogService != null)
            {
                await processingLogService.ClearLogsAsync(repository.Id, stoppingToken);
            }

            if (wikiGenerator is WikiGenerator generator)
            {
                generator.SetCurrentRepository(repository.Id, $"{repository.OrgName}/{repository.RepoName}");
            }

            repository.Status = RepositoryStatus.Processing;
            repository.UpdateTimestamp();
            context.Repositories.Update(repository);
            await context.SaveChangesAsync(stoppingToken);

            if (processingLogService != null)
            {
                await processingLogService.LogAsync(repository.Id, ProcessingStep.Workspace,
                    $"Starting repository processing: {repository.OrgName}/{repository.RepoName}", cancellationToken: stoppingToken);
            }

            var stopwatch = Stopwatch.StartNew();
            logger.LogInformation(
                "Starting repository processing. RepositoryId: {RepositoryId}, Repository: {Org}/{Repo}, GitUrl: {GitUrl}, Slot: {SlotIndex}",
                repository.Id, repository.OrgName, repository.RepoName, repository.GitUrl, lease.SlotIndex);

            try
            {
                await ProcessRepositoryAsync(
                    repository,
                    context,
                    branchProcessor,
                    stoppingToken);

                stopwatch.Stop();
                repository.Status = RepositoryStatus.Completed;
                logger.LogInformation(
                    "Repository processing completed successfully. RepositoryId: {RepositoryId}, Repository: {Org}/{Repo}, Duration: {Duration}ms",
                    repository.Id, repository.OrgName, repository.RepoName, stopwatch.ElapsedMilliseconds);

                if (processingLogService != null)
                {
                    await processingLogService.LogAsync(repository.Id, ProcessingStep.Complete,
                        $"Repository processing complete, total time: {stopwatch.ElapsedMilliseconds}ms", cancellationToken: stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                stopwatch.Stop();
                repository.Status = RepositoryStatus.Pending;
                logger.LogWarning(
                    "Repository processing cancelled. RepositoryId: {RepositoryId}, Repository: {Org}/{Repo}, Duration: {Duration}ms",
                    repository.Id, repository.OrgName, repository.RepoName, stopwatch.ElapsedMilliseconds);
                throw;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                repository.Status = RepositoryStatus.Failed;
                logger.LogError(ex,
                    "Repository processing failed. RepositoryId: {RepositoryId}, Repository: {Org}/{Repo}, Duration: {Duration}ms, ErrorType: {ErrorType}",
                    repository.Id, repository.OrgName, repository.RepoName, stopwatch.ElapsedMilliseconds, ex.GetType().Name);

                if (processingLogService != null)
                {
                    await processingLogService.LogAsync(repository.Id, ProcessingStep.Content,
                        $"Processing failed: {ex.Message}", cancellationToken: stoppingToken);
                }
            }

            repository.UpdateTimestamp();
            context.Repositories.Update(repository);
            await context.SaveChangesAsync(stoppingToken);
        }
        finally
        {
            await coordinator.ReleaseAsync(context, lease, CancellationToken.None);
        }
    }

    private async Task ReleaseLeaseAsync(WikiGenerationWorkLease lease)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<IContext>();
            var coordinator = scope.ServiceProvider.GetRequiredService<IWikiGenerationCoordinator>();
            await coordinator.ReleaseAsync(context, lease, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to release wiki generation lease. RepositoryId: {RepositoryId}", lease.RepositoryId);
        }
    }

    private void PruneCompletedJobs()
    {
        foreach (var (repositoryId, task) in _inFlight.ToArray())
        {
            if (task.IsCompleted)
            {
                _inFlight.TryRemove(repositoryId, out _);
            }
        }
    }

    private async Task WaitForInFlightAsync()
    {
        var running = _inFlight.Values.ToArray();
        if (running.Length == 0)
        {
            return;
        }

        try
        {
            await Task.WhenAll(running);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "One or more repository generation jobs ended with an error during shutdown");
        }
    }

    /// <summary>
    /// Processes a single repository: prepares workspace, generates wiki content.
    /// </summary>
    private async Task ProcessRepositoryAsync(
        Repository repository,
        IContext context,
        IRepositoryBranchProcessor branchProcessor,
        CancellationToken stoppingToken)
    {
        // Get all branches for this repository
        var branches = await context.RepositoryBranches
            .Where(b => b.RepositoryId == repository.Id)
            .ToListAsync(stoppingToken);

        if (branches.Count == 0)
        {
            logger.LogWarning(
                "No branches found for repository. RepositoryId: {RepositoryId}, Repository: {Org}/{Repo}",
                repository.Id, repository.OrgName, repository.RepoName);
            return;
        }

        logger.LogInformation(
            "Found {BranchCount} branches to process for repository {Org}/{Repo}",
            branches.Count, repository.OrgName, repository.RepoName);

        foreach (var branch in branches)
        {
            stoppingToken.ThrowIfCancellationRequested();

            await branchProcessor.ProcessBranchAsync(
                context,
                repository,
                branch,
                generationTaskId: null,
                forceFullGeneration: false,
                stoppingToken);
        }
    }
}
