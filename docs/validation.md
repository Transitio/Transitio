# Validation
 
[← Back to README](../README.md) · [Getting Started](getting-started.md)
 
`Transitio.Validation` is a lightweight, fluent object-validation library. Declare rules for a
type, run them, and get a structured result. It is **standalone** — it does not depend on
`Transitio.Mapper` or `Transitio.Dependency`.
 
```bash
dotnet add package Transitio.Validation
```
 
## Defining a validator
 
Derive from `AbstractValidator<T>` and declare rules in the constructor with `RuleFor(...)`:
 
```csharp
using Transitio.Validation;
 
public class CustomerValidator : AbstractValidator<Customer>
{
    public CustomerValidator()
    {
        RuleFor(c => c.Name)
            .NotEmpty().WithMessage("Name is required")
            .MaximumLength(50);
 
        RuleFor(c => c.Email)
            .NotNull()
            .EmailAddress();
 
        RuleFor(c => c.Age)
            .InclusiveBetween(0, 150);
    }
}
```
 
## Running validation
 
```csharp
var validator = new CustomerValidator();
 
ValidationResult result = validator.Validate(customer);
 
if (!result.IsValid)
{
    foreach (var failure in result.Errors)
        Console.WriteLine($"[{failure.ErrorCode}] {failure.PropertyName}: {failure.ErrorMessage}");
}
```
 
