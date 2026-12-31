# Changelog
All notable changes to this project are documented in this file.
The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),  
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [2.3.0] 2027-01-20
### Added
- **`Transitio.Resilience`** - new package: resilience pipelines with no dependencies beyond DI abstractions. This
  package provides **retry**: `new ResiliencePipelineBuilder().AddRetry(...).Build()`, then `ExecuteAsync` / `Execute`.
  Constant, linear or exponential backoff with `MaxDelay` and optional jitter, a `DelayGenerator` override, retrying by
  exception type (`Handle<T>`) or by returned value (`HandleResult<T>`), an `OnRetry` callback, and cancellation that is
  honored between retries (a cancelled caller token is never retried). When the retries run out the last exception is
  rethrown unchanged. Named pipelines via `services.AddTransitioResilience().AddPipeline(...)` and
  `ResiliencePipelineProvider`. All waiting goes through `TimeProvider`, so tests can use `FakeTimeProvider`.
  **Timeout**: `AddTimeout(TimeSpan)` / `AddTimeout(TimeoutOptions)` cancels the action through a linked token and throws
  `TimeoutRejectedException` (a `TimeoutException`, so retries handle it by default); its position decides whether it limits
  each attempt (inside a retry) or the whole call (outside). Caller cancellation always wins over the timeout.
  **Fallback**: `AddFallbackValue(value)` / `AddFallback((outcome, ct) => ...)` / `AddFallback(FallbackOptions<T>)` return a
  replacement result when a call fails or returns an unacceptable result; it applies only to calls whose result type is
  exactly the fallback's type, never replaces caller cancellation, and shares `Handle<T>` / `HandleResult<T>` with retry.
  **Circuit breaker**: `AddCircuitBreaker(...)` opens after `FailureThreshold` consecutive failures, rejects calls with
  `CircuitBrokenException` (with `RetryAfter`) for `BreakDuration`, then lets a single trial call decide whether to close or
  re-open; a `CircuitBreakerController` can `Isolate()` / `Reset()` it and read its `State`, and `OnOpened` / `OnHalfOpened` /
  `OnClosed` report transitions. Thread-safe, per built pipeline; caller cancellation counts as neither failure nor success.
  A documented, test-compiled `ResilienceBehavior<TRequest, TResponse>` recipe runs opted-in Mediator requests through a named
  pipeline (no dependency between the packages). See `docs/resilience.md`.

## [2.2.0] - 2027-01-10
### Added
- **`Transitio.Mediator`** - `IRequestPreProcessor<TRequest>` and `IRequestPostProcessor<TRequest, TResponse>`:
  read-only hooks that run directly around the handler, inside every pipeline behavior (so a short-circuiting
  behavior skips them and a transaction behavior covers them). Run in registration order; an exception stops the
  request, and post-processors do not run when the handler throws. Closed registrations and open generics are found by `AddTransitioMediator` scanning. `Send` only. See `docs/mediator.md`.
- **`Transitio.Mediator`** - streaming requests. `IStreamRequest<T>`, `IStreamRequestHandler<TRequest, T>` (returns
  `IAsyncEnumerable<T>`), `IStreamPipelineBehavior<TRequest, T>` and `ISender.CreateStream(...)` (typed and `object`
  overloads). A missing handler or null request throws at the call; the handler and behaviors run when the sequence is
  enumerated, once per enumeration; tokens from `CreateStream` and `WithCancellation` reach the handler. The scan finds stream
  handlers and closed or open-generic stream behaviors. `CreateStream` is a default interface method on `ISender`
  (throws `NotSupportedException`), so existing implementations still compile. See `docs/mediator.md`.
