using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MultiSiteIkas.API.Models.Responses;
using MultiSiteIkas.Data.Interfaces;

namespace MultiSiteIkas.API.Controllers;

[ApiController]
[Route("api/products")]
[Authorize]
public class ProductsController(IProductRepository repo, IProductHistoryRepository historyRepo) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetPaged(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] long? xmlSourceId = null,
        [FromQuery] string? search = null,
        [FromQuery] bool? isActive = null,
        [FromQuery] string? sortField = null,
        [FromQuery] string? sortDir = null,
        CancellationToken ct = default)
    {
        // Müşteri sadece kendi şirketinin kaynak ürünlerini göremez (ürünler master kaynaktan geliyor)
        // Admin her şeyi görür
        long? companyId = User.IsInRole("admin") ? null :
            User.FindFirst("company_id")?.Value is string v ? long.Parse(v) : null;

        var result = await repo.GetPagedAsync(page, pageSize, xmlSourceId, companyId, search, isActive, sortField, sortDir, ct);
        return Ok(PagedResponse<ProductDto>.From(
            (result.Items.Select(ProductDto.From), result.TotalCount), page, pageSize));
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> GetById(long id, CancellationToken ct)
    {
        var product = await repo.GetByIdAsync(id, ct);
        return product is null ? NotFound() : Ok(ProductDto.From(product));
    }

    /// <summary>
    /// SKU'nun son N günlük değişim timeline'ı.
    /// Admin tüm xml_source'lar; supplier/merchant kendi erişim sınırları.
    /// </summary>
    [HttpGet("sku/{sku}/history")]
    public async Task<IActionResult> GetHistoryBySku(string sku, [FromQuery] int days = 30, CancellationToken ct = default)
    {
        if (days <= 0 || days > 365) days = 30;

        var entries = await historyRepo.GetBySkuAsync(sku, null, days, ct);
        var list = entries.ToList();

        // Role-based filtering: supplier sadece kendi xml_source'larının history'sini, merchant ilgili olanları
        if (!User.IsInRole("admin") && User.FindFirst("company_id")?.Value is string cidStr && long.TryParse(cidStr, out var cid))
        {
            // supplier: products.company_id == cid olanlar → o product_id'ler
            // Basitlik: list zaten SKU bazlı; SKU'nun ait olduğu ürünü çek ve filtrele
            var product = list.FirstOrDefault();
            if (product is null) return Ok(Array.Empty<object>());
            var srcProduct = await repo.GetByIdAsync(product.ProductId, ct);
            if (srcProduct is null) return Ok(Array.Empty<object>());

            if (User.IsInRole("supplier") && srcProduct.CompanyId != cid)
                return Forbid();
            // merchant için erişim kontrolü ileride site_mapping üzerinden doğrulanacak (MVP: izin ver)
        }

        return Ok(list);
    }
}
