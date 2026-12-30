using Microsoft.EntityFrameworkCore;
using OpenDeepWiki.EFCore;
using OpenDeepWiki.Entities;
using OpenDeepWiki.Services.Auth;

namespace OpenDeepWiki.Services.Repositories;

/// <summary>
/// 仓库访问策略。私有仓库仅允许所有者、管理员或已分配部门的成员访问。
/// </summary>
public static class RepositoryAccessPolicy
{
    public static bool IsAdmin(IUserContext? userContext)
    {
        return userContext?.User?.IsInRole("Admin") == true;
    }

    public static bool CanRead(Repository repository, IUserContext? userContext)
    {
        if (repository.IsPublic)
        {
            return true;
        }

        return IsOwnerOrAdmin(repository, userContext);
    }

    public static bool CanManage(Repository repository, IUserContext? userContext)
    {
        return IsOwnerOrAdmin(repository, userContext);
    }

    private static bool IsOwnerOrAdmin(Repository repository, IUserContext? userContext)
    {
        if (userContext?.IsAuthenticated != true || string.IsNullOrWhiteSpace(userContext.UserId))
        {
            return false;
        }

        return repository.OwnerUserId == userContext.UserId || IsAdmin(userContext);
    }

    public static async Task<bool> CanReadAsync(
        IContext context,
        IUserContext? userContext,
        Repository repository,
        CancellationToken cancellationToken = default)
    {
        if (repository.IsPublic)
        {
            return true;
        }

        if (IsOwnerOrAdmin(repository, userContext))
        {
            return true;
        }

        if (userContext?.IsAuthenticated != true || string.IsNullOrWhiteSpace(userContext.UserId))
        {
            return false;
        }

        var userId = userContext.UserId;
        var departmentIds = await context.UserDepartments
            .AsNoTracking()
            .Where(assignment => assignment.UserId == userId && !assignment.IsDeleted)
            .Select(assignment => assignment.DepartmentId)
            .ToListAsync(cancellationToken);

        if (departmentIds.Count == 0)
        {
            return false;
        }

        return await context.RepositoryAssignments
            .AsNoTracking()
            .AnyAsync(assignment =>
                assignment.RepositoryId == repository.Id &&
                departmentIds.Contains(assignment.DepartmentId) &&
                !assignment.IsDeleted, cancellationToken);
    }
}
