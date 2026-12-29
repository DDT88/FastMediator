using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using FastMediator.Behaviors;
using FastMediator.Configuration;
using FastMediator.Core;
using FastMediator.DependencyInjection;
using FastMediator.Interfaces;
using FastMediator.Validation;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static FastMediator.UnitTests.DispatchBehaviorTests;

namespace FastMediator.UnitTests
{
    /// <summary>Concorrenza, allocazioni, scope, propagazione degli errori e interoperabilità.</summary>
    public class DispatchRobustnessTests
    {
        private static ServiceProvider BuildProvider(Action<IServiceCollection> register, Action<FastMediatorOptions>? configure = null, bool validate = false)
        {
            var services = new ServiceCollection();
            register(services);
            services.AddFastMediator(scan => scan.FromAssemblyOf<string>(), configure);
            return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = validate, ValidateOnBuild = validate });
        }

        private static Dispatcher Build(Action<IServiceCollection> register, Action<FastMediatorOptions>? configure = null)
            => BuildProvider(register, configure).GetRequiredService<Dispatcher>();

        // ---------------- Concorrenza ----------------

        [Theory]
        [InlineData(HandlerRegistrationMode.Startup)]
        [InlineData(HandlerRegistrationMode.LazyLoading)]
        [InlineData(HandlerRegistrationMode.Hybrid)]
        public async Task ConcurrentFirstUse_WithSingletonBehaviorsOutOfOrder_AlwaysRunsThemInOrder(HandlerRegistrationMode mode)
        {
            for (int round = 0; round < 20; round++)
            {
                // Behavior singleton: il container restituisce lo stesso array a tutti i thread.
                using var provider = BuildProvider(s => s
                    .AddTransient<IRequestHandler<Trace, string>, TraceHandler>()
                    .AddSingleton<IPipelineBehavior<Trace, string>, TraceC>()
                    .AddSingleton<IPipelineBehavior<Trace, string>, TraceB>()
                    .AddSingleton<IPipelineBehavior<Trace, string>, TraceA>(),
                    o => { o.RegistrationMode = mode; o.EnableValidation = false; });
                using var barrier = new Barrier(8);

                var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Factory.StartNew(() =>
                {
                    using var scope = provider.CreateScope();
                    var dispatcher = scope.ServiceProvider.GetRequiredService<Dispatcher>();
                    barrier.SignalAndWait();
                    return Enumerable.Range(0, 50).Select(_ => dispatcher.Send(new Trace())).Distinct().ToArray();
                }, TaskCreationOptions.LongRunning)));

                results.SelectMany(r => r).Distinct().Should().Equal("ABC.");
            }
        }

        // ---------------- Allocazioni ----------------

        [Fact]
        public void Send_WithSingletonHandlerAndDefaultOptions_DoesNotAllocate()
        {
            var dispatcher = Build(s => s.AddSingleton<IRequestHandler<Echo, string>, EchoHandler>());
            var request = new Echo("x");

            AllocatedBy(() => dispatcher.Send(request)).Should().Be(0);
        }

        [Fact]
        public void SendAsync_WithSingletonHandler_AddsNoAllocationToTheHandlerTask()
        {
            var dispatcher = Build(s => s.AddSingleton<IAsyncRequestHandler<CachedAsync, string>, CachedAsyncHandler>());
            var request = new CachedAsync();

            AllocatedBy(() => dispatcher.SendAsync(request)).Should().Be(0);
        }

        // Il minimo tra più misure esclude il rumore di JIT e tiered compilation.
        private static long AllocatedBy(Action action)
        {
            for (int i = 0; i < 200; i++) action();

            return Enumerable.Range(0, 20).Min(_ =>
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 100; i++) action();
                return GC.GetAllocatedBytesForCurrentThread() - before;
            });
        }

        // ---------------- Container e scope ----------------

        [Fact]
        public void AllOptions_PassContainerValidation_AndWorkInsideAScope()
        {
            using var provider = BuildProvider(s => s
                .AddScoped<Unit>()
                .AddTransient<IRequestHandler<Nested, string>, NestedHandler>()
                .AddTransient<IRequestHandler<Sum, int>, SumHandler>(),
                o => { o.EnableDiagnostics = true; o.EnableTiming = true; o.EnableDetailedLogging = true; }, validate: true);
            using var scope = provider.CreateScope();

            // NestedHandler inietta il Dispatcher e invia a sua volta una richiesta.
            scope.ServiceProvider.GetRequiredService<Dispatcher>().Send(new Nested()).Should().Be("nested 3");
        }

        [Fact]
        public void DisposedContainer_IsNotKeptAlive()
        {
            var reference = UseAndDispose();

            for (int i = 0; i < 10 && reference.IsAlive; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            reference.IsAlive.Should().BeFalse();

            [MethodImpl(MethodImplOptions.NoInlining)]
            static WeakReference UseAndDispose()
            {
                using var provider = BuildProvider(s => s.AddTransient<IRequestHandler<Sum, int>, SumHandler>());
                provider.GetRequiredService<Dispatcher>().Send(new Sum(1, 2));
                return new WeakReference(provider.GetRequiredService<DispatcherRegistry>());
            }
        }

        [Fact]
        public void HandlerRegisteredManuallyBeforeTheScan_KeepsItsLifetime()
        {
            var services = new ServiceCollection();
            services.AddSingleton<INotificationHandler<ScannedNotification>, ScannedHandler>();
            services.AddFastMediator(scan => scan.FromAssemblyOf<DispatchRobustnessTests>());

            services.Single(d => d.ServiceType == typeof(INotificationHandler<ScannedNotification>))
                .Lifetime.Should().Be(ServiceLifetime.Singleton);
        }

        [Fact]
        public void KeyedServices_AreIgnored()
        {
            var dispatcher = Build(s => s
                .AddKeyedTransient<IRequestHandler<Sum, int>, SumHandler>("key")
                .AddKeyedTransient<INotificationHandler<Happened>, FailingHandler>("key"));

            var publish = () => dispatcher.Publish(new Happened());
            var send = () => dispatcher.Send(new Sum(1, 2));

            publish.Should().NotThrow();
            send.Should().Throw<InvalidOperationException>();
        }

        // ---------------- Tipi particolari ----------------

        [Fact]
        public void Send_StructRequest_Works()
            => Build(s => s.AddTransient<IRequestHandler<Sum, int>, SumHandler>()).Send(new Sum(2, 3)).Should().Be(5);

        [Fact]
        public void Send_NullResponse_IsReturned()
            => Build(s => s.AddTransient<IRequestHandler<Echo, string>, EchoHandler>()).Send(new Echo(null!)).Should().BeNull();

        [Fact]
        public void Publish_ThroughInterfaceVariable_UsesRuntimeType()
        {
            var journal = new Journal();
            INotification notification = new Happened();

            Build(s => s.AddSingleton(journal).AddTransient<INotificationHandler<Happened>, HappenedOne>()).Publish(notification);

            journal.Entries.Should().HaveCount(1);
        }

        [Fact]
        public async Task NullArguments_AreRejected()
        {
            var dispatcher = Build(_ => { });

            ((Action)(() => dispatcher.Send((Echo)null!))).Should().Throw<ArgumentNullException>();
            ((Action)(() => dispatcher.Publish((Happened)null!))).Should().Throw<ArgumentNullException>();
            await ((Func<Task>)(() => dispatcher.SendAsync((AsyncEcho)null!))).Should().ThrowAsync<ArgumentNullException>();
            await ((Func<Task>)(() => dispatcher.PublishAsync((AsyncHappened)null!))).Should().ThrowAsync<ArgumentNullException>();
            await ((Func<Task>)(() => dispatcher.PublishAsyncSequential((AsyncHappened)null!))).Should().ThrowAsync<ArgumentNullException>();
        }

        // ---------------- Errori ----------------

        [Fact]
        public async Task PublishAsync_WhenSeveralHandlersFail_KeepsAllExceptions()
        {
            var dispatcher = Build(s => s
                .AddTransient<IAsyncNotificationHandler<AsyncHappened>, AsyncHappenedThrowing>()
                .AddTransient<IAsyncNotificationHandler<AsyncHappened>, FailingLater>());

            var task = dispatcher.PublishAsync(new AsyncHappened());
            await ((Func<Task>)(() => task)).Should().ThrowAsync<InvalidOperationException>();

            task.Exception!.InnerExceptions.Select(e => e.Message).Should().Equal("boom", "later");
        }

        [Fact]
        public async Task PublishAsyncSequential_StopsAtTheFirstFailure()
        {
            var journal = new Journal();
            var dispatcher = Build(s => s.AddSingleton(journal)
                .AddTransient<IAsyncNotificationHandler<AsyncHappened>, AsyncHappenedThrowing>()
                .AddTransient<IAsyncNotificationHandler<AsyncHappened>, AsyncHappenedOne>());

            await ((Func<Task>)(() => dispatcher.PublishAsyncSequential(new AsyncHappened()))).Should().ThrowAsync<InvalidOperationException>();

            journal.Entries.Should().BeEmpty();
        }

        [Fact]
        public async Task SynchronousException_KeepsTheOriginalStackTrace()
        {
            var dispatcher = Build(s => s.AddTransient<IAsyncRequestHandler<AsyncEcho, string>, ThrowingAsyncEchoHandler>());

            var send = () => dispatcher.SendAsync(new AsyncEcho("x"));

            (await send.Should().ThrowAsync<InvalidOperationException>()).Which.StackTrace.Should().Contain(nameof(ThrowingAsyncEchoHandler));
        }

        [Fact]
        public void Validation_CollectsTheErrorsOfAllValidators()
        {
            var dispatcher = Build(s => s
                .AddTransient<IRequestHandler<Echo, string>, EchoHandler>()
                .AddTransient<IValidator<Echo>, NotEmpty>()
                .AddTransient<IValidator<Echo>, NotShort>());

            var send = () => dispatcher.Send(new Echo(""));

            send.Should().Throw<ValidationException>().Which.Errors.Select(e => e.ErrorMessage).Should().Equal("vuoto", "corto");
        }

        [Fact]
        public async Task SendAsync_AllBuiltInBehaviors_ReturnTheResponse()
        {
            var dispatcher = Build(s => s
                .AddTransient<IAsyncRequestHandler<AsyncEcho, string>, AsyncEchoHandler>()
                .AddTransient<IValidator<AsyncEcho>, AsyncEchoValidator>(),
                o => { o.EnableDiagnostics = true; o.EnableTiming = true; o.EnableDetailedLogging = true; });

            (await dispatcher.SendAsync(new AsyncEcho("ok"))).Should().Be("ok");
        }

        // ---------------- Interoperabilità sync/async ----------------

        [Fact]
        public async Task SyncAsyncBridges_ReachTheHandlers()
        {
            var journal = new Journal();
            var dispatcher = Build(s => s.AddSingleton(journal)
                .AddTransient<IRequestHandler<Echo, string>, EchoHandler>()
                .AddTransient<IAsyncRequestHandler<AsyncEcho, string>, AsyncEchoHandler>()
                .AddTransient<INotificationHandler<Happened>, HappenedOne>()
                .AddTransient<IAsyncNotificationHandler<AsyncHappened>, AsyncHappenedOne>());

            (await dispatcher.SendAsAsync<Echo, string>(new Echo("a"))).Should().Be("a");
            dispatcher.SendSync<AsyncEcho, string>(new AsyncEcho("b")).Should().Be("b");
            await dispatcher.PublishAsAsync(new Happened());
            dispatcher.PublishSync(new AsyncHappened());
            await dispatcher.PublishSequentialAsync(new AsyncHappened());

            journal.Entries.Should().Equal("HappenedOne",
                "start AsyncHappenedOne", "end AsyncHappenedOne", "start AsyncHappenedOne", "end AsyncHappenedOne");
        }

        // ---------------- Tipi di supporto ----------------

        internal readonly record struct Sum(int A, int B) : IRequest<int>;
        internal sealed class SumHandler : IRequestHandler<Sum, int> { public int Handle(Sum request) => request.A + request.B; }

        internal sealed record CachedAsync : IAsyncRequest<string>;
        internal sealed class CachedAsyncHandler : IAsyncRequestHandler<CachedAsync, string>
        {
            private static readonly Task<string> Result = Task.FromResult("x");
            public Task<string> HandleAsync(CachedAsync request, CancellationToken cancellationToken = default) => Result;
        }

        internal sealed class Unit;
        internal sealed record Nested : IRequest<string>;
        internal sealed class NestedHandler(Dispatcher dispatcher, Unit scoped) : IRequestHandler<Nested, string>
        {
            public string Handle(Nested request) => $"nested {dispatcher.Send(new Sum(1, 2))}{(scoped is null ? "!" : "")}";
        }

        internal sealed record Trace : IRequest<string>;
        internal sealed class TraceHandler : IRequestHandler<Trace, string> { public string Handle(Trace request) => "."; }
        internal abstract class TraceBehavior(string name, int order) : IPipelineBehavior<Trace, string>, IOrderedPipelineBehavior
        {
            public int Order => order;
            public string Handle(Trace request, Func<Trace, string> next) => name + next(request);
        }
        internal sealed class TraceA() : TraceBehavior("A", 1);
        internal sealed class TraceB() : TraceBehavior("B", 2);
        internal sealed class TraceC() : TraceBehavior("C", 3);

        internal sealed class FailingHandler : INotificationHandler<Happened>
        {
            public void Handle(Happened notification) => throw new InvalidOperationException();
        }

        internal sealed class FailingLater : IAsyncNotificationHandler<AsyncHappened>
        {
            public async Task HandleAsync(AsyncHappened notification, CancellationToken cancellationToken = default)
            {
                await Task.Delay(10, cancellationToken);
                throw new InvalidOperationException("later");
            }
        }

        internal sealed class NotEmpty : AbstractValidator<Echo>
        {
            protected override void ValidateInternal(Echo instance, ValidationResult result)
            {
                if (instance.Text.Length == 0) result.AddError("Text", "vuoto");
            }
        }

        internal sealed class NotShort : AbstractValidator<Echo>
        {
            protected override void ValidateInternal(Echo instance, ValidationResult result)
            {
                if (instance.Text.Length < 3) result.AddError("Text", "corto");
            }
        }
    }
}
