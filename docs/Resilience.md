# Resilience
 
[← Back to README](../README.md) · [Getting Started](getting-started.md)
 
`Transitio.Resilience` runs an operation through a **pipeline** of resilience strategies. It has no dependencies beyond
`Microsoft.Extensions.DependencyInjection.Abstractions` (for `AddTransitioResilience`). It is standalone: it does not
depend on any other Transitio package.
 
This version ships **retry**, **timeout**, **fallback** and a **circuit breaker**.
 
```csharp
using Transitio.Resilience;
 
var pipeline = new ResiliencePipelineBuilder()
    .AddRetry(o =>
    {
        o.MaxRetryAttempts = 3;
        o.Delay = TimeSpan.FromMilliseconds(200);
        o.BackoffType = BackoffType.Exponential;
        o.UseJitter = true;
    })
    .Build();
 
string body = await pipeline.ExecuteAsync(async ct => await http.GetStringAsync(url, ct), cancellationToken);
```
 
## Pipelines
 
- `ResiliencePipelineBuilder` adds strategies in order, **outermost first**. `Build()` returns an immutable, thread-safe
  `ResiliencePipeline`; an empty builder returns `ResiliencePipeline.Empty`, which just runs the action. Builders are not
  thread-safe. Options are validated (and copied) when a strategy is added.
- Run an action with `ExecuteAsync` (returns a result or nothing) or the synchronous `Execute`. State overloads
  (`ExecuteAsync(state, (state, ct) => ...)`) let you pass a non-capturing lambda.
- The action takes a `CancellationToken`: pass it on to whatever the action calls so cancellation works.
- Async actions return `ValueTask<T>`. An `async ct => ...` lambda works as is; for a method returning `Task<T>` write
  `ct => new ValueTask<T>(Method(ct))`.
- The synchronous `Execute` runs the same strategies and **blocks the calling thread** while a strategy waits (for example a
  retry delay). Prefer `ExecuteAsync` where you can. The first attempt runs on the calling thread, but an attempt that follows a
  wait may run on a thread-pool thread: do not rely on thread-affine state (`[ThreadStatic]`, STA/COM) in a synchronous action
  that can be retried.
 
## Retry
 
`AddRetry` calls the action again when it fails.
 
| Option | Default | Meaning |
|---|---|---|
| `MaxRetryAttempts` | 3 | Retries after the first call (so up to `1 + MaxRetryAttempts` calls). `0` means no retry. |
| `Delay` | 2 s | Base wait before a retry. |
| `BackoffType` | `Constant` | `Constant`: `Delay`; `Linear`: `Delay × n`; `Exponential`: `Delay × 2^(n-1)` (n = retry number, from 1). |
| `MaxDelay` | none | Upper bound for the computed wait, applied after backoff and jitter. A wait returned by `DelayGenerator` is not capped. |
| `UseJitter` | off | Multiplies each wait by a random factor in [0.5, 1.5) so many callers do not retry in lockstep. |
| `DelayGenerator` | none | `Func<RetryDelayContext, TimeSpan?>`: replace the wait; return `null` to keep the computed one (a negative value counts as zero). |
| `ShouldHandle` | any exception | Which outcomes are retried (see below). |
| `OnRetry` | none | Called before each retry (and its wait, which may be zero) with the retry number, the wait and the failed outcome. Not called for the final failure. |
| `RandomSource` | `Random.Shared` | The `[0, 1)` source for jitter; set a fixed one in tests. |
 
When the retries run out, the **last exception is rethrown unchanged** (not wrapped); for a result-based retry the last
result is returned.
 
### What is retried
 
By default every exception is retried **except** cancellation requested through the caller's token: if that token is
cancelled, the call stops immediately (also while waiting between retries) and the pipeline never swallows or retries it.
An `OperationCanceledException` from anywhere else (for example an inner timeout) is an ordinary failure and is retried.
 
To choose, use `Handle<TException>(filter)` and `HandleResult<TResult>(predicate)`; they combine with *or* and
**replace** the default:
 
```csharp
o.Handle<HttpRequestException>(e => e.StatusCode >= HttpStatusCode.InternalServerError)
 .Handle<TimeoutException>();
 
// retry on a returned value, for example a response with status 503
o.HandleResult<HttpResponseMessage>(r => (int)r.StatusCode == 503).Handle<HttpRequestException>();
```
 
