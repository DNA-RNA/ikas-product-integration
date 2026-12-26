namespace MultiSiteIkas.Data.Entities;

public class Notification
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public long? RuleId { get; set; }
    public string Type { get; set; } = null!;     // 'price_change' | 'product_deleted' | 'transfer_failed'
    public string PayloadJson { get; set; } = "{}";
    public bool IsRead { get; set; }
    public DateTime CreatedDate { get; set; }
    public DateTime? ReadAt { get; set; }
}
