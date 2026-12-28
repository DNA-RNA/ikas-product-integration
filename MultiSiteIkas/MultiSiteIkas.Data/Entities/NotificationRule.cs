namespace MultiSiteIkas.Data.Entities;

public class NotificationRule
{
    public long Id { get; set; }
    public long? CompanyId { get; set; }          // NULL = tüm company'ler için (admin varsayılanı)
    public string Type { get; set; } = null!;     // 'price_change' | 'product_deleted' | 'transfer_failed'
    public string ThresholdJson { get; set; } = "{}";
    public bool Enabled { get; set; } = true;
    public DateTime CreatedDate { get; set; }
    public DateTime? UpdatedDate { get; set; }
}
