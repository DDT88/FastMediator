using System;
using FastMediator.Behaviors;
using FastMediator.Interfaces;

namespace FastMediator.Dispatch
{
    /// <summary>
    /// Esegue una richiesta di cui a compile-time è noto solo il tipo di risposta.
    /// Essendo tipizzato su <typeparamref name="TResponse"/> non richiede boxing della risposta.
    /// </summary>
    internal abstract class RequestInvoker<TResponse>
    {
        public abstract TResponse Invoke(IRequest<TResponse> request, IServiceProvider provider);
    }

    /// <inheritdoc />
    internal sealed class RequestInvoker<TRequest, TResponse> : RequestInvoker<TResponse>
        where TRequest : IRequest<TResponse>
    {
        private PipelineState _state;

        public override TResponse Invoke(IRequest<TResponse> request, IServiceProvider provider)
        {
            var handler = (IRequestHandler<TRequest, TResponse>?)provider.GetService(typeof(IRequestHandler<TRequest, TResponse>))
                ?? throw PipelineResolver.HandlerNotFound(typeof(TRequest));

            return _state == PipelineState.Direct
                ? handler.Handle((TRequest)request)
                : InvokePipeline((TRequest)request, handler, provider);
        }

        // Separato da Invoke: le closure della pipeline non devono allocare sul percorso diretto.
        private TResponse InvokePipeline(TRequest request, IRequestHandler<TRequest, TResponse> handler, IServiceProvider provider)
        {
            var behaviors = PipelineResolver.GetAll<IPipelineBehavior<TRequest, TResponse>>(provider);

            if (_state == PipelineState.Unknown)
                _state = HasWork(behaviors, provider) ? PipelineState.Behaviors : PipelineState.Direct;

            if (_state == PipelineState.Direct)
                return handler.Handle(request);

            behaviors = PipelineResolver.SortByOrder(behaviors);

            Func<TRequest, TResponse> next = handler.Handle;
            for (int i = behaviors.Length - 1; i > 0; i--)
                next = Chain(behaviors[i], next);

            return behaviors[0].Handle(request, next);
        }

        private static Func<TRequest, TResponse> Chain(IPipelineBehavior<TRequest, TResponse> behavior, Func<TRequest, TResponse> next)
            => request => behavior.Handle(request, next);

        // La sola validazione predefinita, senza validatori per la richiesta, non ha nulla da fare.
        private static bool HasWork(IPipelineBehavior<TRequest, TResponse>[] behaviors, IServiceProvider provider)
        {
            foreach (var behavior in behaviors)
            {
                if (behavior.GetType() != typeof(ValidationBehavior<TRequest, TResponse>))
                    return true;
            }

            return behaviors.Length > 0 && PipelineResolver.GetAll<IValidator<TRequest>>(provider).Length > 0;
        }
    }
}
