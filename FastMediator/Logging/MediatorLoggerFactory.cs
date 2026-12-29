using FastMediator.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FastMediator.Logging
{
    /// <summary>
    /// Factory per la creazione di logger per i componenti di FastMediator
    /// </summary>
    public static class MediatorLoggerFactory
    {
        /// <summary>
        /// Crea un logger tipizzato per il componente specificato.
        /// Se non è disponibile un LoggerFactory nelle opzioni, restituisce un logger nullo.
        /// </summary>
        /// <typeparam name="T">Il tipo per cui creare il logger</typeparam>
        /// <param name="options">Le opzioni di configurazione del mediator</param>
        /// <returns>Un logger per il tipo indicato</returns>
        public static ILogger<T> CreateLogger<T>(FastMediatorOptions options)
            => options?.LoggerFactory?.CreateLogger<T>() ?? NullLogger<T>.Instance;
    }
}
