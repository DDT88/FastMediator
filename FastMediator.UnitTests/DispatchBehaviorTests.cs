using System;
using System.Collections.Generic;
using System.Linq;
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

namespace FastMediator.UnitTests
{
    /// <summary>
    /// Comportamento del dispatch: numero di invocazioni, ordine, registrazione ed eccezioni.
    /// I tipi sono internal: lo scan (solo tipi pubblici) non li registra e ogni test
    /// dichiara esplicitamente ciò che usa.
    /// </summary>
    public class DispatchBehaviorTests
    {
        // Assembly senza handler: la scansione non aggiunge nulla.
        private static IServiceCollection AddMediator(IServiceCollection services, Action<FastMediatorOptions>? configure = null)
            => services.AddFastMediator(scan => scan.FromAssemblyOf<string>(), configure);

        private static Dispatcher Build(Action<IServiceCollection> register, Action<FastMediatorOptions>? configure = null)
        {
            var services = new ServiceCollection();
            services.AddSingleton<Journal>();
            register(services);
            AddMediator(services, configure);
            return services.BuildServiceProvider().GetRequiredService<Dispatcher>();
        }

        // ---------------- Notifiche ----------------

        [Fact]
        public void Publish_WithMultipleHandlers_CallsEachHandlerOnce()
        {
            var journal = new Journal();
            var dispatcher = Build(s => s.AddSingleton(journal)
                .AddTransient<INotificationHandler<Happened>, HappenedOne>()
                .AddTransient<INotificationHandler<Happened>, HappenedTwo>());

            dispatcher.Publish(new Happened());

            journal.Entries.Should().Equal("HappenedOne", "HappenedTwo");
        }

        [Fact]
        public async Task PublishAsync_WithMultipleHandlers_CallsEachHandlerOnce()
        {
            var journal = new Journal();
            var dispatcher = Build(s => s.AddSingleton(journal)
                .AddTransient<IAsyncNotificationHandler<AsyncHappened>, AsyncHappenedOne>()
                .AddTransient<IAsyncNotificationHandler<AsyncHappened>, AsyncHappenedTwo>());

            await dispatcher.PublishAsync(new AsyncHappened());

            journal.Entries.Where(e => e.StartsWith("start")).Should().HaveCount(2);
        }

        [Fact]
        public async Task PublishAsyncSequential_RunsOneHandlerAtATime()
        {
            var journal = new Journal();
            var dispatcher = Build(s => s.AddSingleton(journal)
                .AddTransient<IAsyncNotificationHandler<AsyncHappened>, AsyncHappenedOne>()
                .AddTransient<IAsyncNotificationHandler<AsyncHappened>, AsyncHappenedTwo>());

            await dispatcher.PublishAsyncSequential(new AsyncHappened());

            journal.Entries.Should().Equal(
                "start AsyncHappenedOne", "end AsyncHappenedOne",
                "start AsyncHappenedTwo", "end AsyncHappenedTwo");
        }

        [Fact]
        public async Task PublishAsync_WhenAHandlerThrowsSynchronously_StillRunsTheOthers()
        {
            var journal = new Journal();
            var dispatcher = Build(s => s.AddSingleton(journal)
                .AddTransient<IAsyncNotificationHandler<AsyncHappened>, AsyncHappenedThrowing>()
                .AddTransient<IAsyncNotificationHandler<AsyncHappened>, AsyncHappenedOne>());

            var publish = () => dispatcher.PublishAsync(new AsyncHappened());

            await publish.Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
            journal.Entries.Should().Contain("end AsyncHappenedOne");
        }

        [Fact]
        public void Publish_WithoutHandlers_DoesNothing()
        {
            var publish = () => Build(_ => { }).Publish(new Happened());

            publish.Should().NotThrow();
        }

        // ---------------- Registrazione ----------------

