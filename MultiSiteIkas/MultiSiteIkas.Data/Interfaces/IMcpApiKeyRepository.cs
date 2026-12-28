using MultiSiteIkas.Data.Entities;

namespace MultiSiteIkas.Data.Interfaces;

public interface IMcpApiKeyRepository
{
    Task<long> CreateAsync(McpApiKey key, CancellationToken ct = default);

    Task<IEnumerable<McpApiKey>> GetByUserIdAsync(long userId, bool includeRevoked = false, CancellationToken ct = default);

    /// <summary>
    /// Auth hot path: aktif (revoke edilmemiş) tüm key hash'lerini user bilgisi ile çek.
    /// MCP server her request'te bunu çağırıp BCrypt.Verify ile match arar — index küçük tutulmalı.
    /// </summary>
    Task<IEnumerable<McpApiKeyWithUser>> GetActiveWithUserAsync(CancellationToken ct = default);

    Task<bool> TouchLastUsedAsync(long id, CancellationToken ct = default);

    Task<bool> RevokeAsync(long id, long userId, CancellationToken ct = default);
}

/// <summary>
/// Join'li DTO: key_hash + user'ın auth için gerekli alanları tek sorguda.
/// </summary>
public sealed class McpApiKeyWithUser
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string KeyHash { get; set; } = null!;
    public string Username { get; set; } = null!;
    public string Role { get; set; } = null!;
    public long? CompanyId { get; set; }
}
