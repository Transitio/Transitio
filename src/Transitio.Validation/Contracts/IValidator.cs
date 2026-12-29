namespace Transitio.Validation;
 
/// <summary>
/// Non-generic validator surface, useful for resolving and invoking validators without
/// knowing the closed type at the call site.
/// </summary>
public interface IValidator
{
    /// <summary>Validates the given instance and returns the result.</summary>
    ValidationResult Validate(object instance);
 
    /// <summary>
    /// Validates the given instance asynchronously. The default implementation runs <see cref="Validate(object)"/>
    /// and returns its result, so validators written against the synchronous interface keep working;
    /// <see cref="AbstractValidator{T}"/> overrides it to run rules declared with <c>MustAsync</c>.
    /// A <c>null</c> or wrongly typed instance throws immediately, not through the returned task.
    /// </summary>
    Task<ValidationResult> ValidateAsync(object instance, CancellationToken cancellationToken = default)
        => Task.FromResult(Validate(instance));
}
 
/// <summary>
/// Validates instances of <typeparamref name="T"/>.
/// </summary>
public interface IValidator<in T> : IValidator
{
    /// <summary>Validates the given instance and returns the result.</summary>
    ValidationResult Validate(T instance);
 
    /// <summary>
    /// Validates the given instance asynchronously. The default implementation runs <see cref="Validate(T)"/>
    /// and returns its result; <see cref="AbstractValidator{T}"/> overrides it to run rules declared with <c>MustAsync</c>.
    /// </summary>
    Task<ValidationResult> ValidateAsync(T instance, CancellationToken cancellationToken = default)
        => Task.FromResult(Validate(instance));
}
 