        [Fact]
        public void AddFastMediator_ScanningTheSameAssemblyTwice_CallsEachHandlerOnce()
        {
            ScannedHandler.Calls = 0;
            var services = new ServiceCollection();
            services.AddFastMediator(scan => scan.FromAssemblyOf<DispatchBehaviorTests>());
            services.AddFastMediator(scan => scan.FromAssemblyOf<DispatchBehaviorTests>());

            services.BuildServiceProvider().GetRequiredService<Dispatcher>().Publish(new ScannedNotification());

            ScannedHandler.Calls.Should().Be(1);
        }

        [Fact]
        public void AddFastMediator_HandlerImplementingSeveralMediatorInterfaces_IsRegisteredOncePerInterface()
        {
            var services = new ServiceCollection();
            services.AddFastMediator(scan => scan.FromAssemblyOf<DispatchBehaviorTests>());

            services.Count(d => d.ServiceType == typeof(INotificationHandler<ScannedNotification>)).Should().Be(1);
        }

        [Fact]
        public void AddFastMediator_DefaultScan_DoesNotRegisterDisabledBehaviors()
        {
            var services = new ServiceCollection();
            services.AddFastMediator();

            services.Where(d => d.ServiceType == typeof(IPipelineBehavior<,>))
                .Select(d => d.ImplementationType)
                .Should().Equal(typeof(ValidationBehavior<,>));
        }

        [Fact]
        public void AddFastMediator_HandlerLifetimeOption_IsAppliedToScannedHandlers()
        {
            var services = new ServiceCollection();
            services.AddFastMediator(scan => scan.FromAssemblyOf<DispatchBehaviorTests>(),
                o => o.HandlerLifetime = ServiceLifetime.Singleton);

            services.Single(d => d.ServiceType == typeof(INotificationHandler<ScannedNotification>))
                .Lifetime.Should().Be(ServiceLifetime.Singleton);
        }

        [Fact]
        public void Send_HandlerRegisteredAfterAddFastMediator_IsFound()
        {
            var services = new ServiceCollection();
            AddMediator(services);
            services.AddTransient<IRequestHandler<Echo, string>, EchoHandler>();

            services.BuildServiceProvider().GetRequiredService<Dispatcher>().Send(new Echo("x")).Should().Be("x");
        }

        [Fact]
        public void Publish_OpenGenericHandler_IsSupported()
        {
            var journal = new Journal();
            var dispatcher = Build(s => s.AddSingleton(journal)
                .AddTransient(typeof(INotificationHandler<>), typeof(OpenHandler<>)));

            dispatcher.Publish(new Happened());

            journal.Entries.Should().Equal("open Happened");
        }

        [Theory]
        [InlineData(HandlerRegistrationMode.Startup)]
        [InlineData(HandlerRegistrationMode.LazyLoading)]
        [InlineData(HandlerRegistrationMode.Hybrid)]
        public void Send_RequestWithTwoResponseTypes_UsesTheMatchingHandler(HandlerRegistrationMode mode)
        {
            var dispatcher = Build(s => s
                .AddTransient<IRequestHandler<TwoResponses, string>, TwoResponsesHandler>()
                .AddTransient<IRequestHandler<TwoResponses, int>, TwoResponsesHandler>(),
                o => o.RegistrationMode = mode);

            dispatcher.Send<string>(new TwoResponses()).Should().Be("text");
            dispatcher.Send<int>(new TwoResponses()).Should().Be(42);
        }

        [Fact]
        public void HybridMode_CompilesOnlyWarmupTypes()
        {
            Action<IServiceCollection> register = s => s
                .AddTransient<IRequestHandler<Echo, string>, EchoHandler>()
                .AddTransient<IRequestHandler<TwoResponses, int>, TwoResponsesHandler>()
                .AddTransient<IAsyncRequestHandler<AsyncEcho, string>, AsyncEchoHandler>();

            var dispatcher = Build(register, o => o.UseHybridMode().WithWarmup<Echo>().WithWarmup<AsyncEcho>());

            dispatcher.RequestHandlerCacheSize.Should().Be(1);
            dispatcher.AsyncRequestHandlerCacheSize.Should().Be(1);
            dispatcher.Send<int>(new TwoResponses()).Should().Be(42);
            dispatcher.RequestHandlerCacheSize.Should().Be(2);
        }

