using Dapper;
using MultiSiteIkas.Data.Connections;
using MultiSiteIkas.Data.Entities;
using MultiSiteIkas.Data.Interfaces;

namespace MultiSiteIkas.Data.Repositories;

public sealed class NotificationRepository(IDbConnectionFactory factory) : INotificationRepository
{
    public async Task<long> InsertAsync(Notification notification, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO notifications (user_id, rule_id, type, payload_json, is_read, created_date)
            VALUES (@UserId, @RuleId, @Type, @PayloadJson::jsonb, @IsRead, NOW())
            RETURNING id
            """;
        using var conn = factory.CreateConnection();
        return await conn.ExecuteScalarAsync<long>(sql, notification);
    }

    public async Task<IEnumerable<Notification>> GetForUserAsync(
        long userId, bool unreadOnly = false, int limit = 50, CancellationToken ct = default)
    {
        var where = "user_id = @userId";
        if (unreadOnly) where += " AND is_read = FALSE";
        if (limit <= 0) limit = 50;

        using var conn = factory.CreateConnection();
        return await conn.QueryAsync<Notification>(
            $"SELECT * FROM notifications WHERE {where} ORDER BY created_date DESC LIMIT @limit",
            new { userId, limit });
    }

    public async Task<int> GetUnreadCountAsync(long userId, CancellationToken ct = default)
    {
        using var conn = factory.CreateConnection();
        return await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*)::int FROM notifications WHERE user_id = @userId AND is_read = FALSE",
            new { userId });
    }

    public async Task<bool> MarkReadAsync(long id, long userId, CancellationToken ct = default)
    {
        using var conn = factory.CreateConnection();
        return await conn.ExecuteAsync("""
            UPDATE notifications
            SET is_read = TRUE, read_at = NOW()
            WHERE id = @id AND user_id = @userId AND is_read = FALSE
            """, new { id, userId }) > 0;
    }

    public async Task<int> MarkAllReadAsync(long userId, CancellationToken ct = default)
    {
        using var conn = factory.CreateConnection();
        return await conn.ExecuteAsync("""
            UPDATE notifications
            SET is_read = TRUE, read_at = NOW()
            WHERE user_id = @userId AND is_read = FALSE
            """, new { userId });
    }
}
