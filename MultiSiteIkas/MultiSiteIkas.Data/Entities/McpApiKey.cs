namespace MultiSiteIkas.Data.Entities;

/// <summary>
/// Kullanıcının MCP client'larına verdiği API key'lerinin sunucu kaydı.
/// Plaintext key saklanmaz — sadece BCrypt hash. Kullanıcıya sadece oluşturma anında bir kez gösterilir.
/// Revoke için yeni satır değil, mevcut satırın revoked_at'i set edilir.
/// </summary>
public class McpApiKey
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string KeyHash { get; set; } = null!;
    public string Label { get; set; } = null!;
    public DateTime? LastUsedAt { get; set; }
    public DateTime CreatedDate { get; set; }
    public DateTime? RevokedAt { get; set; }
}
