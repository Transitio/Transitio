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
 
## Dependency injection
 
`AddTransitioMediator` registers the mediator (`IMediator`, `ISender`, `IPublisher`) and scans
assemblies for concrete request handlers, notification handlers, and **closed** pipeline behaviors,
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
this scan — only pipeline behaviors.
 
## Not in this version
 
The following are planned for a later release: streaming requests (`IStreamRequest` /
`IAsyncEnumerable`) and `RequestPreProcessor` / `RequestPostProcessor` hooks.