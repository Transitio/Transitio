namespace Transitio.Assertions;
 
/// <summary>
/// Assertions for any object or value, covering equality, nullability, reference identity and type.
/// <code>
/// customer.Should().NotBeNull();
/// result.Should().Be(expected).And.BeOfType&lt;Order&gt;();
/// </code>
/// </summary>
public class ObjectAssertions : AssertionsBase<object?, ObjectAssertions>
{
    /// <summary>Creates the assertion for <paramref name="subject"/>.</summary>
    public ObjectAssertions(object? subject)
        : base(subject)
    {
    }
 
    /// <summary>Asserts the subject equals <paramref name="expected"/> (using <see cref="object.Equals(object, object)"/>).</summary>
    public AndConstraint<ObjectAssertions> Be(object? expected, string because = "", params object[] becauseArgs)
    {
        Guard(Equals(Subject, expected),
            $"Expected value to be {Formatter.Format(expected)}{Reason(because, becauseArgs)}, but found {Formatter.Format(Subject)}.");
        return Continue;
    }
 
    /// <summary>Asserts the subject does not equal <paramref name="unexpected"/>.</summary>
    public AndConstraint<ObjectAssertions> NotBe(object? unexpected, string because = "", params object[] becauseArgs)
    {
        Guard(!Equals(Subject, unexpected),
            $"Expected value not to be {Formatter.Format(unexpected)}{Reason(because, becauseArgs)}, but it was.");
        return Continue;
    }
 
    /// <summary>Asserts the subject is <c>null</c>.</summary>
    public AndConstraint<ObjectAssertions> BeNull(string because = "", params object[] becauseArgs)
    {
        Guard(Subject is null,
            $"Expected value to be <null>{Reason(because, becauseArgs)}, but found {Formatter.Format(Subject)}.");
        return Continue;
    }
 
    /// <summary>Asserts the subject is not <c>null</c>.</summary>
    public AndConstraint<ObjectAssertions> NotBeNull(string because = "", params object[] becauseArgs)
    {
        Guard(Subject is not null,
            $"Expected value not to be <null>{Reason(because, becauseArgs)}, but it was.");
        return Continue;
    }
 
    /// <summary>Asserts the subject is exactly of type <typeparamref name="TExpected"/> (not a derived type).</summary>
    public AndConstraint<ObjectAssertions> BeOfType<TExpected>(string because = "", params object[] becauseArgs)
        => BeOfType(typeof(TExpected), because, becauseArgs);
 
    /// <summary>Asserts the subject is exactly of type <paramref name="expectedType"/> (not a derived type).</summary>
    public AndConstraint<ObjectAssertions> BeOfType(Type expectedType, string because = "", params object[] becauseArgs)
    {
        if (expectedType == null)
            throw new ArgumentNullException(nameof(expectedType));
 
        Guard(Subject is not null && Subject.GetType() == expectedType,
            $"Expected value to be of type {Formatter.Format(expectedType)}{Reason(because, becauseArgs)}, but found {Formatter.Format(Subject?.GetType())}.");
        return Continue;
    }
 
    /// <summary>Asserts the subject is not of type <typeparamref name="TUnexpected"/>.</summary>
    public AndConstraint<ObjectAssertions> NotBeOfType<TUnexpected>(string because = "", params object[] becauseArgs)
    {
        Guard(Subject is null || Subject.GetType() != typeof(TUnexpected),
            $"Expected value not to be of type {Formatter.Format(typeof(TUnexpected))}{Reason(because, becauseArgs)}, but it was.");
        return Continue;
    }
 
    /// <summary>Asserts the subject can be assigned to a variable of type <typeparamref name="TExpected"/>.</summary>
    public AndConstraint<ObjectAssertions> BeAssignableTo<TExpected>(string because = "", params object[] becauseArgs)
    {
        Guard(Subject is TExpected,
            $"Expected value to be assignable to {Formatter.Format(typeof(TExpected))}{Reason(because, becauseArgs)}, but found {Formatter.Format(Subject?.GetType())}.");
        return Continue;
    }
 
    /// <summary>Asserts the subject is the same reference as <paramref name="expected"/>.</summary>
    public AndConstraint<ObjectAssertions> BeSameAs(object? expected, string because = "", params object[] becauseArgs)
    {
        Guard(ReferenceEquals(Subject, expected),
            $"Expected value to refer to the same instance as {Formatter.Format(expected)}{Reason(because, becauseArgs)}, but it did not.");
        return Continue;
    }
 
