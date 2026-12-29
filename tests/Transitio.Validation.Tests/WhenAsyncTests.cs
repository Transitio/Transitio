namespace Transitio.Validation.Tests;
 
public class WhenAsyncTests
{
    public class Person
    {
        public string? Name { get; set; }
        public string? Email { get; set; }
        public bool Active { get; set; }
        public List<string?> Tags { get; set; } = new();
        public Place? Home { get; set; }
        public Person? Friend { get; set; }
    }
 
    public class Place { public string? City { get; set; } public bool Check { get; set; } }
 
    private sealed class PlaceRules : AbstractValidator<Place>
    {
        public PlaceRules() => WhenAsync(async (p, ct) => { await Task.Yield(); return p.Check; }, () => RuleFor(p => p.City).NotEmpty());
    }
 
    private sealed class Rules : AbstractValidator<Person>
    {
        public Rules(Action<Rules> configure) => configure(this);
        public IRuleBuilder<Person, TProperty> For<TProperty>(System.Linq.Expressions.Expression<Func<Person, TProperty>> e) => RuleFor(e);
        public IRuleBuilder<Person, TElement> ForEach<TElement>(System.Linq.Expressions.Expression<Func<Person, IEnumerable<TElement>>> e) => RuleForEach(e);
        public void Block(Func<Person, bool> c, Action r) => When(c, r);
        public void AsyncBlock(Func<Person, CancellationToken, Task<bool>> c, Action r) => WhenAsync(c, r);
        public void AsyncBlock(Func<Person, Task<bool>> c, Action r) => WhenAsync(c, r);
        public void AsyncUnlessBlock(Func<Person, CancellationToken, Task<bool>> c, Action r) => UnlessAsync(c, r);
        public void AsyncUnlessBlock(Func<Person, Task<bool>> c, Action r) => UnlessAsync(c, r);
    }
 
    private static Rules Build(Action<Rules> configure) => new(configure);
 
    private static Task<bool> Yes(Person p, CancellationToken ct) => Task.Run(async () => { await Task.Yield(); return true; });
    private static Task<bool> No(Person p, CancellationToken ct) => Task.Run(async () => { await Task.Yield(); return false; });
 
    [Fact]
    public async Task WhenAsync_True_RunsTheRule_False_SkipsIt()
    {
        var v = Build(r => r.For(p => p.Name).NotEmpty().WhenAsync((p, ct) => Task.FromResult(p.Active)));
 
        Assert.False((await v.ValidateAsync(new Person { Active = true })).IsValid);
        Assert.True((await v.ValidateAsync(new Person { Active = false })).IsValid);
    }
 
    [Fact]
    public async Task UnlessAsync_IsTheInverse()
    {
        var v = Build(r => r.For(p => p.Name).NotEmpty().UnlessAsync((p, ct) => Task.FromResult(p.Active)));
 
        Assert.True((await v.ValidateAsync(new Person { Active = true })).IsValid);
        Assert.False((await v.ValidateAsync(new Person { Active = false })).IsValid);
    }
 
    [Fact]
    public async Task TokenlessOverloads_Work()
    {
        var when = Build(r => r.For(p => p.Name).NotEmpty().WhenAsync(p => Task.FromResult(p.Active)));
        var unless = Build(r => r.For(p => p.Name).NotEmpty().UnlessAsync(p => Task.FromResult(p.Active)));
 
        Assert.False((await when.ValidateAsync(new Person { Active = true })).IsValid);
        Assert.True((await when.ValidateAsync(new Person { Active = false })).IsValid);
        Assert.True((await unless.ValidateAsync(new Person { Active = true })).IsValid);
        Assert.False((await unless.ValidateAsync(new Person { Active = false })).IsValid);
    }
 
    [Fact]
    public async Task TheCancellationToken_ReachesTheCondition()
    {
        CancellationToken seen = default;
        var v = Build(r => r.For(p => p.Name).NotEmpty().WhenAsync((p, ct) => { seen = ct; return Task.FromResult(true); }));
        using var cts = new CancellationTokenSource();
 
        await v.ValidateAsync(new Person(), cts.Token);
 
        Assert.Equal(cts.Token, seen);
    }
 
