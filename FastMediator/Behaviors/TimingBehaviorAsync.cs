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
    /// Behavior che misura il tempo di esecuzione delle richieste asincrone
    /// </summary>
    /// <typeparam name="TRequest">Il tipo di richiesta</typeparam>
    /// <typeparam name="TResponse">Il tipo di risposta</typeparam>
    public class TimingBehaviorAsync<TRequest, TResponse> : IPipelineBehaviorAsync<TRequest, TResponse>, IOrderedPipelineBehavior
        where TRequest : IAsyncRequest<TResponse>
    {
        private readonly ILogger<TimingBehaviorAsync<TRequest, TResponse>> _logger;

        /// <summary>
        /// Inizializza una nuova istanza del behavior di timing
        /// </summary>
        public TimingBehaviorAsync(FastMediatorOptions options)
        {
            _logger = MediatorLoggerFactory.CreateLogger<TimingBehaviorAsync<TRequest, TResponse>>(options);
        }

        /// <summary>Priorità bassa: eseguito quasi per ultimo.</summary>
        public int Order => 998;

        /// <inheritdoc />
        public async Task<TResponse> HandleAsync(TRequest request, Func<TRequest, CancellationToken, Task<TResponse>> next, CancellationToken cancellationToken = default)
        {
            if (!_logger.IsEnabled(LogLevel.Debug))
                return await next(request, cancellationToken).ConfigureAwait(false);

            _logger.LogDebug("[Timing] Iniziando elaborazione {RequestType}", typeof(TRequest).Name);
            var start = Stopwatch.GetTimestamp();

            var response = await next(request, cancellationToken).ConfigureAwait(false);

            _logger.LogDebug("[Timing] Completata elaborazione {RequestType} in {ElapsedMilliseconds:0.###}ms",
                typeof(TRequest).Name, Stopwatch.GetElapsedTime(start).TotalMilliseconds);

            return response;
        }
    }
}
