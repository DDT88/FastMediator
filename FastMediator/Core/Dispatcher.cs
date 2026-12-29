using System;
using System.Threading;
using System.Threading.Tasks;
using FastMediator.Dispatch;
using FastMediator.Interfaces;

namespace FastMediator.Core
{
    /// <summary>
    /// Punto di ingresso del mediator. Risolve handler e behaviors dallo scope corrente
    /// (ambient): è registrato come scoped, quindi in una richiesta web le dipendenze
    /// scoped degli handler condividono lo scope della richiesta. Gli invoker
    /// tipizzati sono condivisi tramite <see cref="DispatcherRegistry"/> (singleton).
    /// </summary>
    public sealed class Dispatcher
    {
        private readonly IServiceProvider _provider;
        private readonly DispatcherRegistry _registry;

        /// <summary>
        /// Inizializza una nuova istanza del dispatcher.
        /// </summary>
        public Dispatcher(IServiceProvider provider, DispatcherRegistry registry)
        {
            _provider = provider ?? throw new ArgumentNullException(nameof(provider));
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        }

        /// <summary>
        /// Invia una richiesta e restituisce la risposta prodotta dal relativo handler.
        /// </summary>
        public TResponse Send<TResponse>(IRequest<TResponse> request)
        {
            if (request is null) throw new ArgumentNullException(nameof(request));

            return _registry.GetRequest<TResponse>(request.GetType()).Invoke(request, _provider);
        }

        /// <summary>
        /// Invia una richiesta asincrona e restituisce la risposta prodotta dal relativo handler.
        /// </summary>
        public Task<TResponse> SendAsync<TResponse>(IAsyncRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            if (request is null) throw new ArgumentNullException(nameof(request));

            try
            {
                return _registry.GetAsyncRequest<TResponse>(request.GetType()).InvokeAsync(request, _provider, cancellationToken);
            }
            catch (Exception ex)
            {
                // Gli errori sincroni (handler mancante, handler non async) arrivano comunque tramite il task.
                return PipelineResolver.Faulted<TResponse>(ex);
            }
        }

        /// <summary>
        /// Pubblica una notifica a tutti gli handler registrati. La selezione degli handler
        /// usa il tipo a runtime della notifica, non quello dichiarato dalla variabile.
        /// </summary>
        public void Publish<TNotification>(TNotification notification) where TNotification : INotification
        {
            if (notification is null) throw new ArgumentNullException(nameof(notification));

            _registry.GetNotification(notification.GetType()).Invoke(notification, _provider);
        }

        /// <summary>
        /// Pubblica una notifica asincrona a tutti gli handler registrati eseguendoli in parallelo.
        /// </summary>
        public Task PublishAsync<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : IAsyncNotification
        {
            if (notification is null) throw new ArgumentNullException(nameof(notification));

            return _registry.GetAsyncNotification(notification.GetType()).InvokeParallel(notification, _provider, cancellationToken);
        }

        /// <summary>
        /// Pubblica una notifica asincrona eseguendo gli handler in modo sequenziale.
        /// </summary>
        public Task PublishAsyncSequential<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : IAsyncNotification
        {
            if (notification is null) throw new ArgumentNullException(nameof(notification));

            return _registry.GetAsyncNotification(notification.GetType()).InvokeSequential(notification, _provider, cancellationToken);
        }

        #region Diagnostica

        private const string StatsObsolete = "Gli hit non sono tracciati, per non rallentare il dispatch. Usare le proprietà *CacheSize.";

        /// <summary>Numero di tipi di richiesta già preparati per il dispatch.</summary>
        public int RequestHandlerCacheSize => _registry.RequestCount;

        /// <summary>Numero di tipi di notifica già preparati per il dispatch.</summary>
        public int NotificationHandlerCacheSize => _registry.NotificationCount;

        /// <summary>Numero di tipi di richiesta asincrona già preparati per il dispatch.</summary>
        public int AsyncRequestHandlerCacheSize => _registry.AsyncRequestCount;

        /// <summary>Numero di tipi di notifica asincrona già preparati per il dispatch.</summary>
        public int AsyncNotificationHandlerCacheSize => _registry.AsyncNotificationCount;

        /// <summary>Statistiche della cache delle richieste: gli hit non sono tracciati.</summary>
        [Obsolete(StatsObsolete)]
        public (int Hits, int Misses) GetRequestHandlerCacheStats() => (0, _registry.RequestCount);

        /// <summary>Statistiche della cache delle notifiche: gli hit non sono tracciati.</summary>
        [Obsolete(StatsObsolete)]
        public (int Hits, int Misses) GetNotificationHandlerCacheStats() => (0, _registry.NotificationCount);

        /// <summary>Statistiche della cache delle richieste asincrone: gli hit non sono tracciati.</summary>
        [Obsolete(StatsObsolete)]
        public (int Hits, int Misses) GetAsyncRequestHandlerCacheStats() => (0, _registry.AsyncRequestCount);

        /// <summary>Statistiche della cache delle notifiche asincrone: gli hit non sono tracciati.</summary>
        [Obsolete(StatsObsolete)]
        public (int Hits, int Misses) GetAsyncNotificationHandlerCacheStats() => (0, _registry.AsyncNotificationCount);

        #endregion
    }
}
