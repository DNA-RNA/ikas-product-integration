using MultiSiteIkas.Data.Entities;

namespace MultiSiteIkas.Data.Interfaces;

public interface IAppUserRepository
{
    Task<AppUser?> GetByIdAsync(long id, CancellationToken ct = default);
    Task<AppUser?> GetByUsernameAsync(string username, CancellationToken ct = default);
    Task<long> CreateAsync(AppUser user, CancellationToken ct = default);
    Task<bool> UpdateAsync(AppUser user, CancellationToken ct = default);

    /// <summary>
    /// Role'a göre aktif kullanıcıları döner.
    /// companyId geçilirse o company'ye bağlı olanlar (admin için NULL = tüm admin'ler).
    /// </summary>
    Task<IEnumerable<AppUser>> GetByRoleAsync(string role, long? companyId = null, CancellationToken ct = default);
}
