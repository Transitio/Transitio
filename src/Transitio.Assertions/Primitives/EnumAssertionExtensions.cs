namespace Transitio.Assertions;
 
/// <summary>
/// <c>Should()</c> for enums. Kept apart from <see cref="AssertionExtensions"/> because the generic
/// comparable-struct overload there has the same signature (the constraints differ); enums do not implement
/// <see cref="IComparable{T}"/>, so only this overload applies to them.
/// </summary>
public static class EnumAssertionExtensions
{
    /// <summary>Begins an assertion chain for an enum value (equality, flags, membership).</summary>
    public static EnumAssertions<TEnum> Should<TEnum>(this TEnum actualValue) where TEnum : struct, Enum => new(actualValue);
 
    /// <summary>Begins an assertion chain for a nullable enum value.</summary>
    public static EnumAssertions<TEnum> Should<TEnum>(this TEnum? actualValue) where TEnum : struct, Enum => new(actualValue);
}