    [Fact]
    public async Task TheCondition_GovernsTheWholeChain_AndRunsBeforeThePropertyIsRead()
    {
        var v = Build(r => r.For(p => p.Home!.City).NotEmpty().MaximumLength(3).WhenAsync((p, ct) => Task.FromResult(p.Home != null)));
 
        Assert.True((await v.ValidateAsync(new Person { Home = null })).IsValid);
        var bad = await v.ValidateAsync(new Person { Home = new Place { City = "toolong" } });
        Assert.Equal("City", Assert.Single(bad.Errors).PropertyName);
        Assert.Equal("City", Assert.Single((await v.ValidateAsync(new Person { Home = new Place { City = "" } })).Errors).PropertyName);
    }
 
    [Fact]
    public async Task UnderRuleForEach_TheConditionIsEvaluatedOncePerRule()
    {
        var calls = 0;
        var v = Build(r => r.ForEach(p => p.Tags).NotEmpty().WhenAsync((p, ct) => { calls++; return Task.FromResult(true); }));
 
        var result = await v.ValidateAsync(new Person { Tags = { "a", "", null, "d" } });
 
        Assert.Equal(1, calls);
        Assert.Equal(new[] { "Tags[1]", "Tags[2]" }, result.Errors.Select(e => e.PropertyName));
    }
 
    [Fact]
    public async Task AnEarlierFalseSyncCondition_PreventsTheAsyncCall()
    {
        var calls = 0;
        var v = Build(r => r.For(p => p.Name).NotEmpty().When(p => p.Active).WhenAsync((p, ct) => { calls++; return Task.FromResult(true); }));
 
        await v.ValidateAsync(new Person { Active = false });
        Assert.Equal(0, calls);
 
        await v.ValidateAsync(new Person { Active = true });
        Assert.Equal(1, calls);
    }
 
    [Fact]
    public async Task AnEarlierFalseAsyncCondition_PreventsALaterOne_AndOrderIsDeclarationOrder()
    {
        var order = new List<string>();
        var v = Build(r => r.For(p => p.Name).NotEmpty()
            .WhenAsync((p, ct) => { order.Add("first"); return Task.FromResult(false); })
            .WhenAsync((p, ct) => { order.Add("second"); return Task.FromResult(true); }));
 
        var result = await v.ValidateAsync(new Person());
 
        Assert.True(result.IsValid);
        Assert.Equal(new[] { "first" }, order);
    }
 
    [Fact]
    public async Task ASyncConditionAfterAnAsyncOne_StillMustHold()
    {
        var v = Build(r => r.For(p => p.Name).NotEmpty().WhenAsync(Yes).When(p => p.Active));
 
        Assert.True((await v.ValidateAsync(new Person { Active = false })).IsValid);
        Assert.False((await v.ValidateAsync(new Person { Active = true })).IsValid);
    }
 
    [Fact]
    public async Task Block_RunsItsRules_OnlyWhenTheAsyncConditionHolds()
    {
        var v = Build(r => r.AsyncBlock((p, ct) => Task.FromResult(p.Active), () =>
        {
            r.For(p => p.Name).NotEmpty();
            r.For(p => p.Email).NotEmpty();
        }));
 
        Assert.Equal(2, (await v.ValidateAsync(new Person { Active = true })).Errors.Count);
        Assert.True((await v.ValidateAsync(new Person { Active = false })).IsValid);
    }
 
    [Fact]
    public async Task UnlessBlock_AndTokenlessBlocks()
    {
        var unless = Build(r => r.AsyncUnlessBlock((p, ct) => Task.FromResult(p.Active), () => r.For(p => p.Name).NotEmpty()));
        var tokenless = Build(r => r.AsyncBlock(p => Task.FromResult(p.Active), () => r.For(p => p.Name).NotEmpty()));
        var tokenlessUnless = Build(r => r.AsyncUnlessBlock(p => Task.FromResult(p.Active), () => r.For(p => p.Name).NotEmpty()));
 
        Assert.True((await unless.ValidateAsync(new Person { Active = true })).IsValid);
        Assert.False((await unless.ValidateAsync(new Person { Active = false })).IsValid);
        Assert.False((await tokenless.ValidateAsync(new Person { Active = true })).IsValid);
        Assert.True((await tokenless.ValidateAsync(new Person { Active = false })).IsValid);
        Assert.True((await tokenlessUnless.ValidateAsync(new Person { Active = true })).IsValid);
        Assert.False((await tokenlessUnless.ValidateAsync(new Person { Active = false })).IsValid);
    }
 
