using System.Linq.Expressions;
 
namespace Transitio.Validation;
 
/// <summary>A <c>When</c>/<c>Unless</c> condition: synchronous, or asynchronous (<c>WhenAsync</c>/<c>UnlessAsync</c>).</summary>
internal sealed class RuleCondition<T>
{
    public Func<T, bool>? Sync { get; init; }
    public Func<T, CancellationToken, Task<bool>>? Async { get; init; }
 
    /// <summary>The method the user wrote (<c>WhenAsync</c> or <c>UnlessAsync</c>), for error messages.</summary>
    public string? AsyncName { get; init; }
 
    public static RuleCondition<T> FromSync(Func<T, bool> condition) => new() { Sync = condition };
 
    public static RuleCondition<T> FromAsync(Func<T, CancellationToken, Task<bool>> condition, string name = "WhenAsync")
        => new() { Async = condition, AsyncName = name };
 
    /// <summary>The inverse of an asynchronous condition. A null task is passed on so it is reported like any other.</summary>
    public static Func<T, CancellationToken, Task<bool>> Negate(Func<T, CancellationToken, Task<bool>> condition)
        => (instance, ct) =>
        {
            var task = condition(instance, ct);
            return task == null ? null! : Invert(task);
        };
 
    private static async Task<bool> Invert(Task<bool> task) => !await task.ConfigureAwait(false);
}
 
/// <summary>A single configured validator attached to a property.</summary>
internal sealed class RuleComponent<T, TProperty>
{
    /// <summary>The value check. <c>null</c> for a child-validator or async component.</summary>
    public Func<T, TProperty, bool>? Predicate { get; init; }
 
    /// <summary>The asynchronous value check (<c>MustAsync</c>). Only runs through <c>ValidateAsync</c>.</summary>
    public Func<T, TProperty, CancellationToken, Task<bool>>? AsyncPredicate { get; init; }
 
    /// <summary>
    /// When set, this component delegates to another validator (<c>SetValidator</c>) and reports that
    /// validator's failures, with property names prefixed by the parent's.
    /// </summary>
    public Func<T, TProperty, IValidator>? ChildValidator { get; init; }
 
    /// <summary>
    /// The asynchronous counterpart of <see cref="ChildValidator"/>, typed against the child's own
    /// <c>ValidateAsync(TChild)</c>, so a decorator that overrides only the typed overload is still run asynchronously.
    /// </summary>
    public Func<T, TProperty, CancellationToken, Task<ValidationResult>?>? ChildValidatorAsync { get; init; }
 
    /// <summary>
    /// Builds the failure message from (propertyName, value). Mutable so
    /// <c>WithMessage</c> can replace it.
    /// </summary>
    public Func<string, TProperty, string> MessageFactory { get; set; } = (name, _) => $"'{name}' is invalid.";
 
    public string? ErrorCode { get; set; }
}
 
/// <summary>Non-generic view so <see cref="AbstractValidator{T}"/> can run rules uniformly.</summary>
internal interface IPropertyRule<in T>
{
    IEnumerable<ValidationFailure> Validate(T instance);
 
    /// <summary>The property name when this rule has an asynchronous component (so it needs <c>ValidateAsync</c>), otherwise <c>null</c>.</summary>
    string? AsyncPropertyName { get; }
 
    /// <summary>What makes the rule asynchronous (<c>MustAsync</c> or <c>WhenAsync</c>), for the error message; <c>null</c> when it is not.</summary>
    string? AsyncFeature { get; }
 
    ValueTask ValidateAsync(T instance, List<ValidationFailure> failures, CancellationToken cancellationToken);
}
 
internal sealed class PropertyRule<T, TProperty> : IPropertyRule<T>
{
    // Exactly one of these is set: a RuleFor rule validates one value, a RuleForEach rule validates each element.
    private readonly Func<T, TProperty>? _accessor;
    private readonly Func<T, IEnumerable<TProperty>?>? _collectionAccessor;
 
    public PropertyRule(Expression<Func<T, TProperty>> expression)
    {
        PropertyName = ExpressionHelper.GetMemberName(expression);
        _accessor = expression.Compile();
    }
 
    private PropertyRule(string propertyName, Func<T, IEnumerable<TProperty>?> collectionAccessor)
    {
        PropertyName = propertyName;
        _collectionAccessor = collectionAccessor;
    }
 
    /// <summary>Creates a rule that validates every element of the collection the expression selects.</summary>
    public static PropertyRule<T, TProperty> ForEach(Expression<Func<T, IEnumerable<TProperty>>> expression)
        => new(ExpressionHelper.GetMemberName(expression), expression.Compile());
 
    public string PropertyName { get; }
 
    public string? AsyncFeature =>
        Components.Exists(c => c.AsyncPredicate != null) ? "MustAsync"
        : Conditions.Find(c => c.Async != null)?.AsyncName;
 
    public string? AsyncPropertyName => AsyncFeature != null ? PropertyName : null;
 
    public List<RuleComponent<T, TProperty>> Components { get; } = new();
 
    /// <summary>
    /// Conditions (<c>When</c>/<c>Unless</c>) that must all hold, evaluated against the parent
    /// instance before the property is even read, for the rule to run at all.
    /// </summary>
    public List<RuleCondition<T>> Conditions { get; } = new();
 
    /// <summary>Cascade behavior for this property's validators. Checked per-component, so it applies wherever <c>.Cascade(...)</c> appears in the chain.</summary>
    public CascadeMode Mode { get; set; } = CascadeMode.Continue;
 