A result that is retried is discarded, not disposed: if the result is `IDisposable` (such as `HttpResponseMessage`), dispose it
in `OnRetry` (`o.OnRetry = e => (e.Outcome.Result as IDisposable)?.Dispose();`), otherwise each discarded
response keeps its connection until the garbage collector runs.
 
`HandleResult` alone does **not** retry exceptions; add `Handle<Exception>()` (or a narrower type) to keep retrying them.
You can also set `ShouldHandle` directly with a `Func<Outcome, bool>`. `Outcome` has `Exception`, `IsSuccess`, `Result` and
`TryGetResult<T>(out T)` (a `null` result reads as `null` for reference and nullable types, so `HandleResult<string?>(s => s is null)` works). The result is only captured (and a value-type result boxed) when you use a custom predicate.
Even with a custom predicate a cancelled caller token is never retried. An exception thrown by your predicate or callback
propagates to the caller; it is not treated as a failed attempt.
 
## Timeout
 
`AddTimeout(TimeSpan)` (or `AddTimeout(TimeoutOptions)` with an `OnTimeout` callback) cancels the action when it runs too long.
 
```csharp
var pipeline = new ResiliencePipelineBuilder()
    .AddRetry(o => o.MaxRetryAttempts = 2)
    .AddTimeout(TimeSpan.FromSeconds(5))     // inside the retry: each attempt gets 5 seconds
    .Build();
```
 
- **Position decides the scope.** A timeout added *after* `AddRetry` sits inside it and limits **each attempt**; added
  *before* `AddRetry` it sits outside and limits the **whole call**, including the waits between retries.
- The action's `CancellationToken` is a linked token: it is cancelled when the time is up **or** when the caller's token is
  cancelled. Pass it on to whatever the action calls.
- When the time is up the pipeline throws `TimeoutRejectedException` (it has a `Timeout` property and the cancellation as
  `InnerException`). It derives from `TimeoutException`, so the retry strategy's default handling retries it. If the
  *caller's* token was cancelled, you get the plain `OperationCanceledException` instead: caller cancellation always wins.
- Cancellation is **cooperative**. A timeout can only stop an action that watches its token; an action that ignores it keeps
  running, and if it eventually returns a result (or throws something other than a cancellation) that is what the caller
  gets.
- The limit must be greater than zero and at most `int.MaxValue` milliseconds (about 24.8 days); `Timeout.InfiniteTimeSpan`
  means no limit. Every call gets its own timer.
 
## Fallback
 
`AddFallbackValue(value)`, `AddFallback(async (outcome, ct) => ...)` or `AddFallback(FallbackOptions<T>)` produce a replacement
result when a call fails (or returns an unacceptable result), so the caller gets a value instead of an exception.
 
```csharp
var pipeline = new ResiliencePipelineBuilder()
    .AddFallback<Price>(async (outcome, ct) => await cache.GetLastKnownPriceAsync(ct))   // outermost: runs last
    .AddRetry(o => o.MaxRetryAttempts = 2)
    .AddTimeout(TimeSpan.FromSeconds(2))
    .Build();
```
 
- **Typed.** A fallback applies only to calls whose result type is exactly the type it was added for (`Price` above).
  `ExecuteAsync<int>` or the result-less `ExecuteAsync` on the same pipeline pass straight through. (`int` and `int?` are
  different types.)
- Which outcomes are replaced follows the same rules as retry: by default every exception except cancellation requested by
  the caller's token (which is never replaced); `Handle<T>(filter)` and `HandleResult<T>(predicate)` choose, combine with
  *or* and replace the default. An exception that is not handled propagates unchanged.
- `FallbackAction` receives the failed `Outcome` and the caller's token. `OnFallback` runs just before it. An exception
  thrown by the fallback itself (or by your predicate or callback) propagates to the caller.
- `AddFallbackValue` has its own name so that `null` is a valid value (`AddFallbackValue<string?>(null)`).
- **Order matters.** Put the fallback **first** so it wraps the other strategies and only runs once the retries and the timeout
  have given up. A fallback placed *inside* a retry hides every failure, so nothing is ever retried. A fallback placed
  *inside* a timeout never answers for that timeout either: the timeout cancels the token the fallback sees, and a cancelled
  token is never handled.
 
