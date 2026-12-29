using System;
using FastMediator.Configuration;
using FastMediator.Interfaces;
using FastMediator.Logging;
using FastMediator.Validation;
using Microsoft.Extensions.Logging;

namespace FastMediator.Behaviors
{
    /// <summary>
    /// Behavior che esegue la validazione delle richieste
    /// </summary>
    /// <typeparam name="TRequest">Il tipo di richiesta</typeparam>
    /// <typeparam name="TResponse">Il tipo di risposta</typeparam>
    public class ValidationBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>, IOrderedPipelineBehavior
        where TRequest : IRequest<TResponse>
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<ValidationBehavior<TRequest, TResponse>> _logger;

        /// <summary>
        /// Inizializza una nuova istanza del behavior di validazione
        /// </summary>
        public ValidationBehavior(IServiceProvider serviceProvider, FastMediatorOptions options)
        {
            _serviceProvider = serviceProvider;
            _logger = MediatorLoggerFactory.CreateLogger<ValidationBehavior<TRequest, TResponse>>(options);
        }

        /// <summary>Eseguito prima degli altri behavior.</summary>
        public int Order => -10;

        /// <inheritdoc />
        public TResponse Handle(TRequest request, Func<TRequest, TResponse> next)
        {
            var errors = RequestValidation.Validate(_serviceProvider, request, _logger);
            if (errors is not null)
                throw new ValidationException(errors);

            return next(request);
        }
    }
}
