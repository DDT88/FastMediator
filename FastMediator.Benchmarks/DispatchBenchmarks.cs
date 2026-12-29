using System;
using System.Threading;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using FastMediator.Configuration;
using FastMediator.Core;
using FastMediator.DependencyInjection;
using FastMediator.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace FastMediator.Benchmarks.Dispatch
{
    /// <summary>
    /// Costo del solo dispatch nei casi d'uso tipici: opzioni predefinite, behavior in
    /// pipeline e notifiche con più handler.
    /// </summary>
    [MemoryDiagnoser]
    [ShortRunJob]
    public class DispatchBenchmarks
    {
        private Dispatcher _default = null!;
        private Dispatcher _threeBehaviors = null!;

        private readonly SyncRequest _sync = new();
        private readonly AsyncRequest _async = new();
        private readonly Notification _notification = new();
        private readonly AsyncNotification _asyncNotification = new();

        [GlobalSetup]
        public void Setup()
        {
            // Lo scan di un assembly senza handler evita di includere i tipi degli altri benchmark.
            _default = Build(_ => { }, _ => { });
            _threeBehaviors = Build(o => o.EnableValidation = false, services =>
            {
                services.AddTransient<IPipelineBehavior<SyncRequest, int>, Behavior1>();
                services.AddTransient<IPipelineBehavior<SyncRequest, int>, Behavior2>();
                services.AddTransient<IPipelineBehavior<SyncRequest, int>, Behavior3>();
            });
        }

        private static Dispatcher Build(Action<FastMediatorOptions> configure, Action<IServiceCollection> register)
        {
            var services = new ServiceCollection();
            services.AddTransient<IRequestHandler<SyncRequest, int>, SyncHandler>();
            services.AddTransient<IAsyncRequestHandler<AsyncRequest, int>, AsyncHandler>();
            services.AddTransient<INotificationHandler<Notification>, NotificationHandler1>();
            services.AddTransient<INotificationHandler<Notification>, NotificationHandler2>();
            services.AddTransient<INotificationHandler<Notification>, NotificationHandler3>();
            services.AddTransient<IAsyncNotificationHandler<AsyncNotification>, AsyncNotificationHandler1>();
            services.AddTransient<IAsyncNotificationHandler<AsyncNotification>, AsyncNotificationHandler2>();
            register(services);
            services.AddFastMediator(scan => scan.FromAssemblyOf<string>(), configure);
            return services.BuildServiceProvider().GetRequiredService<Dispatcher>();
        }

        [Benchmark] public int Send_DefaultOptions() => _default.Send(_sync);
        [Benchmark] public Task<int> SendAsync_DefaultOptions() => _default.SendAsync(_async);
        [Benchmark] public int Send_3Behaviors() => _threeBehaviors.Send(_sync);
        [Benchmark] public void Publish_3Handlers() => _default.Publish(_notification);
        [Benchmark] public Task PublishAsync_2Handlers() => _default.PublishAsync(_asyncNotification);

        // I tipi sono internal: lo scan degli altri benchmark considera solo quelli pubblici.
        internal sealed class SyncRequest : IRequest<int> { }
        internal sealed class AsyncRequest : IAsyncRequest<int> { }
        internal sealed class Notification : INotification { }
        internal sealed class AsyncNotification : IAsyncNotification { }

        internal sealed class SyncHandler : IRequestHandler<SyncRequest, int>
        {
            public int Handle(SyncRequest request) => 1;
        }

        internal sealed class AsyncHandler : IAsyncRequestHandler<AsyncRequest, int>
        {
            public Task<int> HandleAsync(AsyncRequest request, CancellationToken cancellationToken = default) => Task.FromResult(1);
        }

        internal abstract class NotificationHandlerBase : INotificationHandler<Notification>
        {
            public void Handle(Notification notification) { }
        }
        internal sealed class NotificationHandler1 : NotificationHandlerBase { }
        internal sealed class NotificationHandler2 : NotificationHandlerBase { }
        internal sealed class NotificationHandler3 : NotificationHandlerBase { }

        internal abstract class AsyncNotificationHandlerBase : IAsyncNotificationHandler<AsyncNotification>
        {
            public Task HandleAsync(AsyncNotification notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
        }
        internal sealed class AsyncNotificationHandler1 : AsyncNotificationHandlerBase { }
        internal sealed class AsyncNotificationHandler2 : AsyncNotificationHandlerBase { }

        internal abstract class BehaviorBase : IPipelineBehavior<SyncRequest, int>
        {
            public int Handle(SyncRequest request, Func<SyncRequest, int> next) => next(request);
        }
        internal sealed class Behavior1 : BehaviorBase { }
        internal sealed class Behavior2 : BehaviorBase { }
        internal sealed class Behavior3 : BehaviorBase { }
    }
}
