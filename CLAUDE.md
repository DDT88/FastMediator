# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

FastMediator is a high-performance .NET library (targets `net8.0` and `net10.0`) implementing the Mediator pattern, published as a NuGet package. It minimizes hot-path allocations with strongly typed invokers created once per container, rather than using reflection per dispatch.

## Solution Structure

- **`FastMediator/`** — Core library (the NuGet package)
- **`FastMediator.UnitTests/`** — xUnit tests with FluentAssertions (keep on 7.x: v8+ has a commercial license)
- **`FastMediator.Benchmarks/`** — BenchmarkDotNet benchmarks
- **`TestConsole/`** — Manual integration/demo console app

## Common Commands

```bash
# Build
dotnet build

# Run all tests
dotnet test

# Run a single test
dotnet test --filter "FullyQualifiedName~Send_WithValidRequest_ReturnsCorrectResponse"

# Run benchmarks (BenchmarkSwitcher; must use Release config)
dotnet run -c Release -f net10.0 --project FastMediator.Benchmarks -- --filter *
# MediatR head-to-head comparison only:
dotnet run -c Release -f net10.0 --project FastMediator.Benchmarks -- --filter *MediatRComparison*

# Pack NuGet (version defined in FastMediator.csproj)
dotnet pack ./FastMediator/FastMediator.csproj -c Release
```

`ci.yml` builds and tests every push to `master` and every PR. Publishing to NuGet is automated via GitHub Actions and triggered by pushing a `v*` tag.

## Core Architecture

### Dispatch flow

`Dispatcher` is the library's sole entry point — consumers inject it directly, not an `IMediator` interface.

- **`Dispatcher` is registered as Scoped** and resolves handlers/behaviors from the **ambient** `IServiceProvider` (the current scope). It does **not** create a per-request DI scope, so in a web request the handler's scoped dependencies share the request scope (MediatR-like semantics). Verified by `AmbientScopeTests`.
- **`DispatcherRegistry` (singleton, one per container)** maps each request/notification type to a typed invoker (`FastMediator/Dispatch/`): `RequestInvoker<TReq,TRes>`, `AsyncRequestInvoker<,>`, `NotificationInvoker<>`, `AsyncNotificationInvoker<>`. Reflection is used only to create an invoker; a dispatch is a dictionary lookup plus a virtual call, with no boxing of the response and no intermediate async state machine. It is built when first resolved, so handlers registered after `AddFastMediator` are seen.

Each request invoker decides on its first call whether there is anything to run (`PipelineState`). With no behaviors, or only the built-in validation and no `IValidator<TReq>`, it calls the handler directly from then on. This is cached, so state must never be shared between containers (no statics). Behaviors are sorted stably by `Order` (ties keep registration order), without mutating the array returned by the container.

A notification type has one invoker that calls every handler once. Do not map one delegate per handler: each would call them all.

### Registration modes (`HandlerRegistrationMode`)

| Mode | Behavior |
|------|----------|
| `Startup` (default) | All invokers created when `Dispatcher` is first resolved |
| `LazyLoading` | Invokers created on first use |
| `Hybrid` | Creates invokers for `WarmupTypes` at startup, lazy for the rest |

### Pipeline behaviors

Behaviors implement `IPipelineBehavior<TReq,TRes>` (sync) or `IPipelineBehaviorAsync<TReq,TRes>`. Implement `IOrderedPipelineBehavior` to control execution order (lower `Order` = runs earlier). Built-in orders:

- `ValidationBehavior`: `Order = -10` (always first)
- `DiagnosticBehavior`: `Order = 999` (always last)

Behaviors are registered by `AddFastMediator` based on `FastMediatorOptions` flags:

- `EnableDiagnostics` → `DiagnosticBehavior` + `DiagnosticBehaviorAsync`
- `EnableTiming` → `TimingBehavior` + `TimingBehaviorAsync`
- `EnableDetailedLogging` → `LoggingBehavior` + `LoggingBehaviorAsync`

`ValidationBehavior` is registered when `options.EnableValidation` is `true` (the default). Set it to `false` to remove validation from the pipeline entirely so behavior-free requests hit the fast path.

### Validation

Implement `AbstractValidator<T>` and override `ValidateInternal`. Validators are discovered by Scrutor scanning (same assembly scan as handlers) and injected into `ValidationBehavior` via `IValidator<T>`. Failures throw `ValidationException` containing a list of `ValidationError`.

### Key interfaces

| Interface | Purpose |
|-----------|---------|
| `IRequest<TResponse>` | Sync request |
| `IAsyncRequest<TResponse>` | Async request |
| `INotification` | Sync fire-and-forget notification |
| `IAsyncNotification` | Async notification |
| `IRequestHandler<TReq,TRes>` | Sync handler |
| `IAsyncRequestHandler<TReq,TRes>` | Async handler |
| `INotificationHandler<T>` / `IAsyncNotificationHandler<T>` | Notification handlers (multiple per notification) |

### DI registration

```csharp
services.AddFastMediator(options =>
{
    options.EnableTiming = true;
    options.RegistrationMode = HandlerRegistrationMode.Startup;
});
```

`AddFastMediator` is the entry point; `AddCustomMediator` remains as an `[Obsolete]` alias. Handlers, validators, and behaviors are discovered by Scrutor's `FromApplicationDependencies()` scan by default, or constrained with `scan => scan.FromAssemblyOf<T>()`. Notes:

- The scan covers public types only, **including open-generic behaviors**. FastMediator's own types are excluded, so built-in behaviors are enabled only by options.
- Scanned registrations that repeat an existing (service, implementation) pair are dropped. A manual registration made *after* `AddFastMediator` is not deduplicated and would run twice.
- `options.HandlerLifetime` (default `Transient`) sets the lifetime of scanned handlers.