- **`Transitio.Assertions`** - structural equivalency and small additions:
  - `BeEquivalentTo` / `NotBeEquivalentTo` on objects (and `BeEquivalentTo(expected, options)` on collections) compare
    members recursively: expectation-driven (anonymous types work), order-insensitive collections, dictionaries by key,
    cycle-safe, with every difference reported by path. Options: `Excluding` (path or expression), `WithStrictOrdering`,
    `UsingStringComparison`, `WithMaxDepth`.
  - Strings: `BeEquivalentTo` (ignore case), `Contain`/`StartWith`/`EndWith` with `StringComparison`, `ContainAll`,
    `ContainAny`, `MatchRegex`, `BeOneOf`. `BeOneOf` also on objects, numbers and other comparables.
  - Enums: `Should()` returns `EnumAssertions<T>` (`Be`, `NotBe`, `BeOneOf`, `BeDefined`, `HaveFlag`, `NotHaveFlag`, plus the
    common object assertions). `Be`/`NotBe` take the enum type (or `null`) first; an `object` overload remains so existing calls such as `Be(someObject)` keep compiling.
- **`Transitio.Validation`** - asynchronous conditions: `WhenAsync` / `UnlessAsync` on a rule chain and as grouping
  blocks (with and without a `CancellationToken`). Same semantics as `When`/`Unless` (governs the whole chain, evaluated
  before the property is read, once per rule); sync and async conditions run in the order written and stop at the first
  `false`. Run through `ValidateAsync` only; the synchronous `Validate` throws an `InvalidOperationException` naming the
  property. See `docs/validation.md`.
- **`Transitio.Validation`** - asynchronous rules. `MustAsync(...)` (value, or parent + value, with a `CancellationToken`),
  `AbstractValidator<T>.ValidateAsync` / `ValidateAndThrowAsync`, and `ValidateAsync` on `IValidator` / `IValidator<T>`
  (default interface methods that call the synchronous `Validate`, so existing implementations still compile).
  Rules run in declaration order with the same cascade, `When`/`Unless`, `RuleForEach` and `SetValidator` behavior as
  `Validate`. The synchronous `Validate` on a validator with an async rule throws `InvalidOperationException` naming
  the property instead of blocking. See `docs/validation.md`.
- **`Transitio.Mapper`** - `ProjectTo<TDestination>(mapper)` on `IQueryable`: translates a configured map into a
  `Select` expression a query provider (EF Core) can run, so only the mapped columns are read. Supports same-named
  members, flattening, nested objects, collections, `Ignore`, `Include`, `ReverseMap` and record constructors. Delegate-only
  features (`MapFrom(Func)`, `Condition`, `NullSubstitute`, hooks, `ConvertUsing`, `Using`, `ConstructUsing`) and
  self-referencing maps are refused with an error naming the member. New `MapFromExpression(s => ...)` for projectable
  custom members, and `IProjectionMapper.GetProjection<TSource, TDestination>()`. Verified against EF Core (SQLite) in the integration tests. See `docs/mapping-features.md`.
- **`Transitio.Mapper`** - constructor-based mapping. Destinations without a parameterless constructor (positional
  records, immutable classes) are built through a public constructor, chosen as the one with the most parameters that
  can all be supplied (same-named source member ignoring case, flattening, `ForMember`/`ForCtorParam`, or the parameter
  default); ties and unsatisfiable constructors fail with a clear error and in `AssertConfigurationIsValid()`.
  Members a constructor binds are not assigned again. New `ConstructUsing(...)` and `ForCtorParam(name, ...)`.
  Maps for types with a parameterless constructor are unchanged. See `docs/mapping-features.md`.
### Fixed
- **`Transitio.Mapper`** - `Map(source, destination)` with `SetIgnoreNullValues(true)` restored the destination's old value
  over a `ForMember(..., MapFrom(...))` result whenever the same-named source member was null; the custom mapping now wins, as it does when mapping to a new instance.
 
