using Dapper;
using MultiSiteIkas.Data.Connections;
using MultiSiteIkas.Data.Entities;
using MultiSiteIkas.Data.Interfaces;

namespace MultiSiteIkas.Data.Repositories;

public sealed class McpApiKeyRepository(IDbConnectionFactory factory) : IMcpApiKeyRepository
{
    public async Task<long> CreateAsync(McpApiKey key, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO mcp_api_keys (user_id, key_hash, label, created_date)
            VALUES (@UserId, @KeyHash, @Label, NOW())
            RETURNING id
            """;
        using var conn = factory.CreateConnection();
        return await conn.ExecuteScalarAsync<long>(sql, key);
    }

    public async Task<IEnumerable<McpApiKey>> GetByUserIdAsync(long userId, bool includeRevoked = false, CancellationToken ct = default)
    {
        var where = "user_id = @userId";
        if (!includeRevoked) where += " AND revoked_at IS NULL";

        using var conn = factory.CreateConnection();
        return await conn.QueryAsync<McpApiKey>(
            $"SELECT * FROM mcp_api_keys WHERE {where} ORDER BY created_date DESC",
            new { userId });
    }

    public async Task<IEnumerable<McpApiKeyWithUser>> GetActiveWithUserAsync(CancellationToken ct = default)
    {
        const string sql = """
            SELECT k.id              AS Id,
                   k.user_id         AS UserId,
                   k.key_hash        AS KeyHash,
                   u.username        AS Username,
                   u.role            AS Role,
                   u.company_id      AS CompanyId
            FROM mcp_api_keys k
            JOIN app_users u ON u.id = k.user_id
            WHERE k.revoked_at IS NULL AND u.is_active = TRUE
            """;
        using var conn = factory.CreateConnection();
        return await conn.QueryAsync<McpApiKeyWithUser>(sql);
    }

    public async Task<bool> TouchLastUsedAsync(long id, CancellationToken ct = default)
    {
        using var conn = factory.CreateConnection();
        return await conn.ExecuteAsync(
            "UPDATE mcp_api_keys SET last_used_at = NOW() WHERE id = @id",
            new { id }) > 0;
    }

    public async Task<bool> RevokeAsync(long id, long userId, CancellationToken ct = default)
    {
        using var conn = factory.CreateConnection();
        return await conn.ExecuteAsync(
            "UPDATE mcp_api_keys SET revoked_at = NOW() WHERE id = @id AND user_id = @userId AND revoked_at IS NULL",
            new { id, userId }) > 0;
    }
}
