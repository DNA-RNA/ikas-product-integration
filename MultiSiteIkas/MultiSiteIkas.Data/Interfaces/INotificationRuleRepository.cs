using MultiSiteIkas.Data.Entities;

namespace MultiSiteIkas.Data.Interfaces;

public interface INotificationRuleRepository
{
    Task<IEnumerable<NotificationRule>> GetAllAsync(CancellationToken ct = default);

    /// <summary>
    /// Verilen (type, companyId) için geçerli kuralları döner:
    /// — companyId eşleşen kural + companyId NULL olan (global) kural.
    /// </summary>
    Task<IEnumerable<NotificationRule>> GetApplicableAsync(
        string type,
        long? companyId,
        CancellationToken ct = default);

    Task<NotificationRule?> GetByIdAsync(long id, CancellationToken ct = default);
    Task<long> InsertAsync(NotificationRule rule, CancellationToken ct = default);
    Task<bool> UpdateAsync(NotificationRule rule, CancellationToken ct = default);
    Task<bool> DeleteAsync(long id, CancellationToken ct = default);
}
