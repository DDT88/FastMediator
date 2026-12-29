using System;
using System.Collections.Generic;
using FastMediator.Dispatch;
using FastMediator.Interfaces;
using FastMediator.Validation;
using Microsoft.Extensions.Logging;

namespace FastMediator.Behaviors
{
    /// <summary>
    /// Validazione condivisa tra il behavior sincrono e quello asincrono.
    /// </summary>
    internal static class RequestValidation
    {
        /// <summary>
        /// Esegue tutti i validatori della richiesta. Restituisce null se la richiesta è valida.
        /// </summary>
        public static List<ValidationError>? Validate<TRequest>(IServiceProvider provider, TRequest request, ILogger logger)
        {
            var validators = PipelineResolver.GetAll<IValidator<TRequest>>(provider);
            List<ValidationError>? errors = null;

            foreach (var validator in validators)
            {
                foreach (var error in validator.Validate(request).Errors)
                {
                    if (error is not null)
                        (errors ??= new List<ValidationError>()).Add(error);
                }
            }

            if (errors is not null && logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning("Validazione fallita per la richiesta {RequestType}. Errori: {ErrorCount}",
                    typeof(TRequest).Name, errors.Count);
            }

            return errors;
        }
    }
}