        [Fact]
        public void WithWarmup_TypeThatIsNotARequest_Throws()
        {
            var warmup = () => new FastMediatorOptions().WithWarmupTypes(typeof(string));

            warmup.Should().Throw<ArgumentException>();
        }

        [Fact]
        public void LazyMode_CompilesNothingUntilFirstUse()
        {
            var dispatcher = Build(s => s.AddTransient<IRequestHandler<Echo, string>, EchoHandler>(),
                o => o.RegistrationMode = HandlerRegistrationMode.LazyLoading);

            dispatcher.RequestHandlerCacheSize.Should().Be(0);
            dispatcher.Send(new Echo("x"));
            dispatcher.RequestHandlerCacheSize.Should().Be(1);
        }

        // ---------------- Pipeline ----------------

        [Fact]
        public void Send_BehaviorsWithSameOrder_RunInRegistrationOrder()
        {
            var journal = new Journal();
            var dispatcher = Build(s => s.AddSingleton(journal)
                .AddTransient<IRequestHandler<Echo, string>, EchoHandler>()
                .AddTransient<IPipelineBehavior<Echo, string>, FiveA>()
                .AddTransient<IPipelineBehavior<Echo, string>, FiveB>()
                .AddTransient<IPipelineBehavior<Echo, string>, Zero>());

            dispatcher.Send(new Echo("x"));

            journal.Entries.Should().Equal("Zero", "FiveA", "FiveB");
        }

        [Fact]
        public async Task SendAsync_BehaviorsWithSameOrder_RunInRegistrationOrder()
        {
            var journal = new Journal();
            var dispatcher = Build(s => s.AddSingleton(journal)
                .AddTransient<IAsyncRequestHandler<AsyncEcho, string>, AsyncEchoHandler>()
                .AddTransient<IPipelineBehaviorAsync<AsyncEcho, string>, AsyncFiveA>()
                .AddTransient<IPipelineBehaviorAsync<AsyncEcho, string>, AsyncFiveB>()
                .AddTransient<IPipelineBehaviorAsync<AsyncEcho, string>, AsyncZero>());

            await dispatcher.SendAsync(new AsyncEcho("x"));

            journal.Entries.Should().Equal("AsyncZero", "AsyncFiveA", "AsyncFiveB");
        }

        [Fact]
        public void Send_BehaviorCallingNextTwice_RunsTheRestOfThePipelineTwice()
        {
            var journal = new Journal();
            var dispatcher = Build(s => s.AddSingleton(journal)
                .AddTransient<IRequestHandler<Echo, string>, EchoHandler>()
                .AddTransient<IPipelineBehavior<Echo, string>, Twice>()
                .AddTransient<IPipelineBehavior<Echo, string>, FiveA>());

            dispatcher.Send(new Echo("x")).Should().Be("x");
            dispatcher.Send(new Echo("y")).Should().Be("y");

            journal.Entries.Should().Equal("FiveA", "FiveA", "FiveA", "FiveA");
        }

        [Fact]
        public async Task SendAsync_InvalidRequest_ThrowsOnEveryCall()
        {
            var dispatcher = Build(s => s
                .AddTransient<IAsyncRequestHandler<AsyncEcho, string>, AsyncEchoHandler>()
                .AddTransient<IValidator<AsyncEcho>, AsyncEchoValidator>());

            var invalid = () => dispatcher.SendAsync(new AsyncEcho(""));

            (await invalid.Should().ThrowAsync<ValidationException>()).Which.Errors.Should().HaveCount(1);
            await invalid.Should().ThrowAsync<ValidationException>();
            (await dispatcher.SendAsync(new AsyncEcho("ok"))).Should().Be("ok");
        }

