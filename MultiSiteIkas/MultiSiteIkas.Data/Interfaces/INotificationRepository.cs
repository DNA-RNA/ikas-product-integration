using MultiSiteIkas.Data.Entities;

namespace MultiSiteIkas.Data.Interfaces;

public interface INotificationRepository
{
    Task<long> InsertAsync(Notification notification, CancellationToken ct = default);

    Task<IEnumerable<Notification>> GetForUserAsync(
        long userId,
        bool unreadOnly = false,
        int limit = 50,
        CancellationToken ct = default);

    Task<int> GetUnreadCountAsync(long userId, CancellationToken ct = default);

    Task<bool> MarkReadAsync(long id, long userId, CancellationToken ct = default);
    Task<int> MarkAllReadAsync(long userId, CancellationToken ct = default);
}