    [Fact]
    public async Task NestedBlocks_MixSyncAndAsync_AndAllMustHold()
    {
        var v = Build(r => r.AsyncBlock(Yes, () => r.Block(p => p.Active, () =>
            r.AsyncBlock(Yes, () => r.For(p => p.Name).NotEmpty()))));
 
        Assert.False((await v.ValidateAsync(new Person { Active = true })).IsValid);
        Assert.True((await v.ValidateAsync(new Person { Active = false })).IsValid);
    }
 
    [Fact]
    public async Task BlockConditions_RunBeforeChainConditions()
    {
        var order = new List<string>();
        var v = Build(r => r.AsyncBlock((p, ct) => { order.Add("block"); return Task.FromResult(true); }, () =>
            r.For(p => p.Name).NotEmpty().WhenAsync((p, ct) => { order.Add("chain"); return Task.FromResult(true); })));
 
        await v.ValidateAsync(new Person());
 
        Assert.Equal(new[] { "block", "chain" }, order);
    }
 
    [Fact]
    public void SyncValidate_Throws_NamingThePropertyAndFeature_ForChainAndBlockForms()
    {
        var chain = Build(r => r.For(p => p.Name).NotEmpty().WhenAsync(Yes));
        var block = Build(r => r.AsyncBlock(Yes, () => r.For(p => p.Email).NotEmpty()));
 
        var e1 = Assert.Throws<InvalidOperationException>(() => chain.Validate(new Person()));
        var e2 = Assert.Throws<InvalidOperationException>(() => block.Validate(new Person()));
 
        Assert.Contains("'Name'", e1.Message);
        Assert.Contains("WhenAsync", e1.Message);
        Assert.Contains("'Email'", e2.Message);
        Assert.Contains("WhenAsync", e2.Message);
    }
 
    [Fact]
    public void SyncValidate_StillWorks_ForSyncOnlyValidators()
    {
        var v = Build(r => r.For(p => p.Name).NotEmpty().When(p => p.Active));
 
        Assert.False(v.Validate(new Person { Active = true }).IsValid);
    }
 
    [Fact]
    public void MustAsync_StillReportsItsOwnName()
    {
        var v = Build(r => r.For(p => p.Name).MustAsync((n, ct) => Task.FromResult(true)));
 
        Assert.Contains("MustAsync", Assert.Throws<InvalidOperationException>(() => v.Validate(new Person())).Message);
    }
 
