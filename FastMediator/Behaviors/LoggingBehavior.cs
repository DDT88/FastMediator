using System;
using System.Diagnostics;
using FastMediator.Configuration;
using FastMediator.Interfaces;
using FastMediator.Logging;
using Microsoft.Extensions.Logging;

namespace FastMediator.Behaviors
{
    /// <summary>
    /// Behavior che registra i log dettagliati delle richieste
    /// </summary>
    /// <typeparam name="TRequest">Il tipo di richiesta</typeparam>
    /// <typeparam name="TResponse">Il tipo di risposta</typeparam>
    public class LoggingBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>, IOrderedPipelineBehavior
        where TRequest : IRequest<TResponse>
    {
        private readonly ILogger _logger;

        /// <summary>
        /// Inizializza una nuova istanza del behavior di logging
        /// </summary>
        public LoggingBehavior(FastMediatorOptions options)
        {
            _logger = MediatorLoggerFactory.CreateLogger<LoggingBehavior<TRequest, TResponse>>(options);
        }

        /// <summary>Priorità media-alta: eseguito presto, ma dopo la validazione.</summary>
        public int Order => 10;

        /// <inheritdoc />
        public TResponse Handle(TRequest request, Func<TRequest, TResponse> next)
        {
            // Disabilitato anche per gli errori: nessun costo di serializzazione.
            if (!_logger.IsEnabled(LogLevel.Error))
                return next(request);

            var requestType = typeof(TRequest).Name;
            var requestId = Guid.NewGuid().ToString("N");
            RequestLog.Request(_logger, requestId, requestType, request);

            var start = Stopwatch.GetTimestamp();
            TResponse response;
            try
            {
                response = next(request);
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