        [Fact]
        public void Send_BehaviorNextToDefaultValidation_AlwaysRuns()
        {
            var journal = new Journal();
            var dispatcher = Build(s => s.AddSingleton(journal)
                .AddTransient<IRequestHandler<Echo, string>, EchoHandler>()
                .AddTransient<IPipelineBehavior<Echo, string>, FiveA>());

            dispatcher.Send(new Echo("x"));
            dispatcher.Send(new Echo("x"));

            journal.Entries.Should().Equal("FiveA", "FiveA");
        }

        [Fact]
        public void Send_BehaviorsCachedForOneContainer_DoNotAffectAnother()
        {
            Build(s => s.AddTransient<IRequestHandler<Echo, string>, EchoHandler>()).Send(new Echo("x"));

            var journal = new Journal();
            Build(s => s.AddSingleton(journal)
                .AddTransient<IRequestHandler<Echo, string>, EchoHandler>()
                .AddTransient<IPipelineBehavior<Echo, string>, FiveA>()).Send(new Echo("x"));

            journal.Entries.Should().Equal("FiveA");
        }

        // ---------------- Errori ----------------

        [Theory]
        [InlineData(HandlerRegistrationMode.Startup)]
        [InlineData(HandlerRegistrationMode.LazyLoading)]
        public void Send_WithoutHandler_ThrowsNamingTheRequest(HandlerRegistrationMode mode)
        {
            var send = () => Build(_ => { }, o => o.RegistrationMode = mode).Send(new Echo("x"));

            send.Should().Throw<InvalidOperationException>().WithMessage("Nessun handler*Echo*");
        }

        [Fact]
        public async Task SendAsync_HandlerThrowingSynchronously_ReturnsFaultedTask()
        {
            var dispatcher = Build(s => s.AddTransient<IAsyncRequestHandler<AsyncEcho, string>, ThrowingAsyncEchoHandler>());

            var task = dispatcher.SendAsync(new AsyncEcho("x"));

            task.IsFaulted.Should().BeTrue();
            await ((Func<Task>)(() => task)).Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
        }

        [Fact]
        public async Task SendAsync_ForwardsCancellationToken()
        {
            var dispatcher = Build(s => s.AddTransient<IAsyncRequestHandler<AsyncEcho, string>, AsyncEchoHandler>());
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            var task = dispatcher.SendAsync(new AsyncEcho("x"), cts.Token);

            await ((Func<Task>)(() => task)).Should().ThrowAsync<OperationCanceledException>();
            task.IsCanceled.Should().BeTrue();
        }

        // ---------------- Tipi di supporto ----------------

        internal sealed class Journal
        {
            private readonly List<string> _entries = new();
            public void Add(string entry) { lock (_entries) _entries.Add(entry); }
            public IReadOnlyList<string> Entries { get { lock (_entries) return _entries.ToArray(); } }
        }

        internal sealed record Happened : INotification;
        internal sealed record AsyncHappened : IAsyncNotification;
        internal sealed record Echo(string Text) : IRequest<string>;
        internal sealed record AsyncEcho(string Text) : IAsyncRequest<string>;
        internal sealed record TwoResponses : IRequest<string>, IRequest<int>;

        internal sealed class HappenedOne(Journal journal) : INotificationHandler<Happened>
        {
            public void Handle(Happened notification) => journal.Add(nameof(HappenedOne));
        }

        internal sealed class HappenedTwo(Journal journal) : INotificationHandler<Happened>
        {
            public void Handle(Happened notification) => journal.Add(nameof(HappenedTwo));
        }

        internal sealed class OpenHandler<T>(Journal journal) : INotificationHandler<T> where T : INotification
        {
            public void Handle(T notification) => journal.Add($"open {typeof(T).Name}");
        }

        internal abstract class AsyncHappenedBase(Journal journal) : IAsyncNotificationHandler<AsyncHappened>
        {
            public async Task HandleAsync(AsyncHappened notification, CancellationToken cancellationToken = default)
            {
                journal.Add($"start {GetType().Name}");
                await Task.Delay(30, cancellationToken);
                journal.Add($"end {GetType().Name}");
            }
        }