    [Fact]
    public async Task AnExceptionInTheCondition_Propagates()
    {
        var v = Build(r => r.For(p => p.Name).NotEmpty().WhenAsync((p, ct) => throw new InvalidOperationException("boom")));
 
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => v.ValidateAsync(new Person()));
        Assert.Equal("boom", e.Message);
    }
 
    [Fact]
    public async Task ACancelledToken_SurfacesAsOperationCanceled()
    {
        var v = Build(r => r.For(p => p.Name).NotEmpty().WhenAsync(async (p, ct) => { await Task.Delay(5000, ct); return true; }));
        using var cts = new CancellationTokenSource(50);
 
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => v.ValidateAsync(new Person(), cts.Token));
    }
 
    [Fact]
    public async Task ChildValidators_RunTheirAsyncConditions()
    {
        var v = Build(r => r.For(p => p.Home).SetValidator(new PlaceRules()));
 
        var bad = await v.ValidateAsync(new Person { Home = new Place { Check = true, City = "" } });
        var skipped = await v.ValidateAsync(new Person { Home = new Place { Check = false, City = "" } });
 
        Assert.Equal("Home.City", Assert.Single(bad.Errors).PropertyName);
        Assert.True(skipped.IsValid);
    }
 
    [Fact]
    public void NullArguments_Throw()
    {
        var v = Build(r => { });
 
        Assert.Throws<ArgumentNullException>(() => v.For(p => p.Name).WhenAsync((Func<Person, CancellationToken, Task<bool>>)null!));
        Assert.Throws<ArgumentNullException>(() => v.For(p => p.Name).WhenAsync((Func<Person, Task<bool>>)null!));
        Assert.Throws<ArgumentNullException>(() => v.For(p => p.Name).UnlessAsync((Func<Person, CancellationToken, Task<bool>>)null!));
        Assert.Throws<ArgumentNullException>(() => v.For(p => p.Name).UnlessAsync((Func<Person, Task<bool>>)null!));
        Assert.Throws<ArgumentNullException>(() => RuleBuilderExtensions.WhenAsync<Person, string?>(null!, (p, ct) => Task.FromResult(true)));
        Assert.Throws<ArgumentNullException>(() => v.AsyncBlock((Func<Person, CancellationToken, Task<bool>>)null!, () => { }));
        Assert.Throws<ArgumentNullException>(() => v.AsyncBlock((p, ct) => Task.FromResult(true), null!));
        Assert.Throws<ArgumentNullException>(() => v.AsyncBlock((Func<Person, Task<bool>>)null!, () => { }));
        Assert.Throws<ArgumentNullException>(() => v.AsyncUnlessBlock((Func<Person, CancellationToken, Task<bool>>)null!, () => { }));
        Assert.Throws<ArgumentNullException>(() => v.AsyncUnlessBlock((Func<Person, Task<bool>>)null!, () => { }));
    }
 
    [Fact]
    public async Task BlockStateIsRestored_AfterAnAsyncBlock()
    {
        var v = Build(r =>
        {
            r.AsyncBlock(Yes, () => r.For(p => p.Name).NotEmpty().When(p => false));
            r.For(p => p.Email).NotEmpty();
        });
 
        var result = await v.ValidateAsync(new Person());
 
        Assert.Equal("Email", Assert.Single(result.Errors).PropertyName);
    }
 
    [Fact]
    public void SyncValidate_ThrowsBeforeAnyRuleRuns()
    {
        var calls = 0;
        var v = Build(r =>
        {
            r.For(p => p.Email).Must(e => { calls++; return true; });
            r.For(p => p.Name).NotEmpty().WhenAsync(Yes);
        });
 
        Assert.Throws<InvalidOperationException>(() => v.Validate(new Person()));
        Assert.Equal(0, calls);
    }
 
    [Fact]
    public void ARuleWithBothMustAsyncAndWhenAsync_IsReportedAsMustAsync()
    {
        var v = Build(r => r.For(p => p.Name).MustAsync((n, ct) => Task.FromResult(true)).WhenAsync(Yes));
 
        Assert.Contains("MustAsync", Assert.Throws<InvalidOperationException>(() => v.Validate(new Person())).Message);
    }
 
    [Fact]
    public async Task AConditionReturningANullTask_ThrowsAnExplainedError_ForWhenAndUnless_ChainAndBlock()
    {
        var when = Build(r => r.For(p => p.Name).NotEmpty().WhenAsync((p, ct) => null!));
        var unless = Build(r => r.For(p => p.Name).NotEmpty().UnlessAsync((p, ct) => null!));
        var block = Build(r => r.AsyncBlock((p, ct) => null!, () => r.For(p => p.Name).NotEmpty()));
        var unlessBlock = Build(r => r.AsyncUnlessBlock((p, ct) => null!, () => r.For(p => p.Name).NotEmpty()));
 
        foreach (var v in new[] { when, unless, block, unlessBlock })
        {
            var e = await Assert.ThrowsAsync<InvalidOperationException>(() => v.ValidateAsync(new Person()));
            Assert.Contains("'Name'", e.Message);
            Assert.Contains("null task", e.Message);
        }
    }
 
    [Fact]
    public void TheSyncError_NamesTheMethodTheUserWrote()
    {
        var unless = Build(r => r.For(p => p.Name).NotEmpty().UnlessAsync(Yes));
        var unlessBlock = Build(r => r.AsyncUnlessBlock(Yes, () => r.For(p => p.Name).NotEmpty()));
        var when = Build(r => r.For(p => p.Name).NotEmpty().WhenAsync(Yes));
 
        Assert.Contains("UnlessAsync", Assert.Throws<InvalidOperationException>(() => unless.Validate(new Person())).Message);
        Assert.Contains("UnlessAsync", Assert.Throws<InvalidOperationException>(() => unlessBlock.Validate(new Person())).Message);
        Assert.Contains("WhenAsync", Assert.Throws<InvalidOperationException>(() => when.Validate(new Person())).Message);
    }
}