By default, every validator on a property runs on each `Validate` call (a **Continue** cascade), so
all failures are reported at once rather than stopping at the first. Override this per property
with `.Cascade(...)` — see [Cascade mode](#cascade-mode).
 
`ValidationResult` exposes:
 
| Member | Description |
| --- | --- |
| `IsValid` | `true` when there are no failures |
| `Errors` | `IReadOnlyList<ValidationFailure>` |
| `ToString()` | the error messages joined by newlines |
 
Each `ValidationFailure` carries `PropertyName`, `ErrorMessage`, `AttemptedValue`, and an optional
`ErrorCode`.
 
### Throwing on failure
 
```csharp
validator.ValidateAndThrow(customer); // throws ValidationException when invalid
```
 
`ValidationException.Errors` (and `.Result`) expose the failures.
 
## Built-in validators
 
| Validator | Applies to | Notes |
| --- | --- | --- |
| `NotNull()` | any | |
| `NotEmpty()` | any | empty string / whitespace, empty collection, or default value |
| `Must(predicate)` | any | `Func<TProperty,bool>` or `Func<T,TProperty,bool>` |
| `Equal(value)` / `NotEqual(value)` | any | optional `IEqualityComparer<T>` |
| `Length(min, max)` | string | |
| `MinimumLength(n)` / `MaximumLength(n)` | string | |
| `Matches(pattern)` | string | regular expression |
| `EmailAddress()` | string | |
| `GreaterThan` / `GreaterThanOrEqual` | `IComparable<T>` | |
| `LessThan` / `LessThanOrEqual` | `IComparable<T>` | |
| `InclusiveBetween(min, max)` | `IComparable<T>` | |
 
Value-based validators (length, format, comparison) treat a `null` value as a **skip**, so they
compose cleanly with `NotNull()` instead of producing duplicate failures.
 
### Customizing messages and codes
 
`WithMessage` and `WithErrorCode` apply to the most recently added validator in the chain:
 
```csharp
RuleFor(c => c.Name).NotEmpty().WithMessage("Name is required").WithErrorCode("REQUIRED");
```
 
## Custom rules
 
Use `Must` for ad-hoc logic:
 
```csharp
RuleFor(c => c.Age).Must(age => age % 2 == 0).WithMessage("Age must be even");
 
// The instance-aware overload gives access to the whole object:
RuleFor(c => c.DiscountCode).Must((customer, code) => customer.IsPremium || code is null);
```
 
## Cascade mode
 
By default a property's validators all run and every failure is collected (`CascadeMode.Continue`).
Call `.Cascade(CascadeMode.StopOnFirstFailure)` to stop at the first failing validator for that
property instead — it can appear anywhere in the chain and always governs the whole property:
 
```csharp
RuleFor(c => c.Name)
    .Cascade(CascadeMode.StopOnFirstFailure)
    .NotEmpty().WithMessage("Name is required")
    .MaximumLength(50); // only runs if NotEmpty passed
```
 
## Conditional rules
 
`When` / `Unless` run a rule only if a condition on the object being validated holds. On a rule
chain the condition governs the **whole chain**, wherever it appears, and is evaluated before the
property is read - so it can guard a `null` parent. Several conditions on one rule must all hold.
 
```csharp
RuleFor(o => o.Coupon).NotEmpty().MinimumLength(3).When(o => o.IsGift);
RuleFor(o => o.Shipping!.City).NotEmpty().When(o => o.Shipping != null);
RuleFor(o => o.Notes).MaximumLength(200).Unless(o => o.Notes == null);
```
 
To apply a condition to several rules, group them in a `When`/`Unless` block inside the validator
constructor (blocks can be nested; a rule must satisfy every enclosing condition):
 
```csharp
When(o => o.IsGift, () =>
{
    RuleFor(o => o.Coupon).NotEmpty();
    RuleFor(o => o.GiftMessage).NotEmpty();
});
```
 
## Collections: `RuleForEach`
 
`RuleForEach` applies a rule chain to every element. Failures are named `Items[0]`, `Items[1]`, ...
Messages name the property itself (`'Tags' must not be empty.`) while `PropertyName` carries the
index. A `null` collection produces no failures (add `RuleFor(x => x.Items).NotNull()` to require it)
and `Cascade(StopOnFirstFailure)` applies per element. The expression must select a property or field.
 
```csharp
RuleForEach(o => o.Tags).NotEmpty().MaximumLength(20);
```
 
## Nested validators: `SetValidator`
 
`SetValidator` validates a property with another validator and reports its failures under the
parent's path (`Shipping.City`, `Lines[1].Quantity`, `Order.Shipping.City`). Messages, codes and
attempted values are the child's own, so `WithMessage` / `WithErrorCode` cannot follow
`SetValidator` (they throw `InvalidOperationException`). A `null` value is skipped - pair it with
`NotNull()` to require it.
 
```csharp
RuleFor(o => o.Shipping).NotNull().SetValidator(new AddressValidator());
RuleForEach(o => o.Lines).SetValidator(new OrderLineValidator());
 
// Self-referencing (tree) validators pick the child validator lazily:
RuleForEach(n => n.Children!).SetValidator((_, _) => this);
```
 
Cyclic object graphs are safe: a validator that is already validating an instance higher up the call
chain is not re-entered for that same instance, so validation terminates and each failure is reported
once (at the first visit). The child may validate a base type of the property, and nullable reference
properties need no `!`.
 
## Dependency injection
 
`AddTransitioValidation` scans assemblies for concrete `IValidator<T>` implementations that have a
**public parameterless constructor** and registers each as its closed interface (and concrete
type):
 
```csharp
using Transitio.Validation;
 
services.AddTransitioValidation(typeof(CustomerValidator).Assembly);
 
// Resolve and use:
var validator = provider.GetRequiredService<IValidator<Customer>>();
```
 
The default lifetime is `Singleton` (validators are stateless); pass a `ServiceLifetime` to
override it. Validators that need constructor dependencies should be registered manually.
 
## Asynchronous rules: `MustAsync` and `ValidateAsync`
 
A check that needs I/O (a uniqueness lookup, a remote call) is declared with `MustAsync` and run with
`ValidateAsync`:
 
```csharp
public class SignupValidator : AbstractValidator<Signup>
{
    public SignupValidator(IUserStore users)
    {
        RuleFor(s => s.Email)
            .Cascade(CascadeMode.StopOnFirstFailure)
            .NotEmpty()
            .MustAsync(async (email, ct) => !await users.EmailExistsAsync(email!, ct))
            .WithMessage("That e-mail is already registered");
 
        // the overload with the parent instance
        RuleFor(s => s.Handle).MustAsync((s, handle, ct) => users.IsHandleFreeAsync(s.Tenant, handle, ct));
    }
}
 
var result = await validator.ValidateAsync(signup, cancellationToken);
await validator.ValidateAndThrowAsync(signup, cancellationToken);   // throws ValidationException
```
 
- `ValidateAsync` gives the same results as `Validate` for every other rule kind: same failure order, `Cascade`,
  `When`/`Unless`, `RuleForEach` (`Tags[1]`), and `SetValidator` (children are validated with `ValidateAsync`, so
  they may contain async rules too). Rules run one after another, in declaration order, never in parallel, so a
  scoped `DbContext` is safe to use inside a predicate.
- `MustAsync` takes the same `WithMessage`/`WithErrorCode` as `Must`; the default error code is `MustAsync`.
- **Calling the synchronous `Validate` (or `ValidateAndThrow`) on a validator that has an async rule throws an
  `InvalidOperationException`** that names the property, before any rule runs. It never blocks on the task and
  never skips the rule silently. A validator without async rules supports both calls.
  The up-front check covers the validator's own rules. An async rule inside a child validator reached through
  `SetValidator` is only found when that child is actually validated, so the exception is thrown at that point (and not at
  all when the child property is `null`). Use `ValidateAsync` for any validator tree that contains async rules.
- The `CancellationToken` is passed to every `MustAsync` predicate and checked between rules. Cancellation
  surfaces as `OperationCanceledException`; an exception thrown by a predicate propagates unchanged.
- A `null` instance (or a wrong type through the non-generic `IValidator`) throws immediately, not through the task.
- `IValidator` and `IValidator<T>` gained `ValidateAsync` as *default interface methods* that call the synchronous
  `Validate`, so existing hand-written validators and decorators keep compiling. A decorator should override
  `ValidateAsync` too if the inner validator may have async rules (otherwise its default calls the inner sync `Validate`).
  Override both overloads, `ValidateAsync(T, ...)` and `ValidateAsync(object, ...)`: a call through the non-generic
  `IValidator` reaches only the latter. (`IValidator<T>` deliberately does not route the object overload to the typed one:
  a class implementing `IValidator<A>` and `IValidator<B>` would then have no most specific implementation.)
- Conditions (`When`/`Unless`) are synchronous; for a condition that needs I/O use `WhenAsync`/`UnlessAsync` (below).
- Cyclic graphs still terminate, including across `await`s.
  Background work you start from inside a rule and that re-validates the same instance *while the outer call is still
  running* is treated as part of that call (a cycle); once the outer call has finished it is an independent validation.
 
### Asynchronous conditions – `WhenAsync` / `UnlessAsync`
 
A condition that needs I/O (a lookup) can be asynchronous. It works like `When`/`Unless` and, like `MustAsync`, only
runs through `ValidateAsync`.
 
```csharp
RuleFor(i => i.Code).NotEmpty()
    .UnlessAsync(async (i, ct) => await users.ExistsAsync(i.Email, ct));   // known users need no code
 
WhenAsync(async (i, ct) => await accounts.IsActiveAsync(i.AccountId, ct), () =>   // block form, nestable
{
    RuleFor(i => i.Plan).NotEmpty();
    RuleFor(i => i.Seats).GreaterThan(0);
});
```
 
- Overloads with and without a `CancellationToken` exist for the chain and the block forms; the token passed to
  `ValidateAsync` reaches the condition.
- Same meaning as `When`: the condition governs the whole rule chain, is evaluated against the parent instance
  **before the property is read**, and runs once per rule (not per element under `RuleForEach`).
- Sync and async conditions may be mixed. They are evaluated in the order written (block conditions, outermost first,
  then the ones on the rule) and stop at the first one that is `false`, so a cheap `When(...)` written before a
  `WhenAsync(...)` avoids the lookup.
- The synchronous `Validate` throws `InvalidOperationException` naming the property and the async feature (`WhenAsync`, `UnlessAsync` or `MustAsync`); it never blocks
  on the task. An exception thrown by a condition propagates unchanged; cancellation surfaces as
  `OperationCanceledException`.
 
## Not in this version
 
The following are planned for a later release: severity levels, rule sets, and message localization.