        internal sealed class AsyncHappenedOne(Journal journal) : AsyncHappenedBase(journal);
        internal sealed class AsyncHappenedTwo(Journal journal) : AsyncHappenedBase(journal);

        internal sealed class AsyncHappenedThrowing : IAsyncNotificationHandler<AsyncHappened>
        {
            public Task HandleAsync(AsyncHappened notification, CancellationToken cancellationToken = default)
                => throw new InvalidOperationException("boom");
        }

        internal sealed class EchoHandler : IRequestHandler<Echo, string>
        {
            public string Handle(Echo request) => request.Text;
        }

        internal sealed class AsyncEchoHandler : IAsyncRequestHandler<AsyncEcho, string>
        {
            public Task<string> HandleAsync(AsyncEcho request, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(request.Text);
            }
        }

        internal sealed class ThrowingAsyncEchoHandler : IAsyncRequestHandler<AsyncEcho, string>
        {
            public Task<string> HandleAsync(AsyncEcho request, CancellationToken cancellationToken = default)
                => throw new InvalidOperationException("boom");
        }

        internal sealed class AsyncEchoValidator : AbstractValidator<AsyncEcho>
        {
            protected override void ValidateInternal(AsyncEcho instance, ValidationResult result)
            {
                if (instance.Text.Length == 0) result.AddError(nameof(instance.Text), "obbligatorio");
            }
        }

        internal sealed class TwoResponsesHandler : IRequestHandler<TwoResponses, string>, IRequestHandler<TwoResponses, int>
        {
            string IRequestHandler<TwoResponses, string>.Handle(TwoResponses request) => "text";
            int IRequestHandler<TwoResponses, int>.Handle(TwoResponses request) => 42;
        }

        internal abstract class JournalBehavior(Journal journal, int order) : IPipelineBehavior<Echo, string>, IOrderedPipelineBehavior
        {
            public int Order => order;
            public string Handle(Echo request, Func<Echo, string> next)
            {
                journal.Add(GetType().Name);
                return next(request);
            }
        }

        internal sealed class Zero(Journal journal) : JournalBehavior(journal, 0);
        internal sealed class FiveA(Journal journal) : JournalBehavior(journal, 5);
        internal sealed class FiveB(Journal journal) : JournalBehavior(journal, 5);

        internal sealed class Twice : IPipelineBehavior<Echo, string>, IOrderedPipelineBehavior
        {
            public int Order => 0;
            public string Handle(Echo request, Func<Echo, string> next)
            {
                next(request);
                return next(request);
            }
        }

        internal abstract class AsyncJournalBehavior(Journal journal, int order) : IPipelineBehaviorAsync<AsyncEcho, string>, IOrderedPipelineBehavior
        {
            public int Order => order;
            public Task<string> HandleAsync(AsyncEcho request, Func<AsyncEcho, CancellationToken, Task<string>> next, CancellationToken cancellationToken = default)
            {
                journal.Add(GetType().Name);
                return next(request, cancellationToken);
            }
        }

        internal sealed class AsyncZero(Journal journal) : AsyncJournalBehavior(journal, 0);
        internal sealed class AsyncFiveA(Journal journal) : AsyncJournalBehavior(journal, 5);
        internal sealed class AsyncFiveB(Journal journal) : AsyncJournalBehavior(journal, 5);
    }

    // Pubblici e top-level: usati per verificare la scansione degli assembly.
    public sealed record ScannedNotification : INotification;
    public sealed record ScannedAsyncNotification : IAsyncNotification;

    public sealed class ScannedHandler : INotificationHandler<ScannedNotification>, IAsyncNotificationHandler<ScannedAsyncNotification>
    {
        public static int Calls;
        public void Handle(ScannedNotification notification) => Interlocked.Increment(ref Calls);
        public Task HandleAsync(ScannedAsyncNotification notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
