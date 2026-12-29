using System;
using System.Collections.Generic;
using FastMediator.Behaviors;
using FastMediator.Configuration;
using FastMediator.Core;
using FastMediator.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Scrutor;

namespace FastMediator.DependencyInjection
{
    /// <summary>
    /// Estensioni per IServiceCollection per registrare FastMediator.
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// Aggiunge FastMediator con scansione di tutte le dipendenze dell'applicazione.
        /// </summary>
        public static IServiceCollection AddFastMediator(this IServiceCollection services, Action<FastMediatorOptions>? configureOptions = null)
        {
            return AddFastMediator(services, scan => scan.FromApplicationDependencies(), configureOptions);
        }

        /// <summary>
        /// Aggiunge FastMediator specificando esplicitamente un ILoggerFactory.
        /// </summary>
        public static IServiceCollection AddFastMediator(
            this IServiceCollection services,
            ILoggerFactory loggerFactory,
            Action<FastMediatorOptions>? configureOptions = null)
        {
            return AddFastMediator(services, scan => scan.FromApplicationDependencies(), options =>
            {
                options.LoggerFactory = loggerFactory;
                configureOptions?.Invoke(options);
            });
        }

        /// <summary>
        /// Aggiunge FastMediator con scanner personalizzato e un ILoggerFactory esplicito.
        /// </summary>
        public static IServiceCollection AddFastMediator(
            this IServiceCollection services,
            Func<ITypeSourceSelector, IImplementationTypeSelector> configureScanner,
            ILoggerFactory loggerFactory,
            Action<FastMediatorOptions>? configureOptions = null)
        {
            return AddFastMediator(services, configureScanner, options =>
            {
                options.LoggerFactory = loggerFactory;
                configureOptions?.Invoke(options);
            });
        }

        /// <summary>
        /// Aggiunge FastMediator con configurazione personalizzata dello scanner.
        /// </summary>
        public static IServiceCollection AddFastMediator(
            this IServiceCollection services,
            Func<ITypeSourceSelector, IImplementationTypeSelector> configureScanner,
            Action<FastMediatorOptions>? configureOptions = null)
        {
            var options = new FastMediatorOptions();
            configureOptions?.Invoke(options);

            // Le opzioni sono disponibili per l'injection.
            services.AddSingleton(options);

            // Behavior opzionali abilitati tramite opzioni.
            if (options.EnableDiagnostics)
                AddBehavior(services, typeof(DiagnosticBehavior<,>), typeof(DiagnosticBehaviorAsync<,>));

            if (options.EnableTiming)
                AddBehavior(services, typeof(TimingBehavior<,>), typeof(TimingBehaviorAsync<,>));

            if (options.EnableDetailedLogging)
                AddBehavior(services, typeof(LoggingBehavior<,>), typeof(LoggingBehaviorAsync<,>));

            ScanApplicationTypes(services, configureScanner, options.HandlerLifetime);

            // Senza validatori per una richiesta la validazione viene saltata del tutto (percorso diretto).
            if (options.EnableValidation)
                AddBehavior(services, typeof(ValidationBehavior<,>), typeof(ValidationBehaviorAsync<,>));

            // Creato alla prima risoluzione: vede anche gli handler registrati dopo questa chiamata
            // e resta legato a un solo container.
            services.TryAddSingleton(sp => new DispatcherRegistry(sp.GetRequiredService<FastMediatorOptions>(), services));

            // Il Dispatcher è scoped: risolve handler/behaviors dallo scope corrente (ambient).
            services.TryAddScoped(sp => new Dispatcher(sp, sp.GetRequiredService<DispatcherRegistry>()));

            return services;
        }

        /// <summary>
        /// Alias obsoleto di <see cref="AddFastMediator(IServiceCollection, Action{FastMediatorOptions})"/>.
        /// </summary>
        [Obsolete("Usare AddFastMediator. Questo alias verrà rimosso in una versione futura.")]
        public static IServiceCollection AddCustomMediator(this IServiceCollection services, Action<FastMediatorOptions>? configureOptions = null)
            => AddFastMediator(services, configureOptions);

        /// <summary>
        /// Alias obsoleto di <see cref="AddFastMediator(IServiceCollection, Func{ITypeSourceSelector, IImplementationTypeSelector}, Action{FastMediatorOptions})"/>.
        /// </summary>
        [Obsolete("Usare AddFastMediator. Questo alias verrà rimosso in una versione futura.")]
        public static IServiceCollection AddCustomMediator(
            this IServiceCollection services,
            Func<ITypeSourceSelector, IImplementationTypeSelector> configureScanner,
            Action<FastMediatorOptions>? configureOptions = null)
            => AddFastMediator(services, configureScanner, configureOptions);

        private static void AddBehavior(IServiceCollection services, Type behavior, Type asyncBehavior)
        {
            services.TryAddEnumerable(ServiceDescriptor.Transient(typeof(IPipelineBehavior<,>), behavior));
            services.TryAddEnumerable(ServiceDescriptor.Transient(typeof(IPipelineBehaviorAsync<,>), asyncBehavior));
        }

        private static void ScanApplicationTypes(
            IServiceCollection services,
            Func<ITypeSourceSelector, IImplementationTypeSelector> configureScanner,
            ServiceLifetime handlerLifetime)
        {
            var countBeforeScan = services.Count;

            // I tipi di FastMediator sono esclusi: i behavior integrati si attivano solo dalle opzioni.
            services.Scan(scan => configureScanner(scan)
                .AddClasses(classes => classes
                    .AssignableToAny(typeof(IRequestHandler<,>), typeof(IAsyncRequestHandler<,>),
                        typeof(INotificationHandler<>), typeof(IAsyncNotificationHandler<>))
                    .Where(IsApplicationType))
                .AsImplementedInterfaces()
                .WithLifetime(handlerLifetime)
                .AddClasses(classes => classes
                    .AssignableToAny(typeof(IPipelineBehavior<,>), typeof(IPipelineBehaviorAsync<,>), typeof(IValidator<>))
                    .Where(IsApplicationType))
                .AsImplementedInterfaces()
                .WithTransientLifetime());

            RemoveDuplicates(services, countBeforeScan);
        }

        private static bool IsApplicationType(Type type) => type.Assembly != typeof(Dispatcher).Assembly;

        /// <summary>
        /// Elimina le registrazioni aggiunte dalla scansione che ne ripetono una già presente
        /// (assembly scansionato più volte, handler già registrato a mano): altrimenti lo stesso
        /// handler riceverebbe più volte la stessa notifica.
        /// </summary>
        private static void RemoveDuplicates(IServiceCollection services, int scannedFrom)
        {
            var seen = new HashSet<(Type Service, Type Implementation)>();
            var unique = new List<ServiceDescriptor>();

            for (int i = 0; i < services.Count; i++)
            {
                var descriptor = services[i];
                var implementation = descriptor.IsKeyedService ? null : descriptor.ImplementationType;
                var isNew = implementation is null || seen.Add((descriptor.ServiceType, implementation));

                if (i >= scannedFrom && isNew)
                    unique.Add(descriptor);
            }

            while (services.Count > scannedFrom)
                services.RemoveAt(services.Count - 1);

            foreach (var descriptor in unique)
                services.Add(descriptor);
        }
    }
}