## [2.1.0] - 2026-12-31
### Added
- **`Transitio.Validation`** - conditional rules, collection rules and nested validators:
  - `When` / `Unless` on a rule chain (governs the whole chain, evaluated before the property is read)
    and as grouping blocks inside the validator (`When(x => ..., () => { RuleFor(...); })`, nestable).
  - `RuleForEach` validates every element of a collection; failures are named `Items[0]`, `Items[1]`, ...
  - `SetValidator` composes a child validator (instance or per-call factory, so self-referencing
    validators work); failures are reported under the parent path (`Shipping.City`, `Lines[1].Sku`).
    `WithMessage`/`WithErrorCode` after `SetValidator` throw `InvalidOperationException` rather than being ignored.
    Nullable reference properties need no `!`, a base-type validator can validate a derived property, and
    cyclic object graphs terminate (a validator is not re-entered for an instance it is already validating).
    `RuleForEach` messages name the property (`'Tags' must not be empty.`); `PropertyName` carries the index.
  - See `docs/validation.md` and the new demo in `samples/BasicSample`.
- **`Transitio.Mapper`** - mapping hooks, null substitution and flattening:
  - `BeforeMap` / `AfterMap` (with and without `IMappingContext`) on a map; `BeforeMap` sees the new or
    supplied destination before members are mapped, `AfterMap` the final result. Base (`Include`d) hooks run first.
  - `ForMember(..., o => o.NullSubstitute(value))` and `NullSubstituteWith(() => ...)` supply a value for
    a null source member or `MapFrom` result (a type mismatch fails at configuration time).
  - Flattening convention: `CustomerAddressCity` maps from `Customer.Address.City` with no `ForMember`;
    exact matches and `ForMember` take precedence, null intermediates are skipped (the member keeps its initializer value), `SetIgnoreNullValues` applies to a null leaf, and
    `AssertConfigurationIsValid()` understands it.
  - See `docs/mapping-features.md` and the new demo in `samples/BasicSample`.
- **Mediator: parallel notification publishing.** `AddTransitioMediator(o => o.PublishStrategy = NotificationPublishStrategy.Parallel, ...)`
  starts all handlers before awaiting any. Sequential remains the default; failures from every handler are still
  collected into one `AggregateException`.
- **Mediator: `AddTransitioPipelineBehavior`** registers a behavior that is generic only in `TRequest` (fixed
  response type) by closing it over the request types in the given assemblies. This is the supported route for
  the "partially generic behavior" limitation noted in 1.4.0; the assembly scan itself is unchanged.
- **Assertions:** `BeInAscendingOrder` / `BeInDescendingOrder` (default comparer, custom `IComparer<T>`, or key selector),
  `BeSubsetOf`, `BeSupersetOf`, `ContainInOrder`, `ContainInConsecutiveOrder` and `Match(predicate)` for collections;
  `BeCloseTo(expected, precision)` for `DateTime`, `DateTimeOffset` and `TimeSpan`; `Match(predicate)` for comparable and
  numeric values and `Match<T>(predicate)` for objects. Ordering assertions compare strings ordinally (never by the
  current culture; pass `StringComparer.CurrentCulture` to opt in) and report non-comparable elements with a clear
  `InvalidOperationException` that points to the comparer and key-selector overloads.
- **Dependency:** `Decorate<TService, TDecorator>()`, `Decorate(Type, Type)` and `Decorate<TService>(factory)` wrap
  existing service registrations with a decorator. Lifetime and registration order are preserved, the container still
  owns and disposes the inner instance, and repeated calls nest.
### Fixed
- **`Transitio.Mapper`** - collection properties whose elements need no mapping (`List<string>`, `string[]`,
  `List<int>`, enum/`Guid` lists, sets, and same-typed objects without a `CreateMap`) were silently left
  `null` on the destination; top-level `Map<List<string>>(...)` threw "Mapping not found". They are now copied
  into the requested destination shape (array, `List<T>`, `IList<T>`, `IReadOnlyList<T>`, `HashSet<T>`,
  `ISet<T>`). Dictionaries are still not mapped (unchanged). Property- and top-level collection mapping now share one implementation.
