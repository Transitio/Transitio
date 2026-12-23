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
    private readonly List<Func<T, bool>> _activeConditions = new();
 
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
    public ValidationResult Validate(T instance)
    {
        if (instance == null)
            throw new ArgumentNullException(nameof(instance));
 
        // Cyclic graph (a -> b -> a) reached through SetValidator: this validator is already validating
        // this very instance higher up the call chain, whose failures are reported there, so stop here.
        if (!ValidationCycleGuard.TryEnter(this, instance))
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
            ValidationCycleGuard.Exit(this, instance);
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
 
    /// <summary>Validates and throws a <see cref="ValidationException"/> if invalid.</summary>
    public void ValidateAndThrow(T instance)
    {
        var result = Validate(instance);
        if (!result.IsValid)
            throw new ValidationException(result);
    }
}