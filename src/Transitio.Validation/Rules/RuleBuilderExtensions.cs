namespace Transitio.Validation;
 
/// <summary>
/// Conditional execution (<c>When</c>/<c>Unless</c>) and child-validator composition
/// (<c>SetValidator</c>) for rule chains.
/// </summary>
public static class RuleBuilderExtensions
{
    /// <summary>
    /// Runs the whole rule (every validator in the chain, wherever <c>When</c> appears) only when
    /// <paramref name="condition"/> returns <c>true</c> for the instance being validated. The condition is
    /// evaluated before the property is read, so it can guard against a <c>null</c> parent
    /// (<c>RuleFor(x =&gt; x.Address.City).NotEmpty().When(x =&gt; x.Address != null)</c>).
    /// Several conditions on one rule must all hold.
    /// </summary>
    public static IRuleBuilder<T, TProperty> When<T, TProperty>(
        this IRuleBuilder<T, TProperty> builder, Func<T, bool> condition)
    {
        if (builder == null) throw new ArgumentNullException(nameof(builder));
        if (condition == null) throw new ArgumentNullException(nameof(condition));
        return ((RuleBuilder<T, TProperty>)builder).AddCondition(condition);
    }
 
    /// <summary>The inverse of <see cref="When{T,TProperty}"/>: the rule runs only when the condition is <c>false</c>.</summary>
    public static IRuleBuilder<T, TProperty> Unless<T, TProperty>(
        this IRuleBuilder<T, TProperty> builder, Func<T, bool> condition)
    {
        if (condition == null) throw new ArgumentNullException(nameof(condition));
        return builder.When(instance => !condition(instance));
    }
 
    /// <summary>
    /// Like <see cref="When{T,TProperty}"/>, with an asynchronous condition (for example a lookup). Only runs through
    /// <c>ValidateAsync</c>: the synchronous <c>Validate</c> throws <see cref="InvalidOperationException"/> naming the
    /// property. Conditions on one rule are evaluated in the order written and stop at the first one that is
    /// <c>false</c>. The token passed to <c>ValidateAsync</c> reaches the condition.
    /// </summary>
    public static IRuleBuilder<T, TProperty> WhenAsync<T, TProperty>(
        this IRuleBuilder<T, TProperty> builder, Func<T, CancellationToken, Task<bool>> condition)
    {
        if (builder == null) throw new ArgumentNullException(nameof(builder));
        if (condition == null) throw new ArgumentNullException(nameof(condition));
        return ((RuleBuilder<T, TProperty>)builder).AddAsyncCondition(condition);
    }
 
    /// <summary><see cref="WhenAsync{T,TProperty}(IRuleBuilder{T,TProperty},Func{T,CancellationToken,Task{bool}})"/> without a cancellation token.</summary>
    public static IRuleBuilder<T, TProperty> WhenAsync<T, TProperty>(
        this IRuleBuilder<T, TProperty> builder, Func<T, Task<bool>> condition)
    {
        if (condition == null) throw new ArgumentNullException(nameof(condition));
        return builder.WhenAsync((instance, _) => condition(instance));
    }
 
    /// <summary>The inverse of <see cref="WhenAsync{T,TProperty}(IRuleBuilder{T,TProperty},Func{T,CancellationToken,Task{bool}})"/>: the rule runs only when the condition is <c>false</c>.</summary>
    public static IRuleBuilder<T, TProperty> UnlessAsync<T, TProperty>(
        this IRuleBuilder<T, TProperty> builder, Func<T, CancellationToken, Task<bool>> condition)
    {
        if (condition == null) throw new ArgumentNullException(nameof(condition));
        if (builder == null) throw new ArgumentNullException(nameof(builder));
        return ((RuleBuilder<T, TProperty>)builder).AddAsyncCondition(RuleCondition<T>.Negate(condition), "UnlessAsync");
    }
 
    /// <summary><see cref="UnlessAsync{T,TProperty}(IRuleBuilder{T,TProperty},Func{T,CancellationToken,Task{bool}})"/> without a cancellation token.</summary>
    public static IRuleBuilder<T, TProperty> UnlessAsync<T, TProperty>(
        this IRuleBuilder<T, TProperty> builder, Func<T, Task<bool>> condition)
    {
        if (condition == null) throw new ArgumentNullException(nameof(condition));
        return builder.UnlessAsync((instance, _) => condition(instance));
    }
 
    /// <summary>
    /// Validates the property with another validator. Its failures are reported with the property name
    /// prefixed (<c>Address.City</c>, or <c>Lines[0].Quantity</c> under <c>RuleForEach</c>); messages and
    /// codes are kept as the child produced them, so <c>WithMessage</c>/<c>WithErrorCode</c> cannot follow
    /// this call. A <c>null</c> value is skipped (pair with <c>NotNull</c> to require it). The child may
    /// validate a base type of the property, and nullable reference properties need no <c>!</c>.
    /// If the object graph is cyclic, a validator already validating an instance higher up the call
    /// chain is not re-entered for that same instance, so validation terminates.
    /// </summary>
    public static IRuleBuilder<T, TProperty> SetValidator<T, TProperty, TChild>(
        this IRuleBuilder<T, TProperty> builder, IValidator<TChild> validator)
        where TProperty : TChild?
    {
        if (validator == null) throw new ArgumentNullException(nameof(validator));
        return builder.SetValidator<T, TProperty, TChild>((_, _) => validator);
    }
 
    /// <summary>
    /// Like <c>SetValidator(validator)</c>, but the child validator is chosen per validation from the
    /// parent instance and the property value (useful for self-referencing validators, which can't pass
    /// <c>this</c> before construction completes).
    /// </summary>
    public static IRuleBuilder<T, TProperty> SetValidator<T, TProperty, TChild>(
        this IRuleBuilder<T, TProperty> builder, Func<T, TProperty, IValidator<TChild>> validatorFactory)
        where TProperty : TChild?
    {
        if (builder == null) throw new ArgumentNullException(nameof(builder));
        if (validatorFactory == null) throw new ArgumentNullException(nameof(validatorFactory));
        return ((RuleBuilder<T, TProperty>)builder).AddChildValidator(
            (parent, value) => validatorFactory(parent, value),
            (parent, value, cancellationToken) =>
            {
                // A null child is reported (with the property name) by the rule itself.
                var child = validatorFactory(parent, value);
                return child?.ValidateAsync(value!, cancellationToken);
            });
    }
}