- **Mediator:** the request-wrapper cache is now keyed by request type and response type, so sending the same
  request as `Send<string>` and then `Send<object>` (covariant `IRequest<out TResponse>`) no longer throws
  `InvalidCastException`; the second call reports a clear "no handler" error instead.
 
## [2.0.0] - 2026-12-22
### Breaking
- **`net8.0` is no longer targeted.** All packages now target `net10.0` and `net11.0`; .NET 8 left Microsoft's support on
  10 November 2026. Applications that must stay on .NET 8 should keep using the 1.6.x packages.
- Minimum dependency versions rose with the move: `Transitio.Dependency`, `Transitio.Validation`,
  `Transitio.Mediator` and `Transitio.Logging` now require `Microsoft.Extensions.*` 10.0.16 on `net10.0` (previously
  8.0.0). On `net11.0`, `Transitio.Dependency` requires `Microsoft.Extensions.DependencyInjection` 11.0.1; the other
  three need only the `DependencyInjection.Abstractions` / `Logging.Abstractions` assemblies, which ship inside the
  .NET 11 runtime, so they declare no `Microsoft.Extensions.*` package dependency there. Public APIs are unchanged,
  so no code changes are needed on .NET 10 or 11.
### Added
- All packages now target **.NET 11** (`net11.0`).
- Build and test now run on every pull request and push to `main` (Linux and Windows). A package with a known
  high or critical vulnerability fails that build.
### Changed
- Test tooling upgraded: `xunit` 2.9.3, `xunit.runner.visualstudio` 4.0.2, `Microsoft.NET.Test.Sdk` 18.13.0,
  `coverlet.collector` 10.1.1.
- The sample project uses `Microsoft.Extensions.*` 10.0.16 / 11.0.1, which also resolves the `System.Text.Json`
  advisory GHSA-jhxf-6qff-p2jg.
- Dependabot now groups test-tooling updates and also watches GitHub Actions.
- Debug symbols are now published as `.snupkg` packages with SourceLink, so you can step into Transitio source from
  your debugger. Previously the legacy symbols package was rejected by nuget.org as a duplicate and no symbols were
  published.
### Fixed
- Package metadata: `Transitio.Office` and `Transitio.Logging` now use the same repository URL casing as the other
  packages.
- Broken comparison links and the Semantic Versioning link in this changelog.
## [1.6.0] - 2026-12-11
### Added
- **`Transitio.Office` — Excel**: cell formatting via `SetStyle` (bold/italic, font size and color, fill,
  borders, number formats, alignment, wrap; works on single cells, `"A1:C1"` ranges, and empty cells),
  `SetColumnWidth`/`SetRowHeight`, `MergeCells`, `FreezePanes`, `SetFormula`, and real **dates**
  (`DateTime`/`DateTimeOffset` in `SetCell`/`AddRow`, shown as `yyyy-mm-dd` unless a format is set).
- **`Transitio.Office` — Word**: headers and footers (`SetHeader`/`SetFooter`, with `AddPageNumber()` and
  `AddPageCount()` fields), bulleted and numbered lists (`AddBulletedList`/`AddNumberedList`; each numbered
  list restarts at 1), hyperlinks (`AddHyperlink`), and `AddPageBreak`.
- **`Transitio.Office` — PDF**: automatic pagination (`AddFlow` with `PdfFlowBuilder`: paragraphs, tables
  with repeated header rows, images, spacing and page breaks flow across pages), header/footer text with
  `{page}`/`{pages}` placeholders (`SetHeader`/`SetFooter`), clickable links (`AddLink`/`AddLinkArea`), and
  opt-in auto-sized table rows (`PdfTableOptions.AutoRowHeight`).
- Link targets are restricted to `http`, `https` and `mailto` in both Word and PDF.
- Documentation: `docs/office.md` covers every new feature, and `OfficeFeaturesDemo` in `samples/BasicSample`
  exercises them (including a new automatically paginated `handbook.pdf`).
