# Mediator
 
[← Back to README](../README.md) · [Getting Started](getting-started.md)
 
`Transitio.Mediator` is a lightweight in-process mediator (CQRS-style). Send a request to its
single handler, or publish a notification to many handlers, with optional pipeline behaviors for
cross-cutting concerns. It is **standalone** — it does not depend on `Transitio.Mapper` or
`Transitio.Dependency`, only on `Microsoft.Extensions.DependencyInjection`.
 
```bash
dotnet add package Transitio.Mediator
```
 
## Requests and handlers
 
A request implements `IRequest<TResponse>`; exactly one `IRequestHandler<TRequest, TResponse>`
handles it.
 
```csharp
using Transitio.Mediator;
 
public record Ping(string Message) : IRequest<string>;
 
public class PingHandler : IRequestHandler<Ping, string>
{
    public Task<string> Handle(Ping request, CancellationToken cancellationToken)
        => Task.FromResult($"Pong: {request.Message}");
}
 
string reply = await mediator.Send(new Ping("hi")); // "Pong: hi"
```
 
Let the response type be inferred from the request (`Send(new Ping(...))`). Because
`IRequest<out TResponse>` is covariant, explicitly widening the response — e.g.
`Send<object>(new Ping(...))` — resolves no handler at runtime, since handlers are registered
against the request's declared response type (`string` here).
 
### Void requests
 
For requests that produce no value, implement `IRequest` and `IRequestHandler<TRequest>` — the
response is `Unit` behind the scenes, so the same pipeline serves both:
 
```csharp
public record DoWork(string Tag) : IRequest;
 
public class DoWorkHandler : IRequestHandler<DoWork>
{
    public Task Handle(DoWork request, CancellationToken cancellationToken)
    {
        // ... do the work ...
        return Task.CompletedTask;
    }
}
 
await mediator.Send(new DoWork("nightly"));
```
 
## Notifications
 
