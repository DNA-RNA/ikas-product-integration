using MultiSiteIkas.Data.Entities;

namespace MultiSiteIkas.Data.Interfaces;

public interface IProductHistoryRepository
{
    Task<long> InsertAsync(ProductHistory entry, CancellationToken ct = default);
    Task<int> BulkInsertAsync(IEnumerable<ProductHistory> entries, CancellationToken ct = default);

    Task<IEnumerable<ProductHistory>> GetBySkuAsync(
        string sku,
        long? xmlSourceId = null,
        int days = 30,
        CancellationToken ct = default);

    Task<IEnumerable<ProductHistory>> GetByProductIdAsync(
        long productId,
        int days = 30,
        CancellationToken ct = default);
}
