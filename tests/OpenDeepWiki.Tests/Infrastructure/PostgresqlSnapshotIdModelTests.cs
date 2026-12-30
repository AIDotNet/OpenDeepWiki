using Microsoft.EntityFrameworkCore;
using OpenDeepWiki.Postgresql;
using OpenDeepWiki.Entities;
using Xunit;

namespace OpenDeepWiki.Tests.Infrastructure;

public class PostgresqlSnapshotIdModelTests
{
    [Theory]
    [InlineData(typeof(RepositoryBranch), nameof(RepositoryBranch.LastCommitId))]
    [InlineData(typeof(IncrementalUpdateTask), nameof(IncrementalUpdateTask.PreviousCommitId))]
    [InlineData(typeof(IncrementalUpdateTask), nameof(IncrementalUpdateTask.TargetCommitId))]
    [InlineData(typeof(BranchGenerationTask), nameof(BranchGenerationTask.TargetCommitId))]
    public void CommitIdColumnsAllowSha256SnapshotIds(Type entityType, string propertyName)
    {
        var options = new DbContextOptionsBuilder<PostgresqlDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=unused")
            .Options;
        using var context = new PostgresqlDbContext(options);

        var property = context.Model.FindEntityType(entityType)!.FindProperty(propertyName)!;
        Assert.Equal(64, property.GetMaxLength());
    }
}
