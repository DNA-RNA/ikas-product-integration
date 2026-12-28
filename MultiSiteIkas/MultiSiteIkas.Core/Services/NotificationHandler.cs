using System.Text.Json;
using Microsoft.Extensions.Logging;
using MultiSiteIkas.Core.Events;
using MultiSiteIkas.Data.Entities;
using MultiSiteIkas.Data.Interfaces;

namespace MultiSiteIkas.Core.Services;

/// <summary>
/// Domain event'leri notification'a dönüştürür.
/// Rules: notification_rules tablosu (global veya company-specific).
/// Targets: admin + ilgili supplier/merchant kullanıcıları (role + company_id).
/// </summary>
public sealed class NotificationHandler(
    INotificationRuleRepository rules,
    INotificationRepository notifications,
    IAppUserRepository users,
    ISiteMappingRepository mappings,
    ILogger<NotificationHandler> logger)
    : IDomainEventHandler<ProductChangedEvent>,
      IDomainEventHandler<ProductDeletedEvent>,
      IDomainEventHandler<TransferFailedEvent>
{
    public async Task HandleAsync(ProductChangedEvent @event, CancellationToken ct = default)
    {
        // Sadece fiyat değişimlerine odaklan (name/category değişiklikleri de history'de kayıt oluyor
        // ama MVP'de alarm sadece price için)
        var priceChange = @event.Changes.FirstOrDefault(c => c.FieldName == "sale_price");
        if (priceChange is null) return;

        var applicable = await rules.GetApplicableAsync("price_change", @event.SourceCompanyId, ct);
        var firingRule = applicable.FirstOrDefault(r => PriceChangeFires(r, priceChange));
        if (firingRule is null) return;

        var payload = JsonSerializer.Serialize(new
        {
            sku           = @event.Sku,
            product_id    = @event.ProductId,
            xml_source_id = @event.XmlSourceId,
            old_price     = priceChange.OldValue,
            new_price     = priceChange.NewValue,
        });

        var targets = await ResolveTargetsForSourceAsync(@event.SourceCompanyId, @event.XmlSourceId, ct);
        await CreateForUsersAsync(targets, firingRule.Id, "price_change", payload, ct);

        logger.LogInformation("price_change notification: sku={Sku}, {TargetCount} kullanıcıya gönderildi",
            @event.Sku, targets.Count);
    }

    public async Task HandleAsync(ProductDeletedEvent @event, CancellationToken ct = default)
    {
        var applicable = await rules.GetApplicableAsync("product_deleted", @event.SourceCompanyId, ct);
        var firingRule = applicable.FirstOrDefault();
        if (firingRule is null) return;

        var payload = JsonSerializer.Serialize(new
        {
            sku           = @event.Sku,
            product_id    = @event.ProductId,
            xml_source_id = @event.XmlSourceId,
        });

        var targets = await ResolveTargetsForSourceAsync(@event.SourceCompanyId, @event.XmlSourceId, ct);
        await CreateForUsersAsync(targets, firingRule.Id, "product_deleted", payload, ct);

        logger.LogInformation("product_deleted notification: sku={Sku}, {TargetCount} kullanıcıya gönderildi",
            @event.Sku, targets.Count);
    }

    public async Task HandleAsync(TransferFailedEvent @event, CancellationToken ct = default)
    {
        var applicable = await rules.GetApplicableAsync("transfer_failed", @event.TargetCompanyId, ct);
        var firingRule = applicable.FirstOrDefault(r => TransferFailedFires(r, @event.ConsecutiveFailures));
        if (firingRule is null) return;

        var payload = JsonSerializer.Serialize(new
        {
            sku               = @event.Sku,
            source_product_id = @event.SourceProductId,
            target_company_id = @event.TargetCompanyId,
            consecutive       = @event.ConsecutiveFailures,
            error             = @event.ErrorMessage,
        });

        var targets = new List<AppUser>();
        targets.AddRange(await users.GetByRoleAsync("admin", null, ct));
        targets.AddRange(await users.GetByRoleAsync("merchant", @event.TargetCompanyId, ct));

        await CreateForUsersAsync(targets, firingRule.Id, "transfer_failed", payload, ct);

        logger.LogInformation("transfer_failed notification: sku={Sku}, target_company={TargetCompanyId}, {TargetCount} kullanıcıya",
            @event.Sku, @event.TargetCompanyId, targets.Count);
    }

    private static bool PriceChangeFires(NotificationRule rule, ProductFieldChange change)
    {
        if (!decimal.TryParse(change.OldValue, System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out var oldPrice)) return false;
        if (!decimal.TryParse(change.NewValue, System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out var newPrice)) return false;
        if (oldPrice == 0) return true; // 0'dan değişim her zaman anlamlı

        var pctThreshold = ReadDecimal(rule.ThresholdJson, "percent", 15m);
        var pct = Math.Abs((newPrice - oldPrice) / oldPrice) * 100m;
        return pct >= pctThreshold;
    }

    private static bool TransferFailedFires(NotificationRule rule, int consecutive)
    {
        var threshold = (int)ReadDecimal(rule.ThresholdJson, "consecutive", 3m);
        return consecutive >= threshold;
    }

    private static decimal ReadDecimal(string json, string key, decimal fallback)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty(key, out var v) &&
                v.ValueKind == JsonValueKind.Number &&
                v.TryGetDecimal(out var d))
                return d;
        }
        catch (JsonException) { }
        return fallback;
    }

    private async Task<List<AppUser>> ResolveTargetsForSourceAsync(
        long sourceCompanyId, long xmlSourceId, CancellationToken ct)
    {
        var list = new List<AppUser>();

        // Her zaman admin'ler
        list.AddRange(await users.GetByRoleAsync("admin", null, ct));

        // Supplier (XML kaynağının sahibi) kullanıcıları
        list.AddRange(await users.GetByRoleAsync("supplier", sourceCompanyId, ct));

        // Bu xml_source'u kullanan tüm merchant'lar
        var siteMappings = await mappings.GetByXmlSourceIdAsync(xmlSourceId, ct);
        var targetCompanyIds = siteMappings
            .Where(m => m.IsActive)
            .Select(m => m.TargetCompanyId)
            .Distinct();

        foreach (var cid in targetCompanyIds)
            list.AddRange(await users.GetByRoleAsync("merchant", cid, ct));

        // Aynı kullanıcı tekrar düşmesin
        return list.GroupBy(u => u.Id).Select(g => g.First()).ToList();
    }

    private async Task CreateForUsersAsync(
        IEnumerable<AppUser> targets, long ruleId, string type, string payloadJson, CancellationToken ct)
    {
        foreach (var user in targets)
        {
            await notifications.InsertAsync(new Notification
            {
                UserId      = user.Id,
                RuleId      = ruleId,
                Type        = type,
                PayloadJson = payloadJson,
                IsRead      = false
            }, ct);
        }
    }
}