### Changed
- Excel `DateTime`/`DateTimeOffset` cell values no longer throw `NotSupportedException`; they are stored as
  dates. Dates before 1900-01-01, which Excel cannot represent, throw `ArgumentOutOfRangeException`.
- Excel workbooks now always include an `xl/styles.xml` part and a `bookViews` element (what Excel itself
  writes), and formulas make the workbook recalculate when opened.
### Fixed
- Excel: a workbook with more than Excel's 64,000 distinct cell formats now throws `InvalidOperationException` instead of
  producing a file Excel offers to "repair", and style lookup is no longer quadratic in the number of distinct styles.
- Excel A1-style references with an absurdly long column (e.g. `"QPUBDFTR1"`) silently wrapped around into a
  valid-looking column and addressed the wrong cell; they now throw `FormatException`.
- Text containing a newline was silently mangled: Word showed it as a space and PDF drew the two lines run
  together. In Word a newline is now a line break; in PDF paragraphs and table cells it is a hard line break
  (a blank line keeps its space), and any other control character in PDF text is shown as a space.
- Text containing characters XML cannot represent (control characters such as a vertical tab, or a broken
  surrogate pair) made `Build()` throw a cryptic `ArgumentException` for Word and Excel. They are now replaced
  (control characters with a space, the rest with U+FFFD).
- Excel's own limits are now enforced instead of producing a file Excel offers to "repair": cell text up to
  32,767 characters, formulas up to 8,192, number-format strings up to 255, and font sizes from 1 to 409 points.