A notification implements `INotification` and is delivered to every registered
`INotificationHandler<TNotification>`. Handlers run **sequentially** in registration order; zero
handlers is a no-op (see [Parallel publishing](#parallel-publishing) to change that). Every handler is invoked even if an earlier one throws — the collected
failures are surfaced together as an `AggregateException`, so one faulty handler never silently
skips the rest.
 
```csharp
public record UserRegistered(string Email) : INotification;
 
public class SendWelcomeEmail : INotificationHandler<UserRegistered>
{
    public Task Handle(UserRegistered notification, CancellationToken cancellationToken) { /* ... */ }
}
 
public class WriteAuditLog : INotificationHandler<UserRegistered>
{
    public Task Handle(UserRegistered notification, CancellationToken cancellationToken) { /* ... */ }
}
 
await mediator.Publish(new UserRegistered("ada@example.com")); // both handlers fire
```
 
### Parallel publishing
 
By default handlers run one after another. To start every handler before awaiting any of them, set the
publish strategy when registering the mediator:
 
```csharp
services.AddTransitioMediator(
    o => o.PublishStrategy = NotificationPublishStrategy.Parallel,
    typeof(UserRegistered).Assembly);
```
 
Handlers then overlap wherever they `await`. Failure semantics are the same as sequential: every handler
runs, and all failures are collected into one `AggregateException`; cancellation surfaces as an
`OperationCanceledException` under both strategies.
 
Handlers resolved from the same scope share that scope's services, so with `Parallel` a scoped service
such as an EF Core `DbContext` (not thread-safe) may be used by several handlers at once. Keep to
`Sequential` (the default) if your handlers share such services. Calling the plain `AddTransitioMediator`
overloads never resets the options; the last configuring call wins.
 
## Pipeline behaviors
 
An `IPipelineBehavior<TRequest, TResponse>` wraps request handling to add cross-cutting behavior
(logging, validation, transactions). Behaviors run in registration order around the handler; call
`next()` to continue the pipeline or skip it to short-circuit, and you can transform the response.
 
```csharp
public class LoggingBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public async Task<TResponse> Handle(
        TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        // before
        var response = await next(); // invoke the next behavior / the handler
        // after
        return response;
    }
}
```
 
## Streaming requests
 
A handler that produces many results over time implements `IStreamRequestHandler<TRequest, TResponse>` and returns an
`IAsyncEnumerable<TResponse>`; callers consume it with `await foreach` over `CreateStream`:
 
```csharp
public record GetOrders(int Year) : IStreamRequest<OrderDto>;
 
public class GetOrdersHandler : IStreamRequestHandler<GetOrders, OrderDto>
{
    public async IAsyncEnumerable<OrderDto> Handle(GetOrders request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var order in repository.StreamAsync(request.Year, cancellationToken))
            yield return order.ToDto();
    }
}
 
await foreach (var order in mediator.CreateStream(new GetOrders(2026), cancellationToken))
    Process(order);
```
 
- `CreateStream` (on `ISender`/`IMediator`) throws immediately for a `null` request or when no handler is registered
  (`InvalidOperationException` naming `IStreamRequestHandler<,>`). Nothing else runs until the sequence is enumerated, and
  each enumeration runs the handler and pipeline again (a cold stream).
- Every layer receives the token of the enumeration it runs for: the one passed to `CreateStream` combined with the one
  supplied through `.WithCancellation(...)`. A behavior's `cancellationToken` parameter is that token, and the handler
  gets it even when a behavior enumerates `next()` with a plain `await foreach`. A layer that returns `null` instead of a
  sequence fails with a clear error.
- Mark the handler's token parameter `[EnumeratorCancellation]`: it then receives the token passed to `CreateStream` and a
  token supplied with `.WithCancellation(...)`. Breaking out of the `await foreach` early disposes the handler's iterator
  (its `finally` blocks run). Exceptions thrown by the handler surface during enumeration.
- A scoped mediator resolves the handler from its scope when `CreateStream` is called, so keep the scope alive until
  the enumeration ends (do not return the sequence out of a `using var scope`). Handler and behavior instances are created once per
  `CreateStream` call.
- `CreateStream(object request)` is the type-erased overload (items come back as `object?`); the request's runtime type must
  implement exactly one `IStreamRequest<T>`.
- **Stream pipeline behaviors**, `IStreamPipelineBehavior<TRequest, TResponse>`, wrap the sequence the same way
  `IPipelineBehavior` wraps a response: registration order, the first registered outermost. `Handle` returns the sequence to
  enumerate: `next()` unchanged, a filtered or transformed version of it, or one of its own. They are separate from
  `IPipelineBehavior`, which does not run for stream requests.
 
```csharp
public class CountingBehavior<TRequest, TResponse> : IStreamPipelineBehavior<TRequest, TResponse>
    where TRequest : IStreamRequest<TResponse>
{
    public IAsyncEnumerable<TResponse> Handle(TRequest request, StreamHandlerDelegate<TResponse> next, CancellationToken ct)
        => Count(next());
 
    private static async IAsyncEnumerable<TResponse> Count(IAsyncEnumerable<TResponse> source)
    {
        var n = 0;
        await foreach (var item in source) { n++; yield return item; }
        Console.WriteLine($"streamed {n} items");
    }
}
```
 
`ISender` gained `CreateStream` as a default interface method that throws `NotSupportedException`, so a hand-written
`ISender`/`IMediator` (a test double, a decorator) keeps compiling; override it to forward streams.
 
## Pre- and post-processors
 
For work that only needs to *observe* a request, `IRequestPreProcessor<TRequest>` and
`IRequestPostProcessor<TRequest, TResponse>` are simpler than a pipeline behavior: no `next`, no return value.
 
```csharp
public class AuditPre<TRequest> : IRequestPreProcessor<TRequest> where TRequest : notnull
{
    public Task Process(TRequest request, CancellationToken cancellationToken) { /* record the request */ return Task.CompletedTask; }
}
 
public class NotifyPost : IRequestPostProcessor<CreateOrder, int>
{
    public Task Process(CreateOrder request, int response, CancellationToken cancellationToken) { /* use the new id */ return Task.CompletedTask; }
}
```
 
- **Position.** They sit directly around the handler, *inside* every behavior:
  behaviors (outer) → pre-processors → handler → post-processors → behaviors (unwinding). A behavior that
  short-circuits (validation, caching) skips both; a transaction or logging behavior covers them. A post-processor
  sees the handler's response before outer behaviors can transform it.
- **Order and failure.** Processors run one at a time in registration order. An exception from any stage propagates
  unchanged and stops the remaining stages; post-processors do not run when the handler throws.
- **Read-only.** They cannot replace the request or response or short-circuit. Use a behavior for that.
- **Matching.** By the exact request type (closed registration) or an open generic (`AuditPre<TRequest>`,
  `X<TRequest, TResponse>`), found by `AddTransitioMediator` assembly scanning like behaviors. The built-in container
  does not resolve a processor for a base type or interface. An open-generic processor must use exactly the interface's
  type parameters (`IRequestPreProcessor<TRequest>` over `X<TRequest>`, `IRequestPostProcessor<TRequest, TResponse>` over
  `X<TRequest, TResponse>`); one that does not (for example a class implementing both interfaces, or fixing `TResponse`)
  is skipped by the scan without an error. Use two separate classes, or register it yourself with
  `services.AddTransient<IRequestPreProcessor<MyRequest>, X<MyRequest>>()`.
- **Void requests** use `Unit` as `TResponse` (`IRequestPostProcessor<DoWork, Unit>`).
- **Scope.** `Send` only; not notifications or streams (use `IStreamPipelineBehavior` for streams).
 
## Dependency injection
 
`AddTransitioMediator` registers the mediator (`IMediator`, `ISender`, `IPublisher`) and scans
assemblies for concrete request handlers, notification handlers, stream handlers, request pre-/post-processors, and **closed** request/stream pipeline behaviors,
registering each as its closed interface. Handlers are created by the container, so they may take
constructor dependencies.
 
```csharp
using Transitio.Mediator;
 
services.AddTransitioMediator(typeof(PingHandler).Assembly);
 
// Resolve and use:
var mediator = provider.GetRequiredService<IMediator>();
```
 
The default lifetime is `Transient`; pass a `ServiceLifetime` to override it.
 
**Open-generic** pipeline behaviors (e.g. `LoggingBehavior<,>`) are discovered automatically too —
the scan registers them against the open `IPipelineBehavior<,>` service type, so the container
builds a closed behavior for whatever request/response pair is resolved:
 
```csharp
services.AddTransitioMediator(typeof(PingHandler).Assembly); // LoggingBehavior<,> is discovered automatically
```
 
Only behaviors generic in **both** type parameters are auto-registered this way. A behavior that's
only partially generic (e.g. fixed to a specific response type) is not discovered by the scan; register
it with `AddTransitioPipelineBehavior` (below) or manually. Closed behaviors from the same scan always wrap open-generic ones from the outside —
this ordering comes from the two-pass scan itself and isn't independently configurable.
 
Manual registration still works if you'd rather be explicit, or need a specific behavior on a
different lifetime than the rest of the scan:
 
```csharp
services.AddTransient(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));
```
 
This open-to-open form only works for a behavior that's generic in **both** type parameters,
matching the arity of `IPipelineBehavior<,>` itself. A behavior that's only partially generic (e.g.
`StringResponseBehavior<TRequest> : IPipelineBehavior<TRequest, string>`) has different arity, so
the same registration throws at startup (`ArgumentException: Arity of open generic service type
... does not equal arity of open generic implementation type`) — the .NET DI container requires the
service and implementation open generic types to match arity. Register it per closed request type
instead:
 
```csharp
services.AddTransient<IPipelineBehavior<Greet, string>, StringResponseBehavior<Greet>>();
```
 
`AddTransitioPipelineBehavior` does that for you: it closes the behavior over every concrete request type
in the assemblies you pass that implements `IRequest<string>` (request types that violate the
behavior's generic constraints are skipped), and is idempotent:
 
```csharp
services.AddTransitioPipelineBehavior(typeof(StringResponseBehavior<>), typeof(Greet).Assembly);
services.AddTransitioPipelineBehavior(typeof(LoggingBehavior<,>));   // fully open: no assemblies needed
```
 
An optional `ServiceLifetime` overload is available; the behavior must be generic in `TRequest` only
(or in both parameters).
 
Open-generic `IRequestHandler<,>`/`INotificationHandler<>` implementations are not discovered by
this scan — only pipeline behaviors (request and stream) and processors.
 
## Not in this version
 
The following are planned for a later release: exception handlers and streaming notifications.