## Circuit breaker
 
A circuit breaker stops calling a service that keeps failing, so it can recover and the callers fail fast instead of piling up.
 
```csharp
var breakerControl = new CircuitBreakerController();
var pipeline = new ResiliencePipelineBuilder()
    .AddFallback<Quote>((outcome, ct) => new ValueTask<Quote>(Quote.Unavailable))
    .AddCircuitBreaker(o =>
    {
        o.FailureThreshold = 5;                      // five failures in a row open the circuit
        o.BreakDuration = TimeSpan.FromSeconds(30);  // then reject calls for 30 s
        o.Controller = breakerControl;               // optional: observe / isolate / reset by hand
    })
    .Build();
```
 
States and behavior:
 
| State | Behavior |
|---|---|
| `Closed` | Calls run. Handled failures are counted; **consecutive** failures reaching `FailureThreshold` open the circuit. Any other outcome resets the count. |
| `Open` | Calls are rejected with `CircuitBrokenException` (its `RetryAfter` is what is left of the break) without running the action. |
| `HalfOpen` | After `BreakDuration` the **next** call is a single trial; calls arriving while it runs are rejected (`RetryAfter` is zero). Success closes the circuit and clears the count; a failure opens it again for a full new break. |
| `Isolated` | Held open by `controller.Isolate()`: everything is rejected (`RetryAfter` is `null`) until `controller.Reset()`. |
 
- The breaker's state lives in the **pipeline you build** and is shared by every call on it, from any thread (named pipelines from
  DI are singletons, so they share it as intended). Building the same builder twice gives two independent breakers.
- What counts as a failure follows the same rules as retry: by default every exception except cancellation requested by the
  caller's token, which counts as neither failure nor success (and a cancelled trial lets the next call be the trial).
  `Handle<T>(filter)` and `HandleResult<T>(predicate)` choose; results counted as failures are still returned to the caller.
  Outcomes that are not handled count as successes.
- A failing call still throws its **own** exception; only calls rejected by an open circuit throw `CircuitBrokenException`.
- `OnOpened`, `OnHalfOpened` and `OnClosed` receive a `CircuitBreakerEventArgs` (previous and new state, the failure that
  opened the circuit, the break duration). They run outside the breaker's lock, so they may call the controller. An exception
  thrown by one propagates to the caller (replacing the call's own result or exception, as with `OnRetry`, `OnTimeout` and
  `OnFallback`); if `OnHalfOpened` throws, the trial slot is freed so the next call can be the trial.
- `CircuitBreakerController` reads `State`, and `Isolate()` / `Reset()` change it. It is bound to the pipeline built from the
  options that carry it (one controller per breaker, so build the pipeline once; a second `Build()` with the same controller
  throws); using it before `Build()` throws. Results of calls that were already
  running when you isolate or reset are ignored.
- `State` stays `Open` after the break duration until a call arrives and starts the trial.
- **Order matters.** Put a fallback *outside* the breaker to answer while it is open. A retry outside the breaker will see
  `CircuitBrokenException` as an ordinary exception and (by default) retry it; use `Handle<T>` on the retry to avoid retrying
  rejections. A timeout *inside* the breaker makes slow calls count as failures; a timeout *outside* it does not, because the breaker then sees
  a cancelled token (which it never counts) and the slow call is not recorded as a failure.
 
## Mediator: a `ResilienceBehavior`
 
`Transitio.Resilience` does not depend on `Transitio.Mediator` (and `Transitio.Mediator` does not depend on it), but they fit
together: a pipeline behavior can run requests through a named resilience pipeline. This is a recipe you copy into your
project; it is compiled and run by the test suite (`tests/Transitio.Resilience.Tests/MediatorRecipeTests.cs`), so it stays
correct.
 
