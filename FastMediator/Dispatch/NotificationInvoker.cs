using System;
using System.Threading;
using System.Threading.Tasks;
using FastMediator.Interfaces;

namespace FastMediator.Dispatch
{
    /// <summary>Invoca una sola volta ciascun handler registrato per una notifica.</summary>
    internal abstract class NotificationInvoker
    {
        public abstract void Invoke(object notification, IServiceProvider provider);
    }

    /// <inheritdoc />
    internal sealed class NotificationInvoker<TNotification> : NotificationInvoker
        where TNotification : INotification
    {
        public override void Invoke(object notification, IServiceProvider provider)
        {
            var typed = (TNotification)notification;
            foreach (var handler in PipelineResolver.GetAll<INotificationHandler<TNotification>>(provider))
                handler.Handle(typed);
        }
    }

    /// <summary>Invoca una sola volta ciascun handler registrato per una notifica asincrona.</summary>
    internal abstract class AsyncNotificationInvoker
    {
        /// <summary>Avvia tutti gli handler e attende il completamento di tutti.</summary>
        public abstract Task InvokeParallel(object notification, IServiceProvider provider, CancellationToken cancellationToken);

        /// <summary>Esegue gli handler uno alla volta, fermandosi al primo errore.</summary>
        public abstract Task InvokeSequential(object notification, IServiceProvider provider, CancellationToken cancellationToken);
    }

    /// <inheritdoc />
    internal sealed class AsyncNotificationInvoker<TNotification> : AsyncNotificationInvoker
        where TNotification : IAsyncNotification
    {
        public override Task InvokeParallel(object notification, IServiceProvider provider, CancellationToken cancellationToken)
        {
            var handlers = PipelineResolver.GetAll<IAsyncNotificationHandler<TNotification>>(provider);
            var typed = (TNotification)notification;

            if (handlers.Length == 0) return Task.CompletedTask;
            if (handlers.Length == 1) return Start(handlers[0], typed, cancellationToken);

            var tasks = new Task[handlers.Length];
            for (int i = 0; i < handlers.Length; i++)
                tasks[i] = Start(handlers[i], typed, cancellationToken);

            return Task.WhenAll(tasks);
        }

        public override async Task InvokeSequential(object notification, IServiceProvider provider, CancellationToken cancellationToken)
        {
            var typed = (TNotification)notification;
            foreach (var handler in PipelineResolver.GetAll<IAsyncNotificationHandler<TNotification>>(provider))
                await handler.HandleAsync(typed, cancellationToken).ConfigureAwait(false);
        }

        // Un handler che lancia in modo sincrono non deve impedire l'avvio degli altri.
        private static Task Start(IAsyncNotificationHandler<TNotification> handler, TNotification notification, CancellationToken cancellationToken)
        {
            try
            {
                return handler.HandleAsync(notification, cancellationToken);
            }
            catch (Exception ex)
            {
                return PipelineResolver.Faulted<object?>(ex);
            }
        }
    }
}
