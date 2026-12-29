using System.Linq.Expressions;
 
namespace Transitio.Validation;
 
/// <summary>
/// Base class for type validators. Derive from it and declare rules in the constructor with
/// <see cref="RuleFor{TProperty}"/>:
/// <code>
/// public class CustomerValidator : AbstractValidator&lt;Customer&gt;
/// {
///     public CustomerValidator()
///     {
///         RuleFor(c => c.Name).NotEmpty().MaximumLength(50);
///         RuleFor(c => c.Age).GreaterThanOrEqual(0);
///     }
/// }
/// </code>
/// By default, every validator on a property runs on each <see cref="Validate(T)"/> call
/// (<see cref="CascadeMode.Continue"/>), so every failure is reported at once. Call
/// <c>.Cascade(CascadeMode.StopOnFirstFailure)</c> on a rule to stop at its first failure instead.
/// </summary>
public abstract class AbstractValidator<T> : IValidator<T>
{
    private readonly List<IPropertyRule<T>> _rules = new();
    private readonly List<RuleCondition<T>> _activeConditions = new();
 
    /// <summary>Begins a rule chain for the property selected by <paramref name="expression"/>.</summary>
    protected IRuleBuilder<T, TProperty> RuleFor<TProperty>(Expression<Func<T, TProperty>> expression)
    {
        if (expression == null)
            throw new ArgumentNullException(nameof(expression));
 
        return Register(new PropertyRule<T, TProperty>(expression));
    }
 
    /// <summary>
    /// Begins a rule chain applied to <b>each element</b> of the collection selected by
    /// <paramref name="expression"/>. Failures are reported under <c>Items[0]</c>, <c>Items[1]</c>, ...
    /// A <c>null</c> collection produces no failures (add a <c>RuleFor(...).NotNull()</c> to require it).
    /// </summary>
    protected IRuleBuilder<T, TElement> RuleForEach<TElement>(Expression<Func<T, IEnumerable<TElement>>> expression)
    {
        if (expression == null)
            throw new ArgumentNullException(nameof(expression));
 
        return Register(PropertyRule<T, TElement>.ForEach(expression));
    }
 
    /// <summary>
    /// Declares rules that only run when <paramref name="condition"/> is <c>true</c> for the instance
    /// being validated. Blocks may be nested; a rule inside several blocks runs only when all conditions hold.
    /// </summary>
    protected void When(Func<T, bool> condition, Action rules)
    {
        if (condition == null) throw new ArgumentNullException(nameof(condition));
        if (rules == null) throw new ArgumentNullException(nameof(rules));
 
        WithCondition(RuleCondition<T>.FromSync(condition), rules);
    }
 
    /// <summary>
    /// Like <see cref="When"/>, with an asynchronous condition. The rules inside only run through
    /// <c>ValidateAsync</c> (the synchronous <c>Validate</c> throws <see cref="InvalidOperationException"/> naming the
    /// first affected property). Block conditions are evaluated before any condition written on the rule itself.
    /// </summary>
    protected void WhenAsync(Func<T, CancellationToken, Task<bool>> condition, Action rules)
    {
        if (condition == null) throw new ArgumentNullException(nameof(condition));
        if (rules == null) throw new ArgumentNullException(nameof(rules));
 
        WithCondition(RuleCondition<T>.FromAsync(condition), rules);
    }
 
    /// <summary><see cref="WhenAsync(Func{T,CancellationToken,Task{bool}},Action)"/> without a cancellation token.</summary>
    protected void WhenAsync(Func<T, Task<bool>> condition, Action rules)
    {
        if (condition == null) throw new ArgumentNullException(nameof(condition));
        WhenAsync((instance, _) => condition(instance), rules);
    }
 
    /// <summary>The inverse of <see cref="WhenAsync(Func{T,CancellationToken,Task{bool}},Action)"/>: the rules run only when the condition is <c>false</c>.</summary>
    protected void UnlessAsync(Func<T, CancellationToken, Task<bool>> condition, Action rules)
    {
        if (condition == null) throw new ArgumentNullException(nameof(condition));
        if (rules == null) throw new ArgumentNullException(nameof(rules));
        WithCondition(RuleCondition<T>.FromAsync(RuleCondition<T>.Negate(condition), "UnlessAsync"), rules);
    }
 
    /// <summary><see cref="UnlessAsync(Func{T,CancellationToken,Task{bool}},Action)"/> without a cancellation token.</summary>
    protected void UnlessAsync(Func<T, Task<bool>> condition, Action rules)
    {
        if (condition == null) throw new ArgumentNullException(nameof(condition));
        UnlessAsync((instance, _) => condition(instance), rules);
    }
 
    private void WithCondition(RuleCondition<T> condition, Action rules)
    {
        _activeConditions.Add(condition);
        try { rules(); }
        finally { _activeConditions.RemoveAt(_activeConditions.Count - 1); }
    }
 
