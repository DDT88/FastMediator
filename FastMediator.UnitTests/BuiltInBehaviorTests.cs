using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FastMediator.Configuration;
using FastMediator.Core;
using FastMediator.DependencyInjection;
using FastMediator.Interfaces;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using static FastMediator.UnitTests.DispatchBehaviorTests;

namespace FastMediator.UnitTests
{
    /// <summary>Log prodotti dai behavior integrati di logging, timing e diagnostica.</summary>
    public class BuiltInBehaviorTests
    {
        private static Dispatcher Build(RecordingLoggerFactory logs, Action<FastMediatorOptions> configure)
        {
            var services = new ServiceCollection();
            services.AddTransient<IRequestHandler<Echo, string>, EchoHandler>();
            services.AddTransient<IAsyncRequestHandler<AsyncEcho, string>, ThrowingAsyncEchoHandler>();
            services.AddFastMediator(scan => scan.FromAssemblyOf<string>(), logs, configure);
            return services.BuildServiceProvider().GetRequiredService<Dispatcher>();
        }

        [Fact]
        public void DetailedLogging_LogsRequestAndResponseContent()
        {
            var logs = new RecordingLoggerFactory(LogLevel.Information);

            Build(logs, o => o.EnableDetailedLogging = true).Send(new Echo("ciao")).Should().Be("ciao");

            logs.Messages.Should().HaveCount(2);
            logs.Messages[0].Should().Contain("Request").And.Contain("\"text\": \"ciao\"");
            logs.Messages[1].Should().Contain("Response").And.Contain("ciao");
        }

        [Fact]
        public async Task DetailedLogging_WhenHandlerFails_LogsTheExceptionAndRethrows()
        {
            var logs = new RecordingLoggerFactory(LogLevel.Error);
            var dispatcher = Build(logs, o => o.EnableDetailedLogging = true);

            var send = () => dispatcher.SendAsync(new AsyncEcho("x"));

            await send.Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
            logs.Exceptions.Should().ContainSingle().Which.Message.Should().Be("boom");
        }

        [Fact]
        public void Timing_LogsElapsedTimeAtDebugLevel()
        {
            var logs = new RecordingLoggerFactory(LogLevel.Debug);

            Build(logs, o => o.EnableTiming = true).Send(new Echo("x"));

            logs.Messages.Should().Contain(m => m.Contains("Completata elaborazione Echo in "));
        }

        [Fact]
        public void Diagnostics_ListsTheOtherBehaviors()
        {
            var logs = new RecordingLoggerFactory(LogLevel.Debug);

            Build(logs, o => { o.EnableDiagnostics = true; o.EnableTiming = true; }).Send(new Echo("x"));

            logs.Messages.Where(m => m.StartsWith("- ")).Should().Equal(
                "- TimingBehavior`2 (Ordine: 998)", "- ValidationBehavior`2 (Ordine: -10)");
        }

        [Fact]
        public void DetailedLogging_NonSerializableRequest_FallsBackToProperties()
        {
            var logs = new RecordingLoggerFactory(LogLevel.Information);
            var services = new ServiceCollection();
            services.AddTransient<IRequestHandler<Cyclic, string>, CyclicHandler>();
            services.AddFastMediator(scan => scan.FromAssemblyOf<string>(), logs, o => o.EnableDetailedLogging = true);

            services.BuildServiceProvider().GetRequiredService<Dispatcher>().Send(new Cyclic()).Should().Be("ok");

            logs.Messages.Should().Contain(m => m.Contains("\"Name\": \"ciclo\""));
        }

        internal sealed class Cyclic : IRequest<string>
        {
            public string Name => "ciclo";
            public Cyclic Self => this;
        }

        internal sealed class CyclicHandler : IRequestHandler<Cyclic, string>
        {
            public string Handle(Cyclic request) => "ok";
        }

        private sealed class RecordingLoggerFactory(LogLevel minimum) : ILoggerFactory, ILogger
        {
            public List<string> Messages { get; } = new();
            public List<Exception> Exceptions { get; } = new();

            public ILogger CreateLogger(string categoryName) => this;
            public void AddProvider(ILoggerProvider provider) { }
            public void Dispose() { }
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => logLevel >= minimum;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (!IsEnabled(logLevel)) return;
                Messages.Add(formatter(state, exception));
                if (exception is not null) Exceptions.Add(exception);
            }
        }
    }
}
