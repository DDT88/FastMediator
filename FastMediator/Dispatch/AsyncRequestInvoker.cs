using System;
using System.Threading;
using System.Threading.Tasks;
using FastMediator.Behaviors;
using FastMediator.Interfaces;

namespace FastMediator.Dispatch
{
    /// <summary>
    /// Esegue una richiesta asincrona di cui a compile-time è noto solo il tipo di risposta.
    /// Restituisce direttamente il task dell'handler, senza macchine a stati intermedie.
    /// </summary>
    internal abstract class AsyncRequestInvoker<TResponse>
    {
        public abstract Task<TResponse> InvokeAsync(IAsyncRequest<TResponse> request, IServiceProvider provider, CancellationToken cancellationToken);
    }

    /// <inheritdoc />
    internal sealed class AsyncRequestInvoker<TRequest, TResponse> : AsyncRequestInvoker<TResponse>
        where TRequest : IAsyncRequest<TResponse>
    {
        private PipelineState _state;

        public override Task<TResponse> InvokeAsync(IAsyncRequest<TResponse> request, IServiceProvider provider, CancellationToken cancellationToken)
        {
            var handler = (IAsyncRequestHandler<TRequest, TResponse>?)provider.GetService(typeof(IAsyncRequestHandler<TRequest, TResponse>))
                ?? throw PipelineResolver.HandlerNotFound(typeof(TRequest));

            return _state == PipelineState.Direct
                ? handler.HandleAsync((TRequest)request, cancellationToken)
                : InvokePipeline((TRequest)request, handler, provider, cancellationToken);
        }

        // Separato da InvokeAsync: le closure della pipeline non devono allocare sul percorso diretto.
        private Task<TResponse> InvokePipeline(TRequest request, IAsyncRequestHandler<TRequest, TResponse> handler, IServiceProvider provider, CancellationToken cancellationToken)
        {
            var behaviors = PipelineResolver.GetAll<IPipelineBehaviorAsync<TRequest, TResponse>>(provider);

            if (_state == PipelineState.Unknown)
                _state = HasWork(behaviors, provider) ? PipelineState.Behaviors : PipelineState.Direct;

            if (_state == PipelineState.Direct)
                return handler.HandleAsync(request, cancellationToken);

            behaviors = PipelineResolver.SortByOrder(behaviors);

            Func<TRequest, CancellationToken, Task<TResponse>> next = handler.HandleAsync;
            for (int i = behaviors.Length - 1; i > 0; i--)
                next = Chain(behaviors[i], next);

            return behaviors[0].HandleAsync(request, next, cancellationToken);
        }

        private static Func<TRequest, CancellationToken, Task<TResponse>> Chain(
            IPipelineBehaviorAsync<TRequest, TResponse> behavior,
            Func<TRequest, CancellationToken, Task<TResponse>> next)
            => (request, token) => behavior.HandleAsync(request, next, token);

        // La sola validazione predefinita, senza validatori per la richiesta, non ha nulla da fare.
        private static bool HasWork(IPipelineBehaviorAsync<TRequest, TResponse>[] behaviors, IServiceProvider provider)
        {
            foreach (var behavior in behaviors)
            {
                if (behavior.GetType() != typeof(ValidationBehaviorAsync<TRequest, TResponse>))
                    return true;
            }

            return behaviors.Length > 0 && PipelineResolver.GetAll<IValidator<TRequest>>(provider).Length > 0;
        }
    }
}