    /// <summary>The inverse of <see cref="When"/>: the rules run only when <paramref name="condition"/> is <c>false</c>.</summary>
    protected void Unless(Func<T, bool> condition, Action rules)
    {
        if (condition == null) throw new ArgumentNullException(nameof(condition));
        When(instance => !condition(instance), rules);
    }
 
    private IRuleBuilder<T, TProperty> Register<TProperty>(PropertyRule<T, TProperty> rule)
    {
        rule.Conditions.AddRange(_activeConditions);
        _rules.Add(rule);
        return new RuleBuilder<T, TProperty>(rule);
    }
 
    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">A rule uses <c>MustAsync</c>: call <see cref="ValidateAsync(T, CancellationToken)"/>.</exception>
    public ValidationResult Validate(T instance)
    {
        if (instance == null)
            throw new ArgumentNullException(nameof(instance));
 
        // Fail before running anything: a sync call must never block on (or silently skip) an async rule.
        foreach (var rule in _rules)
        {
            if (rule.AsyncPropertyName is { } asyncProperty)
                throw new InvalidOperationException(
                    $"The rule for '{asyncProperty}' is asynchronous ({rule.AsyncFeature}); call ValidateAsync instead of Validate.");
        }
 
        // Cyclic graph (a -> b -> a) reached through SetValidator: this validator is already validating
        // this very instance higher up the call chain, whose failures are reported there, so stop here.
        var token = ValidationCycleGuard.TryEnter(this, instance);
        if (token == null)
            return new ValidationResult();
 
        try
        {
            var failures = new List<ValidationFailure>();
            foreach (var rule in _rules)
                failures.AddRange(rule.Validate(instance));
 
            return new ValidationResult(failures);
        }
        finally
        {
            ValidationCycleGuard.Exit(token);
        }
    }
 
    /// <summary>
    /// Validates asynchronously: runs every rule, including those declared with <c>MustAsync</c>, one after
    /// another in declaration order, with the same results, cascade, <c>When</c>/<c>Unless</c> and
    /// <c>SetValidator</c> behavior as <see cref="Validate(T)"/>. A <c>null</c> instance throws immediately.
    /// Cancellation surfaces as <see cref="OperationCanceledException"/>, not as a validation failure.
    /// </summary>
    public Task<ValidationResult> ValidateAsync(T instance, CancellationToken cancellationToken = default)
    {
        if (instance == null)
            throw new ArgumentNullException(nameof(instance));
 
        return ValidateCoreAsync(instance, cancellationToken);
    }
 
    private async Task<ValidationResult> ValidateCoreAsync(T instance, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
 
        var token = ValidationCycleGuard.TryEnter(this, instance!);
        if (token == null)
            return new ValidationResult();
 
        try
        {
            var failures = new List<ValidationFailure>();
            foreach (var rule in _rules)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await rule.ValidateAsync(instance, failures, cancellationToken).ConfigureAwait(false);
            }
 
            return new ValidationResult(failures);
        }
        finally
        {
            ValidationCycleGuard.Exit(token);
        }
    }
 
    ValidationResult IValidator.Validate(object instance)
    {
        if (instance == null)
            throw new ArgumentNullException(nameof(instance));
 
        if (instance is not T typed)
            throw new ArgumentException(
                $"Expected an instance of '{typeof(T)}' but received '{instance.GetType()}'.",
                nameof(instance));
 
        return Validate(typed);
    }
 
    Task<ValidationResult> IValidator.ValidateAsync(object instance, CancellationToken cancellationToken)
    {
        if (instance == null)
            throw new ArgumentNullException(nameof(instance));
 
        if (instance is not T typed)
            throw new ArgumentException(
                $"Expected an instance of '{typeof(T)}' but received '{instance.GetType()}'.",
                nameof(instance));
 
        return ValidateAsync(typed, cancellationToken);
    }
 
    /// <summary>Validates and throws a <see cref="ValidationException"/> if invalid.</summary>
    public void ValidateAndThrow(T instance)
    {
        var result = Validate(instance);
        if (!result.IsValid)
            throw new ValidationException(result);
    }
 
    /// <summary>Validates asynchronously and throws a <see cref="ValidationException"/> if invalid.</summary>
    public Task ValidateAndThrowAsync(T instance, CancellationToken cancellationToken = default)
    {
        if (instance == null)
            throw new ArgumentNullException(nameof(instance));
 
        return ValidateAndThrowCoreAsync(instance, cancellationToken);
    }
 
    private async Task ValidateAndThrowCoreAsync(T instance, CancellationToken cancellationToken)
    {
        var result = await ValidateCoreAsync(instance, cancellationToken).ConfigureAwait(false);
        if (!result.IsValid)
            throw new ValidationException(result);
    }
}