    public IEnumerable<ValidationFailure> Validate(T instance)
    {
        foreach (var condition in Conditions)
        {
            if (condition.Async != null)
                throw new InvalidOperationException($"The rule for '{PropertyName}' is asynchronous ({condition.AsyncName}); call ValidateAsync instead.");
 
            if (!condition.Sync!(instance))
                yield break;
        }
 
        if (_accessor != null)
        {
            foreach (var failure in ValidateValue(instance, PropertyName, PropertyName, _accessor(instance)))
                yield return failure;
            yield break;
        }
 
        var items = _collectionAccessor!(instance);
        if (items == null)
            yield break;
 
        var index = 0;
        foreach (var item in items)
        {
            foreach (var failure in ValidateValue(instance, $"{PropertyName}[{index}]", PropertyName, item))
                yield return failure;
            index++;
        }
    }
 
    /// <param name="name">The failure's property name (includes the element index under <c>RuleForEach</c>).</param>
    /// <param name="displayName">The name used inside messages: the property itself, without an index.</param>
    private IEnumerable<ValidationFailure> ValidateValue(T instance, string name, string displayName, TProperty value)
    {
        foreach (var component in Components)
        {
            if (component.ChildValidator != null)
            {
                // A null child is not this rule's concern (pair with NotNull to require it).
                if (value is null)
                    continue;
 
                var child = component.ChildValidator(instance, value)
                    ?? throw new InvalidOperationException(
                        $"The validator supplied to SetValidator for '{name}' was null.");
 
                var failed = false;
                foreach (var failure in child.Validate(value).Errors)
                {
                    failed = true;
                    yield return new ValidationFailure(
                        failure.PropertyName.Length == 0 ? name : $"{name}.{failure.PropertyName}",
                        failure.ErrorMessage,
                        failure.AttemptedValue,
                        failure.ErrorCode);
                }
 
                if (failed && Mode == CascadeMode.StopOnFirstFailure)
                    yield break;
                continue;
            }
 
            if (component.AsyncPredicate != null)
                throw new InvalidOperationException($"The rule for '{PropertyName}' is asynchronous (MustAsync); call ValidateAsync instead.");
 
            if (!component.Predicate!(instance, value))
            {
                yield return new ValidationFailure(
                    name,
                    component.MessageFactory(displayName, value),
                    value,
                    component.ErrorCode);
 
                if (Mode == CascadeMode.StopOnFirstFailure)
                    yield break;
            }
        }
    }
 
    public async ValueTask ValidateAsync(T instance, List<ValidationFailure> failures, CancellationToken cancellationToken)
    {
        foreach (var condition in Conditions)
        {
            bool holds;
            if (condition.Sync != null)
            {
                holds = condition.Sync(instance);
            }
            else
            {
                var task = condition.Async!(instance, cancellationToken)
                    ?? throw new InvalidOperationException(
                        $"The asynchronous condition ({condition.AsyncName}) for '{PropertyName}' returned a null task.");
                holds = await task.ConfigureAwait(false);
            }
 
            if (!holds)
                return;
        }
 
        if (_accessor != null)
        {
            await ValidateValueAsync(instance, PropertyName, PropertyName, _accessor(instance), failures, cancellationToken).ConfigureAwait(false);
            return;
        }
 
        var items = _collectionAccessor!(instance);
        if (items == null)
            return;
 
        var index = 0;
        foreach (var item in items)
        {
            await ValidateValueAsync(instance, $"{PropertyName}[{index}]", PropertyName, item, failures, cancellationToken).ConfigureAwait(false);
            index++;
        }
    }
 
    // Mirrors ValidateValue (same order, same cascade handling); the parity tests keep the two in step.
    private async ValueTask ValidateValueAsync(
        T instance, string name, string displayName, TProperty value, List<ValidationFailure> failures, CancellationToken cancellationToken)
    {
        foreach (var component in Components)
        {
            cancellationToken.ThrowIfCancellationRequested();
 
            if (component.ChildValidator != null)
            {
                if (value is null)
                    continue;
 
                ValidationResult result;
                if (component.ChildValidatorAsync != null)
                {
                    var pending = component.ChildValidatorAsync(instance, value, cancellationToken)
                        ?? throw new InvalidOperationException(
                            $"The validator supplied to SetValidator for '{name}' was null.");
                    result = await pending.ConfigureAwait(false);
                }
                else
                {
                    var child = component.ChildValidator(instance, value)
                        ?? throw new InvalidOperationException(
                            $"The validator supplied to SetValidator for '{name}' was null.");
 
                    result = await child.ValidateAsync(value, cancellationToken).ConfigureAwait(false);
                }
 
                foreach (var failure in result.Errors)
                {
                    failures.Add(new ValidationFailure(
                        failure.PropertyName.Length == 0 ? name : $"{name}.{failure.PropertyName}",
                        failure.ErrorMessage,
                        failure.AttemptedValue,
                        failure.ErrorCode));
                }
 
                if (result.Errors.Count > 0 && Mode == CascadeMode.StopOnFirstFailure)
                    return;
                continue;
            }
 
            bool passed;
            if (component.AsyncPredicate != null)
            {
                var task = component.AsyncPredicate(instance, value, cancellationToken)
                    ?? throw new InvalidOperationException(
                        $"The asynchronous predicate for '{PropertyName}' returned a null task.");
                passed = await task.ConfigureAwait(false);
            }
            else
            {
                passed = component.Predicate!(instance, value);
            }
 
            if (!passed)
            {
                failures.Add(new ValidationFailure(
                    name,
                    component.MessageFactory(displayName, value),
                    value,
                    component.ErrorCode));
 
                if (Mode == CascadeMode.StopOnFirstFailure)
                    return;
            }
        }
    }
}
 