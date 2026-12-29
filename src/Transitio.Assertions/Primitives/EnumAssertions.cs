namespace Transitio.Assertions;
 
/// <summary>
/// Assertions for enum values, including flag checks. The common object assertions
/// (<c>BeNull</c>, <c>BeOfType</c>, <c>Match</c>, ...) are available here too.
/// <code>
/// order.Status.Should().Be(OrderStatus.Paid).And.BeDefined();
/// permissions.Should().HaveFlag(Permissions.Read);
/// </code>
/// </summary>
/// <typeparam name="TEnum">The enum type.</typeparam>
public sealed class EnumAssertions<TEnum> : AssertionsBase<TEnum?, EnumAssertions<TEnum>>
    where TEnum : struct, Enum
{
    /// <summary>Creates the assertion for <paramref name="subject"/>.</summary>
    public EnumAssertions(TEnum? subject)
        : base(subject)
    {
    }
 
    /// <summary>Asserts the value equals <paramref name="expected"/> (<c>null</c> asserts a missing value).</summary>
    public AndConstraint<EnumAssertions<TEnum>> Be(TEnum? expected, string because = "", params object[] becauseArgs)
    {
        Guard(Nullable.Equals(Subject, expected),
            $"Expected value to be {Formatter.Format(expected)}{Reason(because, becauseArgs)}, but found {Formatter.Format(Subject)}.");
        return Continue;
    }
 
    /// <summary>Asserts the value equals <paramref name="expected"/>, an enum value passed as <see cref="object"/> (compared with <c>Equals</c>).</summary>
    public AndConstraint<EnumAssertions<TEnum>> Be(object? expected, string because = "", params object[] becauseArgs)
    {
        Guard(Equals(Subject, expected),
            $"Expected value to be {Formatter.Format(expected)}{Reason(because, becauseArgs)}, but found {Formatter.Format(Subject)}.");
        return Continue;
    }
 
    /// <summary>Asserts the value does not equal <paramref name="unexpected"/>, passed as <see cref="object"/>.</summary>
    public AndConstraint<EnumAssertions<TEnum>> NotBe(object? unexpected, string because = "", params object[] becauseArgs)
    {
        Guard(!Equals(Subject, unexpected),
            $"Expected value not to be {Formatter.Format(unexpected)}{Reason(because, becauseArgs)}, but it was.");
        return Continue;
    }
 
    /// <summary>Asserts the value does not equal <paramref name="unexpected"/>.</summary>
    public AndConstraint<EnumAssertions<TEnum>> NotBe(TEnum? unexpected, string because = "", params object[] becauseArgs)
    {
        Guard(!Nullable.Equals(Subject, unexpected),
            $"Expected value not to be {Formatter.Format(unexpected)}{Reason(because, becauseArgs)}, but it was.");
        return Continue;
    }
 
    /// <summary>Asserts the value equals one of <paramref name="validValues"/>.</summary>
    public AndConstraint<EnumAssertions<TEnum>> BeOneOf(params TEnum[] validValues)
    {
        if (validValues == null)
            throw new ArgumentNullException(nameof(validValues));
 
        return BeOneOf((IEnumerable<TEnum>)validValues);
    }
 
    /// <summary>Asserts the value equals one of <paramref name="validValues"/>.</summary>
    public AndConstraint<EnumAssertions<TEnum>> BeOneOf(IEnumerable<TEnum> validValues, string because = "", params object[] becauseArgs)
    {
        if (validValues == null)
            throw new ArgumentNullException(nameof(validValues));
 
        var list = validValues.ToList();
        Guard(Subject.HasValue && list.Contains(Subject.Value),
            $"Expected value to be one of {Formatter.Format(list)}{Reason(because, becauseArgs)}, but found {Formatter.Format(Subject)}.");
        return Continue;
    }
 
    /// <summary>Asserts the value is one of the enum's declared members (a flags combination that is not declared is not "defined").</summary>
    public AndConstraint<EnumAssertions<TEnum>> BeDefined(string because = "", params object[] becauseArgs)
    {
        Guard(Subject.HasValue && Enum.IsDefined(typeof(TEnum), Subject.Value),
            $"Expected value to be a defined {Formatter.Format(typeof(TEnum))} member{Reason(because, becauseArgs)}, but found {Formatter.Format(Subject)}.");
        return Continue;
    }
 
    /// <summary>Asserts the value has every bit of <paramref name="expectedFlag"/> set.</summary>
    public AndConstraint<EnumAssertions<TEnum>> HaveFlag(TEnum expectedFlag, string because = "", params object[] becauseArgs)
    {
        Guard(Subject.HasValue && Subject.Value.HasFlag(expectedFlag),
            $"Expected value to have flag {Formatter.Format(expectedFlag)}{Reason(because, becauseArgs)}, but found {Formatter.Format(Subject)}.");
        return Continue;
    }
 
    /// <summary>Asserts the value does not have all the bits of <paramref name="unexpectedFlag"/> set.</summary>
    public AndConstraint<EnumAssertions<TEnum>> NotHaveFlag(TEnum unexpectedFlag, string because = "", params object[] becauseArgs)
    {
        Guard(!Subject.HasValue || !Subject.Value.HasFlag(unexpectedFlag),
            $"Expected value not to have flag {Formatter.Format(unexpectedFlag)}{Reason(because, becauseArgs)}, but found {Formatter.Format(Subject)}.");
        return Continue;
    }
 
    /// <summary>Asserts the value is <c>null</c> (only possible for a nullable enum).</summary>
    public AndConstraint<EnumAssertions<TEnum>> BeNull(string because = "", params object[] becauseArgs)
    {
        Guard(!Subject.HasValue,
            $"Expected value to be <null>{Reason(because, becauseArgs)}, but found {Formatter.Format(Subject)}.");
        return Continue;
    }
 
    /// <summary>Asserts the value is not <c>null</c>.</summary>
    public AndConstraint<EnumAssertions<TEnum>> NotBeNull(string because = "", params object[] becauseArgs)
    {
        Guard(Subject.HasValue,
            $"Expected value not to be <null>{Reason(because, becauseArgs)}, but it was.");
        return Continue;
    }
 
    /// <summary>Asserts the value is of type <typeparamref name="TExpected"/> (the enum type itself).</summary>
    public AndConstraint<EnumAssertions<TEnum>> BeOfType<TExpected>(string because = "", params object[] becauseArgs)
        => BeOfType(typeof(TExpected), because, becauseArgs);
 
    /// <summary>Asserts the value is of exactly <paramref name="expectedType"/>.</summary>
    public AndConstraint<EnumAssertions<TEnum>> BeOfType(Type expectedType, string because = "", params object[] becauseArgs)
    {
        if (expectedType == null)
            throw new ArgumentNullException(nameof(expectedType));
 
        Guard(Subject.HasValue && typeof(TEnum) == expectedType,
            $"Expected value to be of type {Formatter.Format(expectedType)}{Reason(because, becauseArgs)}, but found {Formatter.Format(Subject.HasValue ? typeof(TEnum) : null)}.");
        return Continue;
    }
 
    /// <summary>Asserts the value is not of type <typeparamref name="TUnexpected"/>.</summary>
    public AndConstraint<EnumAssertions<TEnum>> NotBeOfType<TUnexpected>(string because = "", params object[] becauseArgs)
    {
        Guard(!Subject.HasValue || typeof(TEnum) != typeof(TUnexpected),
            $"Expected value not to be of type {Formatter.Format(typeof(TUnexpected))}{Reason(because, becauseArgs)}, but it was.");
        return Continue;
    }
 
    /// <summary>Asserts the value can be assigned to a variable of type <typeparamref name="TExpected"/> (the enum type, <see cref="Enum"/>, <see cref="ValueType"/> or <see cref="object"/>).</summary>
    public AndConstraint<EnumAssertions<TEnum>> BeAssignableTo<TExpected>(string because = "", params object[] becauseArgs)
    {
        Guard(Subject.HasValue && Subject.Value is TExpected,
            $"Expected value to be assignable to {Formatter.Format(typeof(TExpected))}{Reason(because, becauseArgs)}, but found {Formatter.Format(Subject.HasValue ? typeof(TEnum) : null)}.");
        return Continue;
    }
 
    /// <summary>Asserts the value satisfies <paramref name="predicate"/>. A null value fails.</summary>
    public AndConstraint<EnumAssertions<TEnum>> Match(Func<TEnum, bool> predicate, string because = "", params object[] becauseArgs)
    {
        if (predicate == null)
            throw new ArgumentNullException(nameof(predicate));
 
        Guard(Subject.HasValue && predicate(Subject.Value),
            $"Expected {Formatter.Format(Subject)} to match the predicate{Reason(because, becauseArgs)}, but it did not.");
        return Continue;
    }
}