using Dapper;
using MultiSiteIkas.Data.Connections;
using MultiSiteIkas.Data.Entities;
using MultiSiteIkas.Data.Interfaces;

namespace MultiSiteIkas.Data.Repositories;

public sealed class ProductHistoryRepository(IDbConnectionFactory factory) : IProductHistoryRepository
{
    public async Task<long> InsertAsync(ProductHistory entry, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO product_history (
                product_id, sku, xml_source_id, field_name,
                old_value, new_value, changed_at, detected_in_transfer_log_id
            ) VALUES (
                @ProductId, @Sku, @XmlSourceId, @FieldName,
                @OldValue, @NewValue, NOW(), @DetectedInTransferLogId
            )
            RETURNING id
            """;
        using var conn = factory.CreateConnection();
        return await conn.ExecuteScalarAsync<long>(sql, entry);
    }

    public async Task<int> BulkInsertAsync(IEnumerable<ProductHistory> entries, CancellationToken ct = default)
    {
        var list = entries as IList<ProductHistory> ?? entries.ToList();
        if (list.Count == 0) return 0;

        const string sql = """
            INSERT INTO product_history (
                product_id, sku, xml_source_id, field_name,
                old_value, new_value, changed_at, detected_in_transfer_log_id
            ) VALUES (
                @ProductId, @Sku, @XmlSourceId, @FieldName,
                @OldValue, @NewValue, NOW(), @DetectedInTransferLogId
            )
            """;
        using var conn = factory.CreateConnection();
        return await conn.ExecuteAsync(sql, list);
    }

    public async Task<IEnumerable<ProductHistory>> GetBySkuAsync(
        string sku, long? xmlSourceId = null, int days = 30, CancellationToken ct = default)
    {
        var where = "sku = @sku AND changed_at >= NOW() - (@days || ' days')::interval";
        if (xmlSourceId.HasValue) where += " AND xml_source_id = @xmlSourceId";

        using var conn = factory.CreateConnection();
        return await conn.QueryAsync<ProductHistory>(
            $"SELECT * FROM product_history WHERE {where} ORDER BY changed_at DESC",
            new { sku, xmlSourceId, days });
    }

    public async Task<IEnumerable<ProductHistory>> GetByProductIdAsync(
        long productId, int days = 30, CancellationToken ct = default)
    {
        using var conn = factory.CreateConnection();
        return await conn.QueryAsync<ProductHistory>("""
            SELECT * FROM product_history
            WHERE product_id = @productId AND changed_at >= NOW() - (@days || ' days')::interval
            ORDER BY changed_at DESC
            """, new { productId, days });
    }
}
