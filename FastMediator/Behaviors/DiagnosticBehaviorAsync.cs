using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastMediator.Configuration;
using FastMediator.Interfaces;
using FastMediator.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FastMediator.Behaviors
{
    /// <summary>
    /// Behavior che aggiunge diagnostica alle richieste asincrone
    /// </summary>
    /// <typeparam name="TRequest">Il tipo di richiesta</typeparam>
    /// <typeparam name="TResponse">Il tipo di risposta</typeparam>
    public class DiagnosticBehaviorAsync<TRequest, TResponse> : IPipelineBehaviorAsync<TRequest, TResponse>, IOrderedPipelineBehavior
        where TRequest : IAsyncRequest<TResponse>
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<DiagnosticBehaviorAsync<TRequest, TResponse>> _logger;

        /// <summary>
        /// Inizializza una nuova istanza del behavior di diagnostica
        /// </summary>
        public DiagnosticBehaviorAsync(IServiceProvider serviceProvider, FastMediatorOptions options)
        {
            _serviceProvider = serviceProvider;
            _logger = MediatorLoggerFactory.CreateLogger<DiagnosticBehaviorAsync<TRequest, TResponse>>(options);
        }

        /// <summary>Priorità molto bassa: eseguito per ultimo.</summary>
        public int Order => 999;

        /// <inheritdoc />
        public Task<TResponse> HandleAsync(TRequest request, Func<TRequest, CancellationToken, Task<TResponse>> next, CancellationToken cancellationToken = default)
        {
            if (_logger.IsEnabled(LogLevel.Debug))
                LogPipeline();

            return next(request, cancellationToken);
        }

        private void LogPipeline()
        {
            var behaviors = _serviceProvider.GetServices<IPipelineBehaviorAsync<TRequest, TResponse>>().ToList();

            _logger.LogDebug("----- PIPELINE ASINCRONA PER {RequestType} -----", typeof(TRequest).Name);
            _logger.LogDebug("Behaviors registrati: {BehaviorCount}", behaviors.Count);

            foreach (var behavior in behaviors)
            {
                // Le istanze sono transient: il confronto va fatto sul tipo.
                if (behavior.GetType() == GetType()) continue;

                if (behavior is IOrderedPipelineBehavior ordered)
                    _logger.LogDebug("- {Behavior} (Ordine: {Order})", behavior.GetType().Name, ordered.Order);
                else
                    _logger.LogDebug("- {Behavior}", behavior.GetType().Name);
            }

            _logger.LogDebug("----- FINE DIAGNOSTICA -----");
        }
    }
}
