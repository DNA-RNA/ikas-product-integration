namespace MultiSiteIkas.Core.Events;

/// <summary>
/// Bir ürünün bir veya birden fazla alanı değiştiğinde yayınlanır.
/// Her değişen alan Changes listesinde ayrı bir item olarak gelir.
/// </summary>
public sealed record ProductChangedEvent(
    long ProductId,
    string Sku,
    long XmlSourceId,
    long SourceCompanyId,
    IReadOnlyList<ProductFieldChange> Changes,
    DateTime OccurredAt) : IDomainEvent;

public sealed record ProductFieldChange(
    string FieldName,
    string? OldValue,
    string? NewValue);

/// <summary>
/// Ürün XML'den düştü (soft delete).
/// </summary>
public sealed record ProductDeletedEvent(
    long ProductId,
    string Sku,
    long XmlSourceId,
    long SourceCompanyId,
    DateTime OccurredAt) : IDomainEvent;

/// <summary>
/// Belirli bir (product, target_company) için transfer başarısız oldu.
/// ConsecutiveFailures, product_transfers.retry_count snapshot'ı.
/// </summary>
public sealed record TransferFailedEvent(
    long SourceProductId,
    string Sku,
    long TargetCompanyId,
    int ConsecutiveFailures,
    string? ErrorMessage,
    DateTime OccurredAt) : IDomainEvent;
