using System.Text.Json;
using Microsoft.Extensions.Logging;
using MultiSiteIkas.Core.Interfaces;
using MultiSiteIkas.Core.Services;
using MultiSiteIkas.Data.Entities;
using MultiSiteIkas.Data.Interfaces;

namespace MultiSiteIkas.Core.Xml;

public sealed class XmlPullService(
    IHttpClientFactory httpFactory,
    IXmlParsingService parser,
    IXmlSourceRepository xmlSources,
    IProductRepository products,
    IProductDiffService diff,
    ILogger<XmlPullService> logger) : IXmlPullService
{
    public async Task<XmlPullResult> PullAsync(long xmlSourceId, CancellationToken ct = default)
    {
        var start = DateTime.UtcNow;

        var source = await xmlSources.GetByIdAsync(xmlSourceId, ct)
            ?? throw new InvalidOperationException($"XmlSource {xmlSourceId} bulunamadı");

        logger.LogInformation("XML pull başlatıldı: {Id} ({Name})", source.Id, source.Name);

        try
        {
            // 1) Diff için upsert ÖNCESİ snapshot
            var existingList = await products.GetAllByXmlSourceIdAsync(source.Id, ct);
            var existingBySku = existingList.ToDictionary(p => p.Sku, p => p, StringComparer.Ordinal);

            // 2) XML indir + parse
            var http = httpFactory.CreateClient("XmlDownloader");
            using var response = await http.GetAsync(source.XmlUrl, ct);
            response.EnsureSuccessStatusCode();

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            var parsed = await parser.ParseAsync(stream, ct);

            logger.LogInformation("{Count} ürün parse edildi", parsed.Count);

            var entities = parsed.Select(p => new Product
            {
                CompanyId    = source.SourceCompanyId,
                XmlSourceId  = source.Id,
                ExternalId   = p.ExternalId,
                Sku          = p.Sku,
                Barcode      = p.Barcode,
                Name         = p.Name,
                Description  = p.Description,
                CategoryPath = p.CategoryPath,
                Brand        = p.Brand,
                OriginalPrice = p.OriginalPrice,
                SalePrice    = p.SalePrice,
                DiscountPrice = p.DiscountPrice,
                Currency     = p.Currency,
                StockQuantity = p.StockQuantity,
                Weight       = p.Weight,
                ImagesJson   = p.Images.Count > 0 ? JsonSerializer.Serialize(p.Images) : null,
                AttributesJson = p.Attributes.Count > 0 ? JsonSerializer.Serialize(p.Attributes) : null,
                IsActive     = true,
                IsDeleted    = false
            }).ToList();

            // 3) Upsert — Id'leri topla (diff servisi id'ye ihtiyaç duyuyor)
            foreach (var e in entities)
                e.Id = await products.UpsertAsync(e, ct);

            // 4) Diff + history + event publish
            await diff.ProcessAsync(source.Id, source.SourceCompanyId, existingBySku, entities, ct);

            await xmlSources.UpdateSyncStatusAsync(
                source.Id, "Success",
                DateTime.UtcNow.AddHours(source.SyncFrequencyHours), ct);

            var duration = DateTime.UtcNow - start;
            logger.LogInformation("XML pull tamamlandı: {Upserted} upsert, {Duration:g}", entities.Count, duration);

            return new XmlPullResult
            {
                XmlSourceId   = xmlSourceId,
                ProductsFound = parsed.Count,
                Upserted      = entities.Count,
                Duration      = duration
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "XML pull başarısız: source {Id}", xmlSourceId);
            await xmlSources.UpdateSyncStatusAsync(source.Id, "Failed", DateTime.UtcNow.AddHours(1), ct);

            return new XmlPullResult
            {
                XmlSourceId = xmlSourceId,
                Duration    = DateTime.UtcNow - start,
                Error       = ex.Message
            };
        }
    }
}
