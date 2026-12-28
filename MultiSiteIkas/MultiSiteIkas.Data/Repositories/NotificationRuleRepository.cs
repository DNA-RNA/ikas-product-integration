using Dapper;
using MultiSiteIkas.Data.Connections;
using MultiSiteIkas.Data.Entities;
using MultiSiteIkas.Data.Interfaces;

namespace MultiSiteIkas.Data.Repositories;

public sealed class NotificationRuleRepository(IDbConnectionFactory factory) : INotificationRuleRepository
{
    public async Task<IEnumerable<NotificationRule>> GetAllAsync(CancellationToken ct = default)
    {
        using var conn = factory.CreateConnection();
        return await conn.QueryAsync<NotificationRule>(
            "SELECT * FROM notification_rules ORDER BY created_date DESC");
    }

    public async Task<IEnumerable<NotificationRule>> GetApplicableAsync(
        string type, long? companyId, CancellationToken ct = default)
    {
        using var conn = factory.CreateConnection();
        return await conn.QueryAsync<NotificationRule>("""
            SELECT * FROM notification_rules
            WHERE enabled = TRUE
              AND type = @type
              AND (company_id = @companyId OR company_id IS NULL)
            """, new { type, companyId });
    }

    public async Task<NotificationRule?> GetByIdAsync(long id, CancellationToken ct = default)
    {
        using var conn = factory.CreateConnection();
        return await conn.QuerySingleOrDefaultAsync<NotificationRule>(
            "SELECT * FROM notification_rules WHERE id = @id", new { id });
    }

    public async Task<long> InsertAsync(NotificationRule rule, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO notification_rules (company_id, type, threshold_json, enabled, created_date)
            VALUES (@CompanyId, @Type, @ThresholdJson::jsonb, @Enabled, NOW())
            RETURNING id
            """;
        using var conn = factory.CreateConnection();
        return await conn.ExecuteScalarAsync<long>(sql, rule);
    }

    public async Task<bool> UpdateAsync(NotificationRule rule, CancellationToken ct = default)
    {
        const string sql = """
            UPDATE notification_rules SET
                company_id     = @CompanyId,
                type           = @Type,
                threshold_json = @ThresholdJson::jsonb,
                enabled        = @Enabled,
                updated_date   = NOW()
            WHERE id = @Id
            """;
        using var conn = factory.CreateConnection();
        return await conn.ExecuteAsync(sql, rule) > 0;
    }

    public async Task<bool> DeleteAsync(long id, CancellationToken ct = default)
    {
        using var conn = factory.CreateConnection();
        return await conn.ExecuteAsync(
            "DELETE FROM notification_rules WHERE id = @id", new { id }) > 0;
    }
}
