using System;
using System.Diagnostics;
using FastMediator.Configuration;
using FastMediator.Interfaces;
using FastMediator.Logging;
using Microsoft.Extensions.Logging;

namespace FastMediator.Behaviors
{
    /// <summary>
    /// Behavior che misura il tempo di esecuzione delle richieste
    /// </summary>
    /// <typeparam name="TRequest">Il tipo di richiesta</typeparam>
    /// <typeparam name="TResponse">Il tipo di risposta</typeparam>
    public class TimingBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>, IOrderedPipelineBehavior
        where TRequest : IRequest<TResponse>
    {
        private readonly ILogger<TimingBehavior<TRequest, TResponse>> _logger;

        /// <summary>
        /// Inizializza una nuova istanza del behavior di timing
        /// </summary>
        public TimingBehavior(FastMediatorOptions options)
        {
            _logger = MediatorLoggerFactory.CreateLogger<TimingBehavior<TRequest, TResponse>>(options);
        }

        /// <summary>Priorità bassa: eseguito quasi per ultimo.</summary>
        public int Order => 998;

        /// <inheritdoc />
        public TResponse Handle(TRequest request, Func<TRequest, TResponse> next)
        {
            if (!_logger.IsEnabled(LogLevel.Debug))
                return next(request);

            _logger.LogDebug("[Timing] Iniziando elaborazione {RequestType}", typeof(TRequest).Name);
            var start = Stopwatch.GetTimestamp();

            var response = next(request);

            _logger.LogDebug("[Timing] Completata elaborazione {RequestType} in {ElapsedMilliseconds:0.###}ms",
                typeof(TRequest).Name, Stopwatch.GetElapsedTime(start).TotalMilliseconds);

            return response;
        }
    }
}