    /// <summary>Asserts the subject is a different reference from <paramref name="unexpected"/>.</summary>
    public AndConstraint<ObjectAssertions> NotBeSameAs(object? unexpected, string because = "", params object[] becauseArgs)
    {
        Guard(!ReferenceEquals(Subject, unexpected),
            $"Expected value not to refer to the same instance as {Formatter.Format(unexpected)}{Reason(because, becauseArgs)}, but it did.");
        return Continue;
    }
 
    /// <summary>
    /// Asserts the value is a <typeparamref name="T"/> that satisfies <paramref name="predicate"/>. A null value,
    /// or one of another type, fails.
    /// </summary>
    public AndConstraint<ObjectAssertions> Match<T>(Func<T, bool> predicate, string because = "", params object[] becauseArgs)
    {
        if (predicate == null)
            throw new ArgumentNullException(nameof(predicate));
 
        Guard(Subject is T typed && predicate(typed),
            $"Expected {Formatter.Format(Subject)} to match the predicate{Reason(because, becauseArgs)}, but it did not.");
        return Continue;
    }
 
    /// <summary>
    /// Asserts the subject is structurally equivalent to <paramref name="expected"/>: every public property and
    /// field of the expected object is compared (recursively) with the same-named member of the subject, which may
    /// be a different type with more members, so an anonymous type works as an expectation. Primitives, strings,
    /// enums, dates and the like compare with <c>Equals</c>; collections ignore order; dictionaries match by key.
    /// All differences are reported with their member path.
    /// </summary>
    public AndConstraint<ObjectAssertions> BeEquivalentTo(object? expected, string because = "", params object[] becauseArgs)
        => BeEquivalentTo(expected, static _ => { }, because, becauseArgs);
 
    /// <summary><see cref="BeEquivalentTo(object?, string, object[])"/> with <see cref="EquivalencyOptions"/> (exclusions, strict ordering, ...).</summary>
    public AndConstraint<ObjectAssertions> BeEquivalentTo(object? expected, Action<EquivalencyOptions> configure, string because = "", params object[] becauseArgs)
    {
        var differences = Differences(expected, configure);
        if (differences.Count != 0)   // the message is only built on failure: formatting a value must not be able to fail a passing assertion
            Guard(false, EquivalencyComparer.FailureMessage("value", expected, differences, Reason(because, becauseArgs)));
        return Continue;
    }
 
    /// <summary>Asserts the subject is not structurally equivalent to <paramref name="unexpected"/>.</summary>
    public AndConstraint<ObjectAssertions> NotBeEquivalentTo(object? unexpected, string because = "", params object[] becauseArgs)
        => NotBeEquivalentTo(unexpected, static _ => { }, because, becauseArgs);
 
    /// <summary><see cref="NotBeEquivalentTo(object?, string, object[])"/> with <see cref="EquivalencyOptions"/>.</summary>
    public AndConstraint<ObjectAssertions> NotBeEquivalentTo(object? unexpected, Action<EquivalencyOptions> configure, string because = "", params object[] becauseArgs)
    {
        var differences = Differences(unexpected, configure);
 
        // Differences that only say "could not decide" (depth limit, unreadable member) do not prove the values differ.
        if (differences.Count > 0 && differences.All(d => d.StartsWith(EquivalencyComparer.InconclusivePrefix, StringComparison.Ordinal)))
            Guard(false, "Could not decide whether the value is equivalent to " + Formatter.Format(unexpected) + Reason(because, becauseArgs) + ":\n- " +
                string.Join("\n- ", differences.Select(d => d.Substring(EquivalencyComparer.InconclusivePrefix.Length))));
 
        Guard(differences.Count > 0,
            $"Expected value not to be equivalent to {Formatter.Format(unexpected)}{Reason(because, becauseArgs)}, but it was.");
        return Continue;
    }
 
    private IReadOnlyList<string> Differences(object? expected, Action<EquivalencyOptions> configure)
    {
        if (configure == null)
            throw new ArgumentNullException(nameof(configure));
 
        var options = new EquivalencyOptions();
        configure(options);
        return EquivalencyComparer.Compare(Subject, expected, options, collectionOverload: false);
    }
 
    /// <summary>Asserts the subject equals one of <paramref name="validValues"/>. To pass an existing array or list, spread it into the arguments.</summary>
    public AndConstraint<ObjectAssertions> BeOneOf(params object?[] validValues)
    {
        if (validValues == null)
            throw new ArgumentNullException(nameof(validValues));
 
        Guard(validValues.Any(value => Equals(Subject, value)),
            $"Expected value to be one of {Formatter.Format(validValues)}, but found {Formatter.Format(Subject)}.");
        return Continue;
    }
}