```csharp
// Opt-in marker: only requests that implement it go through a resilience pipeline.
public interface IResilientRequest
{
    string Pipeline => "default";           // the name given to AddPipeline
}
 
public sealed class ResilienceBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    private readonly IServiceProvider _services;
 
    public ResilienceBehavior(IServiceProvider services) => _services = services;
 
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (request is not IResilientRequest resilient)
        {
            return await next();
        }
 
        var pipeline = _services.GetRequiredService<ResiliencePipelineProvider>().GetPipeline(resilient.Pipeline);
        return await pipeline.ExecuteAsync(async token => await next().WaitAsync(token).ConfigureAwait(false), cancellationToken);
    }
}
 
// registration
services.AddTransitioResilience()
    .AddPipeline("default", b => b.AddRetry(o => o.MaxRetryAttempts = 3))
    .AddPipeline("pricing", b => b
        .AddFallback<Quote>((outcome, ct) => new ValueTask<Quote>(Quote.Unavailable))
        .AddCircuitBreaker(o => o.FailureThreshold = 5)
        .AddTimeout(TimeSpan.FromSeconds(2)));
services.AddTransitioMediator(typeof(Program).Assembly);   // finds ResilienceBehavior<,> and your handlers
 
public sealed record GetQuote(string Symbol) : IRequest<Quote>, IResilientRequest
{
    public string Pipeline => "pricing";
}
```
 
Things to know:
 
- **The provider is resolved only for opted-in requests** (the behavior takes `IServiceProvider`), so the behavior is harmless in a
  container that scans it but has no `AddTransitioResilience()`: an open-generic `IPipelineBehavior<,>` found by the assembly scan
  applies to every request, and a constructor dependency on `ResiliencePipelineProvider` would fail them all.
- **Opt in per request.** An open-generic behavior applies to every request, and retrying a request that is not idempotent
  (a command that charges a card, sends an email, ...) is dangerous. The marker keeps resilience to the requests you choose.
- **A retry runs the rest of the Mediator pipeline again**: the behaviors registered after this one and the handler.
- **A timeout stops waiting, not the handler.** Mediator's `RequestHandlerDelegate` takes no token, so the pipeline's linked token
  cannot reach the handler; `WaitAsync(token)` lets the timeout (or the caller's cancellation) end the wait while the handler
  keeps running with the original token. A handler that is still running when a retry starts can run twice at once.
- A circuit breaker (and any pipeline's state) is shared by every `Send` that uses the same pipeline name, which is what you want.
- Registration order decides nesting as for any behavior: register this one after logging or validation behaviors if those
  should run once per `Send`, before them if they should run on every retry.
 
## Dependency injection
 
```csharp
services.AddTransitioResilience()
    .AddPipeline("inventory", b => b.AddRetry(o => o.MaxRetryAttempts = 2));
 
public class StockClient(ResiliencePipelineProvider pipelines)
{
    private readonly ResiliencePipeline _pipeline = pipelines.GetPipeline("inventory");
}
```
 
- `AddPipeline(name, (builder, serviceProvider) => ...)` gives you the service provider (for options or other services).
- A pipeline is built on first use and the **same instance** is returned every time, so state is shared between callers.
- A registered `TimeProvider` (register it as a singleton) is used for all delays; otherwise `TimeProvider.System`.
- If building a pipeline throws (for example a service the configure callback needs is not ready), the failure is not cached: the next `GetPipeline` call builds again.
- `GetPipeline` with an unknown name throws `InvalidOperationException` naming it; registering a name twice throws too.
 
## Testing
 
All waiting goes through a `TimeProvider` (`ResiliencePipelineBuilder.TimeProvider`), so tests do not sleep. With
`FakeTimeProvider` (package `Microsoft.Extensions.TimeProvider.Testing`):
 
```csharp
var time = new FakeTimeProvider();
var pipeline = new ResiliencePipelineBuilder { TimeProvider = time }
    .AddRetry(o => { o.MaxRetryAttempts = 1; o.Delay = TimeSpan.FromSeconds(5); })
    .Build();
 
var pending = pipeline.ExecuteAsync(ct => Flaky(ct));   // the first attempt ran; the retry waits 5 s
time.Advance(TimeSpan.FromSeconds(5));                  // release it
var result = await pending;
```
 
Set `RetryOptions.RandomSource = () => 0.5` to make jitter deterministic.
 
## Not in this version
 
A failure-ratio (sampling window) breaker mode, bulkhead, rate limiting, hedging, telemetry, and an
`HttpClient` integration.