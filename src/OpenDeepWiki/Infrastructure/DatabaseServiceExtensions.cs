using OpenDeepWiki.Postgresql;
using OpenDeepWiki.Sqlite;

namespace OpenDeepWiki.Infrastructure;

/// <summary>
/// 数据库服务扩展
/// </summary>
public static class DatabaseServiceExtensions
{
    /// <summary>
    /// 根据配置添加数据库服务
    /// </summary>
    public static IServiceCollection AddDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var dbType = configuration.GetValue<string>("Database:Type")?.ToLowerInvariant()
            ?? Environment.GetEnvironmentVariable("DB_TYPE")?.ToLowerInvariant()
            ?? "sqlite";

        var connectionString = configuration.GetConnectionString("Default")
            ?? Environment.GetEnvironmentVariable("CONNECTION_STRING")
            ?? GetDefaultConnectionString(dbType);

        return dbType switch
        {
            "sqlite" => services.AddOpenDeepWikiSqlite(connectionString),
            "postgresql" or "postgres" => services.AddOpenDeepWikiPostgresql(connectionString),
            _ => throw new InvalidOperationException($"不支持的数据库类型: {dbType}。支持的类型: sqlite, postgresql")
        };
    }

    private static string GetDefaultConnectionString(string dbType)
    {
        return dbType switch
        {
            "sqlite" => "Data Source=opendeepwiki.db",
            "postgresql" or "postgres" => "Host=localhost;Database=opendeepwiki;Username=postgres;Password=postgres",
            _ => throw new InvalidOperationException($"未知的数据库类型: {dbType}")
        };
    }
}
