using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MultiSiteIkas.Core.Events;

/// <summary>
/// Event'leri aynı process içinde, registered IDomainEventHandler<T>'lere dağıtır.
/// Handler'lardan biri atarsa diğerleri yine de çalışır; hata logger'a geçer.
/// </summary>
public sealed class InProcessDomainEventPublisher(
    IServiceProvider services,
    ILogger<InProcessDomainEventPublisher> logger) : IDomainEventPublisher
{
    public async Task PublishAsync<TEvent>(TEvent @event, CancellationToken ct = default)
        where TEvent : IDomainEvent
    {
        using var scope = services.CreateScope();
        var handlers = scope.ServiceProvider.GetServices<IDomainEventHandler<TEvent>>().ToList();

        if (handlers.Count == 0)
        {
            logger.LogDebug("No handler registered for {EventType}", typeof(TEvent).Name);
            return;
        }

        foreach (var handler in handlers)
        {
            try
            {
                await handler.HandleAsync(@event, ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Handler {Handler} failed for {EventType}",
                    handler.GetType().Name, typeof(TEvent).Name);
            }
        }
    }
}
