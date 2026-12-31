namespace Transitio.Resilience;
 
/// <summary>Shared building blocks for the <c>Handle</c> / <c>HandleResult</c> helpers of the strategy options.</summary>
internal static class OutcomeHandling
{
    internal static Func<Outcome, bool> OrException<TException>(Func<Outcome, bool>? previous, Func<TException, bool>? filter)
        where TException : Exception
        => Or(previous, o => o.Exception is TException e && (filter is null || filter(e)));
 
    internal static Func<Outcome, bool> OrResult<TResult>(Func<Outcome, bool>? previous, Func<TResult, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Or(previous, o => o.TryGetResult<TResult>(out var r) && predicate(r));
    }
 
    private static Func<Outcome, bool> Or(Func<Outcome, bool>? previous, Func<Outcome, bool> next)
        => previous is null ? next : o => previous(o) || next(o);
}