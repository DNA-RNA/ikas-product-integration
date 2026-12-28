using System.Globalization;
using Microsoft.Extensions.Logging;
using MultiSiteIkas.Core.Events;
using MultiSiteIkas.Data.Entities;
using MultiSiteIkas.Data.Interfaces;

namespace MultiSiteIkas.Core.Services;

public interface IProductDiffService
{
    /// <summary>
    /// XML pull akışının upsert adımından SONRA çağrılır.
    /// existingBySku: upsert ÖNCESİ snapshot (eski değerler).
    /// upserted:      upsert sonrası ürünler (yeni değerler, Product.Id dolu).
    /// </summary>
    Task ProcessAsync(
        long xmlSourceId,
        long sourceCompanyId,
        IReadOnlyDictionary<string, Product> existingBySku,
        IReadOnlyList<Product> upserted,
        CancellationToken ct = default);
}

public sealed class ProductDiffService(
    IProductHistoryRepository history,
    IProductRepository products,
    IDomainEventPublisher events,
    ILogger<ProductDiffService> logger) : IProductDiffService
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public async Task ProcessAsync(
        long xmlSourceId,
        long sourceCompanyId,
        IReadOnlyDictionary<string, Product> existingBySku,
        IReadOnlyList<Product> upserted,
        CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var historyBatch = new List<ProductHistory>();
        var changedEvents = new List<ProductChangedEvent>();
        var deletedEvents = new List<ProductDeletedEvent>();

        var currentSkus = new HashSet<string>(upserted.Count);

        foreach (var newP in upserted)
        {
            currentSkus.Add(newP.Sku);
            if (!existingBySku.TryGetValue(newP.Sku, out var old))
                continue; // yeni ürün — history yok

            var changes = Diff(old, newP);
            if (changes.Count == 0) continue;

            foreach (var c in changes)
            {
                historyBatch.Add(new ProductHistory
                {
                    ProductId   = newP.Id,
                    Sku         = newP.Sku,
                    XmlSourceId = xmlSourceId,
                    FieldName   = c.FieldName,
                    OldValue    = c.OldValue,
                    NewValue    = c.NewValue
                });
            }

            changedEvents.Add(new ProductChangedEvent(
                newP.Id, newP.Sku, xmlSourceId, sourceCompanyId, changes, now));
        }

        // XML'den düşenler → soft delete
        foreach (var kv in existingBySku)
        {
            if (currentSkus.Contains(kv.Key)) continue;
            if (kv.Value.IsDeleted) continue; // zaten silinmiş

            await products.MarkDeletedAsync(kv.Value.Id, ct);

            historyBatch.Add(new ProductHistory
            {
                ProductId   = kv.Value.Id,
                Sku         = kv.Key,
                XmlSourceId = xmlSourceId,
                FieldName   = "is_deleted",
                OldValue    = "false",
                NewValue    = "true"
            });

            deletedEvents.Add(new ProductDeletedEvent(
                kv.Value.Id, kv.Key, xmlSourceId, sourceCompanyId, now));
        }

        if (historyBatch.Count > 0)
        {
            await history.BulkInsertAsync(historyBatch, ct);
            logger.LogInformation("product_history: {Count} satır yazıldı (source={XmlSourceId})",
                historyBatch.Count, xmlSourceId);
        }

        foreach (var e in changedEvents)
            await events.PublishAsync(e, ct);
        foreach (var e in deletedEvents)
            await events.PublishAsync(e, ct);
    }

    private static List<ProductFieldChange> Diff(Product old, Product neu)
    {
        var list = new List<ProductFieldChange>();

        if (!StringEq(old.Name, neu.Name))
            list.Add(new ProductFieldChange("name", old.Name, neu.Name));

        if (!StringEq(old.CategoryPath, neu.CategoryPath))
            list.Add(new ProductFieldChange("category_path", old.CategoryPath, neu.CategoryPath));

        if (old.SalePrice != neu.SalePrice)
            list.Add(new ProductFieldChange("sale_price",
                old.SalePrice.ToString(Inv), neu.SalePrice.ToString(Inv)));

        if (old.OriginalPrice != neu.OriginalPrice)
            list.Add(new ProductFieldChange("original_price",
                old.OriginalPrice.ToString(Inv), neu.OriginalPrice.ToString(Inv)));

        if (old.StockQuantity != neu.StockQuantity)
            list.Add(new ProductFieldChange("stock_quantity",
                old.StockQuantity.ToString(Inv), neu.StockQuantity.ToString(Inv)));

        // XML'de daha önce silinmiş olarak işaretlenmiş ama tekrar görüldü → reactivate
        if (old.IsDeleted && !neu.IsDeleted)
            list.Add(new ProductFieldChange("is_deleted", "true", "false"));

        return list;
    }

    private static bool StringEq(string? a, string? b) =>
        string.Equals(a ?? "", b ?? "", StringComparison.Ordinal);
}
