using System;
using System.Threading;
using System.Threading.Tasks;
using FastMediator.Configuration;
using FastMediator.Interfaces;
using FastMediator.Logging;
using FastMediator.Validation;
using Microsoft.Extensions.Logging;

namespace FastMediator.Behaviors
{
    /// <summary>
    /// Behavior che esegue la validazione delle richieste asincrone
    /// </summary>
    /// <typeparam name="TRequest">Il tipo di richiesta</typeparam>
    /// <typeparam name="TResponse">Il tipo di risposta</typeparam>
    public class ValidationBehaviorAsync<TRequest, TResponse> : IPipelineBehaviorAsync<TRequest, TResponse>, IOrderedPipelineBehavior
        where TRequest : IAsyncRequest<TResponse>
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<ValidationBehaviorAsync<TRequest, TResponse>> _logger;

        /// <summary>
        /// Inizializza una nuova istanza del behavior di validazione
        /// </summary>
        public ValidationBehaviorAsync(IServiceProvider serviceProvider, FastMediatorOptions options)
        {
            _serviceProvider = serviceProvider;
            _logger = MediatorLoggerFactory.CreateLogger<ValidationBehaviorAsync<TRequest, TResponse>>(options);
        }

        /// <summary>Eseguito prima degli altri behavior.</summary>
        public int Order => -10;

        /// <inheritdoc />
        public Task<TResponse> HandleAsync(TRequest request, Func<TRequest, CancellationToken, Task<TResponse>> next, CancellationToken cancellationToken = default)
        {
            var errors = RequestValidation.Validate(_serviceProvider, request, _logger);
            if (errors is not null)
                return Task.FromException<TResponse>(new ValidationException(errors));

            return next(request, cancellationToken);
        }
    }
}
