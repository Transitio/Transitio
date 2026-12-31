using System.Diagnostics;
using Microsoft.Extensions.Time.Testing;
 
namespace Transitio.Resilience.Tests;
 
internal static class TestSupport
{
    /// <summary>
    /// Completes a pending pipeline call on fake time: repeatedly advances the clock until the call finishes. The assertions
    /// about exact delays use <c>OnRetry</c> or <see cref="WaitUntilAsync"/> instead.
    /// </summary>
    public static async Task<T> DriveAsync<T>(FakeTimeProvider time, ValueTask<T> pending)
    {
        var task = pending.AsTask();
        await DriveAsync(time, task);
        return await task;
    }
 
    public static async Task DriveAsync(FakeTimeProvider time, Task task)
    {
        var watch = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            time.Advance(TimeSpan.FromDays(30));
            await Task.Delay(1);
            if (watch.Elapsed > TimeSpan.FromSeconds(20))
            {
                throw new TimeoutException("The pipeline call did not finish on fake time.");
            }
        }
    }
 
    public static async Task WaitUntilAsync(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(10))
            {
                throw new TimeoutException("Condition was not met.");
            }
 
            await Task.Delay(1);
        }
    }
 
    /// <summary>Gives a call that should stay blocked a chance to (wrongly) continue, so a test can assert it did not.</summary>
    public static Task SettleAsync() => Task.Delay(50);
}
 
/// <summary>
/// A <see cref="FakeTimeProvider"/> that counts the timers created on it. A test that has seen a call start cannot yet tell
/// whether the strategy has registered the timer for its next wait; advancing the clock before it exists would move time
/// past the timer's due date and it would then never fire. Waiting for the count to rise closes that gap.
/// </summary>
internal sealed class TimerCountingTimeProvider : FakeTimeProvider
{
    private int _timersCreated;
 
    public int TimersCreated => Volatile.Read(ref _timersCreated);
 
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        Interlocked.Increment(ref _timersCreated);
        return timer;
    }
}