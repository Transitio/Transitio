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
 
## Not in this version
 
The following are planned for a later release: asynchronous validators, severity levels, rule sets,
and message localization.