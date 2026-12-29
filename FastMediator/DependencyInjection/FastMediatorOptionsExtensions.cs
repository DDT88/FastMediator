using System;
using System.Linq;
using FastMediator.Configuration;
using FastMediator.Interfaces;

namespace FastMediator.DependencyInjection
{
    /// <summary>
    /// Estensioni fluent per configurare <see cref="FastMediatorOptions"/>.
    /// </summary>
    public static class FastMediatorOptionsExtensions
    {
        /// <summary>
        /// Attiva la modalità ibrida: i tipi di warmup sono preparati all'avvio, gli altri al primo utilizzo.
        /// </summary>
        public static FastMediatorOptions UseHybridMode(this FastMediatorOptions options)
        {
            options.RegistrationMode = HandlerRegistrationMode.Hybrid;
            return options;
        }

        /// <summary>
        /// Aggiunge una richiesta, sincrona o asincrona, ai tipi preparati all'avvio in modalità ibrida.
        /// </summary>
        public static FastMediatorOptions WithWarmup<TRequest>(this FastMediatorOptions options)
            where TRequest : class
            => options.WithWarmupTypes(typeof(TRequest));

        /// <summary>
        /// Aggiunge più richieste, sincrone o asincrone, ai tipi preparati all'avvio in modalità ibrida.
        /// </summary>
        /// <exception cref="ArgumentException">Un tipo non implementa né IRequest né IAsyncRequest.</exception>
        public static FastMediatorOptions WithWarmupTypes(this FastMediatorOptions options, params Type[] types)
        {
            foreach (var type in types)
            {
                if (!IsRequest(type))
                    throw new ArgumentException($"Il tipo {type.Name} non implementa IRequest<> o IAsyncRequest<>", nameof(types));

                options.WarmupTypes.Add(type);
            }

            return options;
        }

        private static bool IsRequest(Type type)
            => type.GetInterfaces().Any(i => i.IsGenericType &&
                (i.GetGenericTypeDefinition() == typeof(IRequest<>) || i.GetGenericTypeDefinition() == typeof(IAsyncRequest<>)));
    }
}