## [1.5.0] - 2026-12-02
### Added
- **`Transitio.Office`** — a new standalone package that generates PDF, Word (`.docx`), and Excel
  (`.xlsx`) files, with **no third-party dependency of any kind** — everything is hand-written on
  top of the .NET base class library (`System.IO.Compression`/`System.Xml.Linq` for Word/Excel's
  Open Packaging Conventions ZIP+XML structure, and a from-scratch byte-level object/
  cross-reference writer for PDF). This version is a fluent builder API for constructing documents
  in code — `PdfDocumentBuilder`/`WordDocumentBuilder`/`ExcelWorkbookBuilder` — covering text,
  paragraphs, tables, basic formatting/styling, and PNG/JPEG image embedding per format.
  Template-based generation (filling in an existing document) is planned for a later release. PDF
  content streams are compressed with `/FlateDecode` (via the BCL's `ZLibStream`) to reduce file
  size, with no new dependency; PNG images embedded in a PDF get a proper `/SMask` for
  transparency, built by a from-scratch PNG pixel decoder (no new dependency there either). See
  `docs/office.md` for the full feature list and per-format "not in this version" limitations.
- Documentation: `docs/office.md`, plus an `OfficeFeaturesDemo` in `samples/BasicSample`.
## [1.4.0] - 2026-10-20
### Added
- **`Transitio.Logging`** — a new standalone package that adds structured, correlation-aware
  context on top of `Microsoft.Extensions.Logging`, without introducing a new logging
  backend/sink system. `CorrelationContext.BeginScope`/`logger.BeginCorrelationScope` flow a
  correlation id across async boundaries via `AsyncLocal`, `logger.BeginScope(("Key", value), ...)`
  attaches structured properties to every log entry for the scope's duration, and
  `logger.TimeOperation(...)` logs elapsed time on dispose using a structured message template.
  It depends only on `Microsoft.Extensions.Logging.Abstractions` and
  `Microsoft.Extensions.DependencyInjection.Abstractions` (for `AddTransitioLogging`) — never on
  Transitio.Mapper/Validation/Mediator/Dependency, matching every other package's "standalone,
  install what you need" design. Integration with those packages is documented as copy-paste
  recipes in `docs/logging.md` and demonstrated end-to-end in `samples/BasicSample` and
  `tests/Transitio.Integration.Tests`.
- Documentation: `docs/logging.md`, plus a `LoggingFeaturesDemo` in `samples/BasicSample`.
- **`Transitio.Assertions`** — a generic `Should<T>() where T : struct, IComparable<T>` fallback
  overload, so any custom comparable struct (not just the built-in `DateTime`/`DateTimeOffset`/
  `TimeSpan`/`char`) gets ordering/range assertions, matching what `docs/assertions.md` already
  documented but the source didn't yet implement.
- `Transitio.Assertions` is now demonstrated end-to-end in `samples/BasicSample` for the first
  time, via a new `AssertionsFeaturesDemo`.
### Known limitations
- **`Transitio.Mediator`** — `IMediator`'s request-handler wrapper cache is keyed by request type
  only, not by `(request type, response type)`. Calling `Send<TResponse>` for the same request type
  with two different `TResponse` values (e.g. after widening via `IRequest<out TResponse>`
  covariance) can hit a stale cached wrapper and throw an unrelated `InvalidCastException` instead
  of the intended "no handler registered" error.
- **`Transitio.Mediator`** — manually registering a pipeline behavior that is generic in only one
  type parameter (e.g. fixed to a specific response type) via
  `services.AddTransient(typeof(IPipelineBehavior<,>), typeof(SomeBehavior<>))` throws at startup
  (`ArgumentException: Arity of open generic service type ... does not equal arity of open generic
  implementation type`) — the .NET DI container requires matching arity between the open service
  and implementation types. Register per closed request type instead: see
  [Pipeline behaviors](docs/mediator.md#pipeline-behaviors).
## [1.3.0] - 2026-09-12
### Added
- **`Transitio.Mediator`** — open-generic pipeline behaviors (e.g. `LoggingBehavior<TRequest, TResponse>`)
  are now discovered by `AddTransitioMediator`'s assembly scan and registered against the open
  `IPipelineBehavior<,>` service type, so they no longer require manual registration.
- **`Transitio.Validation`** — `CascadeMode.StopOnFirstFailure`, set per property with
  `RuleFor(...).Cascade(CascadeMode.StopOnFirstFailure)`, stops running validators for that
  property after the first failure instead of collecting them all.
- **`Transitio.Mapper`** — `Map(source, destination)` maps a source object onto an existing
  destination instance in place (useful for updating an already-tracked entity/DTO), instead of
  always allocating a new one. `ForMember`/`Ignore`/`Condition` behave the same as
  `Map<TDestination>(source)`; a `ConvertUsing` converter configured for the pair is not supported
  by this overload and throws.
- **`Transitio.Dependency`** — `TryAddTransitio`/`TryAddKeyedTransitio` mirror every
  `AddTransitio`/`AddKeyedTransitio` overload, but only register if `IMapper` (or, for the keyed
  variant, the given key) is not already registered — the first call wins, for composing modules
  that may each want to ensure Transitio is available.
- **`Transitio.Assertions`** — dictionary assertions (`ContainKey`, `NotContainKey`, `ContainValue`,
  `NotContainValue`) and `Guid`/`Guid?` support for `.Should()`.
## [1.2.0] - 2026-07-18
### Added
- **`Transitio.Assertions`** — a new standalone, fluent assertion package for tests. Call `.Should()` on any
  value to begin an assertion chain (`value.Should().Be(expected)`, `name.Should().StartWith("Tra")`,
  `items.Should().HaveCount(3).And.Contain("x")`, `age.Should().BeInRange(0, 120)`), with clear, readable
  failure messages and an optional `because` reason on every assertion.
- Assertion families: object equality/nullability/type (`Be`, `NotBe`, `BeNull`, `BeOfType<T>`,
  `BeAssignableTo<T>`, `BeSameAs`), booleans, strings (`Contain`, `StartWith`, `EndWith`, `HaveLength`,
  `Match` with `*`/`?` wildcards), numbers (`BeGreaterThan`, `BeInRange`, `BePositive`, `BeNegative`,
  `BeApproximately` for floating-point), other comparables such as `DateTime`/`DateTimeOffset`/`TimeSpan`/`char`
  (ordering and range), collections (`BeEmpty`, `HaveCount`, `Contain`, `OnlyContain`, `BeEquivalentTo`),
  and exceptions (`act.Should().Throw<T>().WithMessage("*..*")`, `WithInnerException<T>`, `ThrowAsync<T>`).
- The package is **dependency-free** and framework-agnostic — it throws its own `AssertionException`, so it
  works under xUnit, NUnit, or MSTest without referencing any of them.
- Documentation: `docs/assertions.md`.
## [1.1.0] 2026-07-14
### Added
- **`Transitio.Mediator`** — a new standalone, in-process mediator package. Send requests to a single handler with `mediator.Send(...)`
  (`IRequest<TResponse>` / `IRequestHandler<TRequest, TResponse>`), including void requests via `IRequest` / `IRequestHandler<TRequest>`,
  and publish notifications to many handlers with `mediator.Publish(...)` (`INotification` / `INotificationHandler<TNotification>`).
- **Pipeline behaviors** — `IPipelineBehavior<TRequest, TResponse>` wraps request handling for cross-cutting concerns (logging,
  validation, transactions); behaviors run in registration order and can short-circuit or transform the response.
- **DI registration** — `AddTransitioMediator(params Assembly[])` (and a `ServiceLifetime` overload) registers `IMediator`/`ISender`/
  `IPublisher` and scans for handlers and closed pipeline behaviors (default `Transient`).
- Documentation: `docs/mediator.md`, plus a `MediatorFeaturesDemo` in `samples/BasicSample`.
### Changed
- **`Transitio.Validation` and `Transitio.Mediator`** now depend on `Microsoft.Extensions.DependencyInjection.Abstractions` instead of
  the full `Microsoft.Extensions.DependencyInjection` package. Both libraries only register and resolve services, so the lighter contracts
  package is the correct dependency. Consumers that relied on the concrete container flowing transitively (e.g. calling
  `BuildServiceProvider()` without referencing it directly) should add `Microsoft.Extensions.DependencyInjection` themselves — as most host
  applications already do.

## [1.0.8] 2026-07-13
### Changed
- Document alignment.
## [1.0.7] 2026-07-13
### Added
- **`Transitio.Validation`** — a new standalone, fluent object-validation package. Derive from `AbstractValidator<T>` and declare rules with `RuleFor(...)`; validation returns a `ValidationResult` (`IsValid`, `Errors`) and `ValidateAndThrow` raises a `ValidationException`.
- Built-in validators: `NotNull`, `NotEmpty`, `Must`, `Equal` / `NotEqual`, `Length` / `MinimumLength` / `MaximumLength`, `Matches`, `EmailAddress`, and `GreaterThan` / `GreaterThanOrEqual` / `LessThan` / `LessThanOrEqual` / `InclusiveBetween`, plus `WithMessage` / `WithErrorCode` chain modifiers.
- **DI registration** — `AddTransitioValidation(params Assembly[])` (and a `ServiceLifetime` overload) scans for `IValidator<T>` implementations with a public parameterless constructor and registers them (default `Singleton`).
- Documentation: `docs/validation.md`, plus a `ValidationFeaturesDemo` in `samples/BasicSample`.
## [1.0.6] 2026-06-16
### Added
- **Assembly scanning for profiles** — `AddTransitio(params Assembly[])` and `AddProfilesFromAssemblies(...)` / `AddProfilesFromAssemblyContaining<T>()` discover and register all `MappingProfile` types automatically.
- **Configurable service lifetime** — `AddTransitio(ServiceLifetime, ...)` registers the mapper as `Singleton` / `Scoped` / `Transient`, so a `ConvertUsing<TConverter>()` converter can depend on scoped services (e.g. a `DbContext`) without a captive dependency.
- **Fail-fast configuration validation** — opt in with `cfg.ValidateConfiguration()` to validate every map at startup (during `AddTransitio`) instead of at the first `Map` call.
- **Keyed mappers** — `AddKeyedTransitio(key, ...)` registers multiple independent mapper configurations side by side, resolvable via .NET keyed services (`GetRequiredKeyedService<IMapper>(key)` or `[FromKeyedServices]`).
- Documentation: split into a thin `README.md` plus a `docs/` folder (getting-started, mapping-features, converters, inheritance, dependency-injection), and a `DependencyFeaturesDemo` in `samples/BasicSample`.
### Changed
- `IMapper` is now resolvable and constructor-injectable directly from the container (in addition to the `TransitioDependency.Mapping.Mapper` accessor).
## [1.0.5] - 2026-06-11
### Changed
- Switched the project license to the MIT License.
## [1.0.4] - 2026-06-10
### Added
- **Full object transformation** with `ConvertUsing(...)`: type-based (`ConvertUsing<TConverter>()`), instance-based (`ConvertUsing(instance)`), and delegate-based (`ConvertUsing((src, ctx) => ...)`) converters.
- Context-aware mapping via `IMappingContext`.
- **Inheritance & reuse** with `Include<TBaseSource, TBaseDestination>()` and `IncludeBase<TBaseSource, TBaseDestination>()`, including multi-level inheritance and overriding inherited members via `ForMember`.
### Fixed
- Test suite corrections.
## [1.0.3] - 2026-06-01
### Added
- Custom member mapping with `ForMember(...).MapFrom(...)`.
- Property `Ignore()` and conditional mapping `Condition(...)`.
- Reverse mapping with `ReverseMap()`.
- `SetIgnoreNullValues(true)` to preserve destination defaults when source values are null.
- Collection mapping: `List` -> `List`, `IEnumerable` -> array, and `IEnumerable` -> Interface destinations.
- Expanded samples and tests.
## [1.0.2] - 2026-05-21
### Added
- CI/CD pipeline and release automation.
## [1.0.1] - 2026-05-21
### Added
- Initial license file.
## [1.0.0] - 2026-05-21
### Added
- Initial release of the Transitio mapping framework: `CreateMap`, profiles, name-based member mapping, nested object mapping, and `Microsoft.Extensions.DependencyInjection` integration via `Transitio.Dependency`.
 
[2.1.0]: https://github.com/Transitio/Transitio/compare/v2.0.0...v2.1.0
[2.0.0]: https://github.com/Transitio/Transitio/compare/v1.6.0...v2.0.0
[1.6.0]: https://github.com/Transitio/Transitio/compare/v1.5.0...v1.6.0
[1.5.0]: https://github.com/Transitio/Transitio/compare/v1.4.0...v1.5.0
[1.4.0]: https://github.com/Transitio/Transitio/compare/v1.3.0...v1.4.0
[1.3.0]: https://github.com/Transitio/Transitio/compare/v1.2.0...v1.3.0
[1.2.0]: https://github.com/Transitio/Transitio/compare/v1.1.0...v1.2.0
[1.1.0]: https://github.com/Transitio/Transitio/compare/v1.0.8...v1.1.0
[1.0.8]: https://github.com/Transitio/Transitio/compare/v1.0.7...v1.0.8
[1.0.7]: https://github.com/Transitio/Transitio/compare/v1.0.6...v1.0.7
[1.0.6]: https://github.com/Transitio/Transitio/compare/v1.0.5...v1.0.6
[1.0.5]: https://github.com/Transitio/Transitio/compare/v1.0.4...v1.0.5
[1.0.4]: https://github.com/Transitio/Transitio/compare/v1.0.3...v1.0.4
[1.0.3]: https://github.com/Transitio/Transitio/compare/v1.0.2...v1.0.3
[1.0.2]: https://github.com/Transitio/Transitio/compare/v1.0.1...v1.0.2
[1.0.1]: https://github.com/Transitio/Transitio/compare/v1.0.0...v1.0.1
[1.0.0]: https://github.com/Transitio/Transitio/releases/tag/v1.0.0