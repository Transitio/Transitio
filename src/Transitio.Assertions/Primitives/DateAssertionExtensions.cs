namespace Transitio.Assertions;
 
/// <summary>
/// Tolerance assertions for dates and durations, for values that are only approximately equal
/// (timestamps taken a few milliseconds apart, for example).
/// <code>
/// savedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
/// </code>
/// </summary>
public static class DateAssertionExtensions
{
    /// <summary>Asserts the <see cref="DateTime"/> is within <paramref name="precision"/> (inclusive) of <paramref name="expected"/>.</summary>
    public static AndConstraint<ComparableAssertions<DateTime>> BeCloseTo(
        this ComparableAssertions<DateTime> assertions, DateTime expected, TimeSpan precision, string because = "", params object[] becauseArgs)
    {
        Validate(assertions, precision);
        var close = assertions.Subject.HasValue && IsClose(() => assertions.Subject.Value - expected, precision);
        return Finish(assertions, close, $"Expected value to be within {precision} of {Formatter.Format(expected)}{AssertionReason.Build(because, becauseArgs)}, but found {Formatter.Format(assertions.Subject)}.");
    }
 
    /// <summary>Asserts the <see cref="DateTimeOffset"/> is within <paramref name="precision"/> (inclusive) of <paramref name="expected"/>.</summary>
    public static AndConstraint<ComparableAssertions<DateTimeOffset>> BeCloseTo(
        this ComparableAssertions<DateTimeOffset> assertions, DateTimeOffset expected, TimeSpan precision, string because = "", params object[] becauseArgs)
    {
        Validate(assertions, precision);
        var close = assertions.Subject.HasValue && IsClose(() => assertions.Subject.Value - expected, precision);
        return Finish(assertions, close, $"Expected value to be within {precision} of {Formatter.Format(expected)}{AssertionReason.Build(because, becauseArgs)}, but found {Formatter.Format(assertions.Subject)}.");
    }
 
    /// <summary>Asserts the <see cref="TimeSpan"/> is within <paramref name="precision"/> (inclusive) of <paramref name="expected"/>.</summary>
    public static AndConstraint<ComparableAssertions<TimeSpan>> BeCloseTo(
        this ComparableAssertions<TimeSpan> assertions, TimeSpan expected, TimeSpan precision, string because = "", params object[] becauseArgs)
    {
        Validate(assertions, precision);
        var close = assertions.Subject.HasValue && IsClose(() => assertions.Subject.Value - expected, precision);
        return Finish(assertions, close, $"Expected value to be within {precision} of {Formatter.Format(expected)}{AssertionReason.Build(because, becauseArgs)}, but found {Formatter.Format(assertions.Subject)}.");
    }
 
    private static void Validate(object assertions, TimeSpan precision)
    {
        if (assertions == null)
            throw new ArgumentNullException(nameof(assertions));
        if (precision < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(precision), precision, "The precision must not be negative.");
    }
 
    // A difference that overflows TimeSpan (e.g. MinValue vs MaxValue) is by definition not close.
    private static bool IsClose(Func<TimeSpan> difference, TimeSpan precision)
    {
        try
        {
            var diff = difference();
            return diff >= -precision && diff <= precision;
        }
        catch (OverflowException)
        {
            return false;
        }
    }
 
    private static AndConstraint<T> Finish<T>(T assertions, bool condition, string message)
    {
        if (!condition)
            throw new AssertionException(message);
        return new AndConstraint<T>(assertions);
    }
}