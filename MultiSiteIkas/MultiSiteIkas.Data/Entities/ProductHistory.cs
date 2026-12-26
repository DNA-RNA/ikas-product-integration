namespace MultiSiteIkas.Data.Entities;

public class ProductHistory
{
    public long Id { get; set; }
    public long ProductId { get; set; }
    public string Sku { get; set; } = null!;
    public long XmlSourceId { get; set; }
    public string FieldName { get; set; } = null!; // 'name' | 'category_path' | 'sale_price' | 'original_price' | 'stock_quantity' | 'is_deleted'
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public DateTime ChangedAt { get; set; }
    public long? DetectedInTransferLogId { get; set; }
}
