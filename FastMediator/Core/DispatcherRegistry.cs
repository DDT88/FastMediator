using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using FastMediator.Configuration;
using FastMediator.Dispatch;
using FastMediator.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace FastMediator.Core
{
    /// <summary>
    /// Contiene gli invoker tipizzati, creati una sola volta per container (singleton) e
    /// condivisi tra tutte le istanze scoped di <see cref="Dispatcher"/>. La reflection serve
    /// solo a creare un invoker: a regime il dispatch è una ricerca per tipo e una chiamata virtuale.
    /// </summary>
    public sealed class DispatcherRegistry
    {
        private readonly ConcurrentDictionary<Type, object> _requests = new();
        private readonly ConcurrentDictionary<Type, object> _asyncRequests = new();
        private readonly ConcurrentDictionary<Type, NotificationInvoker> _notifications = new();
        private readonly ConcurrentDictionary<Type, AsyncNotificationInvoker> _asyncNotifications = new();

        // Solo per le richieste che dichiarano più tipi di risposta: gli invoker successivi al primo.
        private readonly ConcurrentDictionary<(Type Request, Type Response), object> _additionalRequests = new();
        private readonly ConcurrentDictionary<(Type Request, Type Response), object> _additionalAsyncRequests = new();

        /// <summary>
        /// Opzioni di configurazione del mediator.
        /// </summary>
        public FastMediatorOptions Options { get; }

        internal DispatcherRegistry(FastMediatorOptions options, IEnumerable<ServiceDescriptor> services)
        {
            Options = options;

            switch (options.RegistrationMode)
            {
                case HandlerRegistrationMode.Startup:
                    foreach (var service in services.ToArray())
                        Prepare(service.ServiceType);
                    break;

                case HandlerRegistrationMode.Hybrid:
                    foreach (var type in options.WarmupTypes)
                        PrepareRequest(type);
                    break;
            }
        }

        internal int RequestCount => _requests.Count + _additionalRequests.Count;
        internal int AsyncRequestCount => _asyncRequests.Count + _additionalAsyncRequests.Count;
        internal int NotificationCount => _notifications.Count;
        internal int AsyncNotificationCount => _asyncNotifications.Count;

        internal RequestInvoker<TResponse> GetRequest<TResponse>(Type requestType)
        {
            if (_requests.TryGetValue(requestType, out var invoker) && invoker is RequestInvoker<TResponse> typed)
                return typed;

            return (RequestInvoker<TResponse>)AddRequest(requestType, typeof(TResponse));
        }

        internal AsyncRequestInvoker<TResponse> GetAsyncRequest<TResponse>(Type requestType)
        {
            if (_asyncRequests.TryGetValue(requestType, out var invoker) && invoker is AsyncRequestInvoker<TResponse> typed)
                return typed;

            return (AsyncRequestInvoker<TResponse>)AddAsyncRequest(requestType, typeof(TResponse));
        }

        internal NotificationInvoker GetNotification(Type notificationType)
            => _notifications.TryGetValue(notificationType, out var invoker)
                ? invoker
                : _notifications.GetOrAdd(notificationType, static type => (NotificationInvoker)Create(typeof(NotificationInvoker<>), type));

        internal AsyncNotificationInvoker GetAsyncNotification(Type notificationType)
            => _asyncNotifications.TryGetValue(notificationType, out var invoker)
                ? invoker
                : _asyncNotifications.GetOrAdd(notificationType, static type => (AsyncNotificationInvoker)Create(typeof(AsyncNotificationInvoker<>), type));

        private object AddRequest(Type requestType, Type responseType)
            => Add(_requests, _additionalRequests, typeof(RequestInvoker<,>), typeof(RequestInvoker<>), requestType, responseType);

        private object AddAsyncRequest(Type requestType, Type responseType)
            => Add(_asyncRequests, _additionalAsyncRequests, typeof(AsyncRequestInvoker<,>), typeof(AsyncRequestInvoker<>), requestType, responseType);

        private static object Add(
            ConcurrentDictionary<Type, object> primary,
            ConcurrentDictionary<(Type, Type), object> additional,
            Type openInvoker, Type openBase, Type requestType, Type responseType)
        {
            var first = primary.GetOrAdd(requestType, type => Create(openInvoker, type, responseType));
            if (openBase.MakeGenericType(responseType).IsInstanceOfType(first))
                return first;

            return additional.GetOrAdd((requestType, responseType), key => Create(openInvoker, key.Item1, key.Item2));
        }

        // Prepara l'invoker corrispondente al tipo di servizio, se è un handler chiuso.
        private void Prepare(Type serviceType)
        {
            if (!serviceType.IsGenericType || serviceType.ContainsGenericParameters)
                return;

            var definition = serviceType.GetGenericTypeDefinition();
            var arguments = serviceType.GenericTypeArguments;

            if (definition == typeof(IRequestHandler<,>)) AddRequest(arguments[0], arguments[1]);
            else if (definition == typeof(IAsyncRequestHandler<,>)) AddAsyncRequest(arguments[0], arguments[1]);
            else if (definition == typeof(INotificationHandler<>)) GetNotification(arguments[0]);
            else if (definition == typeof(IAsyncNotificationHandler<>)) GetAsyncNotification(arguments[0]);
        }

        private void PrepareRequest(Type requestType)
        {
            foreach (var contract in requestType.GetInterfaces())
            {
                if (!contract.IsGenericType) continue;

                var definition = contract.GetGenericTypeDefinition();
                if (definition == typeof(IRequest<>)) AddRequest(requestType, contract.GenericTypeArguments[0]);
                else if (definition == typeof(IAsyncRequest<>)) AddAsyncRequest(requestType, contract.GenericTypeArguments[0]);
            }
        }

        private static object Create(Type openInvoker, params Type[] typeArguments)
            => Activator.CreateInstance(openInvoker.MakeGenericType(typeArguments))!;
    }
}
