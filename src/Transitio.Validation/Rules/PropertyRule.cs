using System.Linq.Expressions;
 
namespace Transitio.Validation;
 
/// <summary>A single configured validator attached to a property.</summary>
internal sealed class RuleComponent<T, TProperty>
{
    /// <summary>The value check. <c>null</c> for a child-validator component (see <see cref="ChildValidator"/>).</summary>
    public Func<T, TProperty, bool>? Predicate { get; init; }
 
    /// <summary>
    /// When set, this component delegates to another validator (<c>SetValidator</c>) and reports that
    /// validator's failures, with property names prefixed by the parent's.
    /// </summary>
    public Func<T, TProperty, IValidator>? ChildValidator { get; init; }
 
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
 
    public List<RuleComponent<T, TProperty>> Components { get; } = new();
 
    /// <summary>
    /// Conditions (<c>When</c>/<c>Unless</c>) that must all hold, evaluated against the parent
    /// instance before the property is even read, for the rule to run at all.
    /// </summary>
    public List<Func<T, bool>> Conditions { get; } = new();
 
    /// <summary>Cascade behavior for this property's validators. Checked per-component, so it applies wherever <c>.Cascade(...)</c> appears in the chain.</summary>
    public CascadeMode Mode { get; set; } = CascadeMode.Continue;
 
    public IEnumerable<ValidationFailure> Validate(T instance)
    {
        foreach (var condition in Conditions)
        {
            if (!condition(instance))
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
}