using System;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using FastMediator.Configuration;
using FastMediator.Interfaces;
using FastMediator.Logging;
using Microsoft.Extensions.Logging;

namespace FastMediator.Behaviors
{
    /// <summary>
    /// Behavior che registra i log dettagliati delle richieste asincrone
    /// </summary>
    /// <typeparam name="TRequest">Il tipo di richiesta</typeparam>
    /// <typeparam name="TResponse">Il tipo di risposta</typeparam>
    public class LoggingBehaviorAsync<TRequest, TResponse> : IPipelineBehaviorAsync<TRequest, TResponse>, IOrderedPipelineBehavior
        where TRequest : IAsyncRequest<TResponse>
    {
        private readonly ILogger _logger;

        /// <summary>
        /// Inizializza una nuova istanza del behavior di logging
        /// </summary>
        public LoggingBehaviorAsync(FastMediatorOptions options)
        {
            _logger = MediatorLoggerFactory.CreateLogger<LoggingBehaviorAsync<TRequest, TResponse>>(options);
        }

        /// <summary>Priorità media-alta: eseguito presto, ma dopo la validazione.</summary>
        public int Order => 10;

        /// <inheritdoc />
        public async Task<TResponse> HandleAsync(TRequest request, Func<TRequest, CancellationToken, Task<TResponse>> next, CancellationToken cancellationToken = default)
        {
            // Disabilitato anche per gli errori: nessun costo di serializzazione.
            if (!_logger.IsEnabled(LogLevel.Error))
                return await next(request, cancellationToken).ConfigureAwait(false);

            var requestType = typeof(TRequest).Name;
            var requestId = Guid.NewGuid().ToString("N");
            RequestLog.Request(_logger, requestId, requestType, request);

            var start = Stopwatch.GetTimestamp();
            TResponse response;
            try
            {
                response = await next(request, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                RequestLog.Failure(_logger, requestId, requestType, Stopwatch.GetElapsedTime(start), ex);
                throw;
            }

            RequestLog.Response(_logger, requestId, requestType, Stopwatch.GetElapsedTime(start), response);
            return response;
        }
    }
}
