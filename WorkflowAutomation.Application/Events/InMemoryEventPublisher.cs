using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace WorkflowAutomation.Application.Events
{
    // Dispatches events in-process to every registered IEventHandler<T>.
    // A failing handler is logged and never breaks the caller's operation.
    public class InMemoryEventPublisher : IEventPublisher
    {
        private readonly IServiceProvider _provider;
        private readonly ILogger<InMemoryEventPublisher> _logger;

        public InMemoryEventPublisher(IServiceProvider provider, ILogger<InMemoryEventPublisher> logger)
        {
            _provider = provider;
            _logger = logger;
        }

        public async Task PublishAsync<TEvent>(TEvent domainEvent, CancellationToken cancellationToken = default)
            where TEvent : IDomainEvent
        {
            foreach (var handler in _provider.GetServices<IEventHandler<TEvent>>())
            {
                try
                {
                    await handler.HandleAsync(domainEvent, cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Handler {Handler} failed for event {Event}",
                        handler.GetType().Name, typeof(TEvent).Name);
                }
            }
        }
    }
}
