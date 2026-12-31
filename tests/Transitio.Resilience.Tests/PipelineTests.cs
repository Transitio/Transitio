namespace Transitio.Resilience.Tests;
 
public class PipelineTests
{
    // A synchronously throwing action must surface through the returned ValueTask, not escape the ExecuteAsync call,
    // so callers that collect tasks first (Select + WhenAll) get one faulted task per item instead of an exception
    // from the middle of the Select.
 
    [Fact]
    public void ExecuteAsync_returns_a_faulted_task_when_the_action_throws_synchronously_on_an_empty_pipeline()
    {
        ValueTask<int> pending = default;
 
        var ex = Record.Exception(() => pending = ResiliencePipeline.Empty.ExecuteAsync<int>(_ => throw new InvalidOperationException("sync")));
 
        Assert.Null(ex);
        Assert.True(pending.IsFaulted);
        Assert.Equal("sync", Assert.Throws<InvalidOperationException>(() => pending.GetAwaiter().GetResult()).Message);
    }
 
    [Fact]
    public void ExecuteAsync_returns_a_faulted_task_when_a_fallback_of_another_result_type_is_passed_through()
    {
        var pipeline = new ResiliencePipelineBuilder().AddFallbackValue("x").Build();
        ValueTask<int> pending = default;
 
        var ex = Record.Exception(() => pending = pipeline.ExecuteAsync<int>(_ => throw new InvalidOperationException("sync")));
 
        Assert.Null(ex);
        Assert.True(pending.IsFaulted);
    }
 
    [Fact]
    public void The_state_overload_also_returns_a_faulted_task()
    {
        ValueTask<int> pending = default;
 
        var ex = Record.Exception(() => pending = ResiliencePipeline.Empty.ExecuteAsync<string, int>("s", (_, _) => throw new InvalidOperationException("sync")));
 
        Assert.Null(ex);
        Assert.True(pending.IsFaulted);
    }
 
    [Fact]
    public async Task Collecting_tasks_first_then_awaiting_them_all_observes_every_failure()
    {
        var tasks = Enumerable.Range(0, 3)
            .Select(i => ResiliencePipeline.Empty.ExecuteAsync<int>(_ => throw new InvalidOperationException($"item {i}")).AsTask())
            .ToList();
 
        var all = Task.WhenAll(tasks);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => all);
 
        Assert.Equal(3, tasks.Count(t => t.IsFaulted));
        Assert.NotNull(ex);
    }
 
    private sealed class Response : IDisposable
    {
        public bool Disposed { get; private set; }
        public int Status { get; init; }
        public void Dispose() => Disposed = true;
    }
 
    [Fact]
    public async Task The_documented_OnRetry_disposal_pattern_disposes_each_discarded_result_and_keeps_the_last()
    {
        var created = new List<Response>();
        var pipeline = new ResiliencePipelineBuilder().AddRetry(o =>
        {
            o.MaxRetryAttempts = 2;
            o.Delay = TimeSpan.Zero;
            o.HandleResult<Response>(r => r.Status == 503);
            o.OnRetry = e => (e.Outcome.Result as IDisposable)?.Dispose();
        }).Build();
 
        var result = await pipeline.ExecuteAsync(_ =>
        {
            var r = new Response { Status = 503 };
            created.Add(r);
            return new ValueTask<Response>(r);
        });
 
        Assert.Equal(3, created.Count);
        Assert.True(created[0].Disposed);
        Assert.True(created[1].Disposed);
        Assert.False(created[2].Disposed);   // the final result is handed to the caller, not disposed
        Assert.Same(created[2], result);
    }
}