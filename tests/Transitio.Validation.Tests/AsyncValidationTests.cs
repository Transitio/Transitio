namespace Transitio.Validation.Tests;
 
public class AsyncValidationTests
{
    public class Person
    {
        public string? Name { get; set; }
        public string? Email { get; set; }
        public int Age { get; set; }
        public List<string?> Tags { get; set; } = new();
        public Place? Home { get; set; }
        public Person? Friend { get; set; }
    }
 
    public class Place { public string? City { get; set; } }
 
    private sealed class PlaceRules : AbstractValidator<Place>
    {
        public PlaceRules() => RuleFor(c => c.City).NotEmpty();
    }
 
    private sealed class Probe { public int Calls; }
 
    private sealed class Rules : AbstractValidator<Person>
    {
        public Rules(Action<Rules> configure) => configure(this);
        public IRuleBuilder<Person, TProperty> For<TProperty>(System.Linq.Expressions.Expression<Func<Person, TProperty>> e) => RuleFor(e);
        public IRuleBuilder<Person, TElement> ForEach<TElement>(System.Linq.Expressions.Expression<Func<Person, IEnumerable<TElement>>> e) => RuleForEach(e);
        public void WhenBlock(Func<Person, bool> c, Action rules) => When(c, rules);
    }
 
    private static async Task<bool> Later(bool value, Probe? probe = null)
    {
        await Task.Delay(1);
        if (probe != null) Interlocked.Increment(ref probe.Calls);
        return value;
    }
 
    // ---- MustAsync basics
 
    [Fact]
    public async Task MustAsync_Failing_ReportsMessageAndCode()
    {
        var v = new Rules(r => r.For(p => p.Email).MustAsync(async (e, ct) => await Later(false)));
 
        var result = await v.ValidateAsync(new Person { Email = "a@b.c" });
 
        var failure = Assert.Single(result.Errors);
        Assert.Equal("Email", failure.PropertyName);
        Assert.Equal("The specified condition was not met for 'Email'.", failure.ErrorMessage);
        Assert.Equal("MustAsync", failure.ErrorCode);
        Assert.Equal("a@b.c", failure.AttemptedValue);
    }
 
    [Fact]
    public async Task MustAsync_Passing_IsValid()
    {
        var v = new Rules(r => r.For(p => p.Email).MustAsync((e, ct) => Later(true)));
        Assert.True((await v.ValidateAsync(new Person())).IsValid);
    }
 
    [Fact]
    public async Task MustAsync_ParentAwareOverload_SeesTheParent()
    {
        var v = new Rules(r => r.For(p => p.Name).MustAsync((p, name, ct) => Later(name == p.Email)));
 
        Assert.True((await v.ValidateAsync(new Person { Name = "x", Email = "x" })).IsValid);
        Assert.False((await v.ValidateAsync(new Person { Name = "x", Email = "y" })).IsValid);
    }
 
    [Fact]
    public async Task WithMessage_AndWithErrorCode_ApplyToMustAsync()
    {
        var v = new Rules(r => r.For(p => p.Email).MustAsync((e, ct) => Later(false)).WithMessage("taken").WithErrorCode("E1"));
 
        var failure = Assert.Single((await v.ValidateAsync(new Person())).Errors);
        Assert.Equal("taken", failure.ErrorMessage);
        Assert.Equal("E1", failure.ErrorCode);
    }
 
    [Fact]
    public async Task MustAsync_UnderRuleForEach_ReportsElementIndex()
    {
        var v = new Rules(r => r.ForEach(p => p.Tags).MustAsync((t, ct) => Later(t != "bad")));
 
        var result = await v.ValidateAsync(new Person { Tags = { "ok", "bad", "ok", "bad" } });
 
        Assert.Equal(new[] { "Tags[1]", "Tags[3]" }, result.Errors.Select(e => e.PropertyName));
        Assert.All(result.Errors, e => Assert.Equal("The specified condition was not met for 'Tags'.", e.ErrorMessage));
    }
 
    [Fact]
    public void MustAsync_NullPredicate_Throws()
    {
        var v = new Rules(_ => { });
        Assert.Throws<ArgumentNullException>(() => v.For(p => p.Name).MustAsync((Func<string?, CancellationToken, Task<bool>>)null!));
        Assert.Throws<ArgumentNullException>(() => v.For(p => p.Name).MustAsync((Func<Person, string?, CancellationToken, Task<bool>>)null!));
    }
 
    // ---- interplay with cascade / conditions / ordering
 
    [Fact]
    public async Task Cascade_StopOnFirstFailure_SkipsTheAsyncPredicate_AfterASyncFailure()
    {
        var probe = new Probe();
        var v = new Rules(r => r.For(p => p.Name).Cascade(CascadeMode.StopOnFirstFailure).NotEmpty().MustAsync((n, ct) => Later(true, probe)));
 
        var result = await v.ValidateAsync(new Person { Name = "" });
 
        Assert.Single(result.Errors);
        Assert.Equal(0, probe.Calls);
    }
 
    [Fact]
    public async Task Cascade_StopOnFirstFailure_StopsAfterAFailingAsyncPredicate()
    {
        var probe = new Probe();
        var v = new Rules(r => r.For(p => p.Name).Cascade(CascadeMode.StopOnFirstFailure)
            .MustAsync((n, ct) => Later(false)).MustAsync((n, ct) => Later(false, probe)));
 
        Assert.Single((await v.ValidateAsync(new Person())).Errors);
        Assert.Equal(0, probe.Calls);
    }
 
    [Fact]
    public async Task Cascade_Continue_ReportsFailuresInDeclarationOrder()
    {
        var v = new Rules(r =>
        {
            r.For(p => p.Name).MustAsync((n, ct) => Later(false)).WithMessage("first").NotEmpty().WithMessage("second");
            r.For(p => p.Age).GreaterThan(5).WithMessage("third");
        });
 
        var result = await v.ValidateAsync(new Person { Name = "" });
 
        Assert.Equal(new[] { "first", "second", "third" }, result.Errors.Select(e => e.ErrorMessage));
    }
 
    [Fact]
    public async Task WhenCondition_False_DoesNotRunTheAsyncPredicate()
    {
        var probe = new Probe();
        var v = new Rules(r => r.WhenBlock(p => p.Age > 18, () => r.For(p => p.Name).MustAsync((n, ct) => Later(false, probe))));
 
        Assert.True((await v.ValidateAsync(new Person { Age = 5 })).IsValid);
        Assert.Equal(0, probe.Calls);
        Assert.False((await v.ValidateAsync(new Person { Age = 30 })).IsValid);
        Assert.Equal(1, probe.Calls);
    }
 
    // ---- sync Validate on an async validator
 
    [Fact]
    public void SyncValidate_OnAnAsyncValidator_ThrowsNamingTheRule_AndRunsNothing()
    {
        var probe = new Probe();
        var v = new Rules(r =>
        {
            r.For(p => p.Name).Must(n => { Interlocked.Increment(ref probe.Calls); return true; });
            r.For(p => p.Email).MustAsync((e, ct) => Later(true, probe));
        });
 
        var ex = Assert.Throws<InvalidOperationException>(() => v.Validate(new Person()));
 
        Assert.Contains("Email", ex.Message);
        Assert.Contains("ValidateAsync", ex.Message);
        Assert.Equal(0, probe.Calls);
        Assert.Throws<InvalidOperationException>(() => v.ValidateAndThrow(new Person()));
        Assert.Throws<InvalidOperationException>(() => ((IValidator)v).Validate(new Person()));
    }
 
    [Fact]
    public async Task SyncOnlyValidator_IsUnaffected_AndAsyncMatchesSync()
    {
        var v = new Rules(r => r.For(p => p.Name).NotEmpty());
 
        Assert.False(v.Validate(new Person()).IsValid);
        Assert.False((await v.ValidateAsync(new Person())).IsValid);
    }
 
    // ---- parity between Validate and ValidateAsync for the existing rule kinds
 
    private static IEnumerable<Func<Rules>> ParityValidators()
    {
        yield return () => new Rules(r => r.For(p => p.Name).NotEmpty().MinimumLength(3).WithMessage("short").WithErrorCode("S"));
        yield return () => new Rules(r => r.For(p => p.Name).Cascade(CascadeMode.StopOnFirstFailure).NotEmpty().MinimumLength(3));
        yield return () => new Rules(r => r.ForEach(p => p.Tags).NotEmpty().MaximumLength(2));
        yield return () => new Rules(r => r.WhenBlock(p => p.Age > 1, () => r.For(p => p.Email).NotNull()));
        yield return () => new Rules(r => r.For(p => p.Name).NotEmpty().When(p => p.Age > 100));
        yield return () => new Rules(r => r.For(p => p.Home).NotNull().SetValidator(new PlaceRules()));
        yield return () => new Rules(r => r.For(p => p.Friend).SetValidator(new Rules(c =>
        {
            c.For(p => p.Name).NotEmpty();
            c.For(p => p.Tags).NotEmpty();
        })));
    }
 
    public static IEnumerable<object[]> ParityCases()
    {
        var instances = new Func<Person>[]
        {
            () => new Person(),
            () => new Person { Name = "ab", Age = 5, Tags = { "", "abc", "x" } },
            () => new Person { Name = "abcd", Age = 200, Email = "e", Tags = { "a" }, Home = new Place() },
            () => new Person { Friend = new Person { Name = "" } },
        };
        for (var v = 0; v < 7; v++)
            for (var i = 0; i < instances.Length; i++)
                yield return new object[] { v, i };
    }
 
    [Theory]
    [MemberData(nameof(ParityCases))]
    public async Task ValidateAsync_GivesTheSameResultAs_Validate(int validatorIndex, int instanceIndex)
    {
        var validator = ParityValidators().ElementAt(validatorIndex)();
        var instance = new Func<Person>[]
        {
            () => new Person(),
            () => new Person { Name = "ab", Age = 5, Tags = { "", "abc", "x" } },
            () => new Person { Name = "abcd", Age = 200, Email = "e", Tags = { "a" }, Home = new Place() },
            () => new Person { Friend = new Person { Name = "" } },
        }[instanceIndex]();
 
        var sync = validator.Validate(instance).Errors;
        var async = (await validator.ValidateAsync(instance)).Errors;
 
        static string Show(ValidationFailure f) => $"{f.PropertyName}|{f.ErrorMessage}|{f.ErrorCode}|{f.AttemptedValue}";
        Assert.Equal(sync.Select(Show), async.Select(Show));
    }
 
    // ---- child validators
 
    [Fact]
    public async Task AsyncChildValidator_ReportsPrefixedFailures()
    {
        var child = new Rules(c => c.For(p => p.Name).MustAsync((n, ct) => Later(false)));
        var v = new Rules(r => r.For(p => p.Friend).SetValidator(child));
 
        var result = await v.ValidateAsync(new Person { Friend = new Person() });
 
        Assert.Equal("Friend.Name", Assert.Single(result.Errors).PropertyName);
        Assert.Throws<InvalidOperationException>(() => v.Validate(new Person { Friend = new Person() }));
        Assert.True((await v.ValidateAsync(new Person())).IsValid);   // null child skipped
    }
 
    private sealed class CustomValidator : IValidator<Person>
    {
        public int Calls;
        public ValidationResult Validate(Person instance)
        {
            Calls++;
            return new ValidationResult(new[] { new ValidationFailure("X", "custom", null, null) });
        }
        ValidationResult IValidator.Validate(object instance) => Validate((Person)instance);
    }
 
    [Fact]
    public async Task HandWrittenValidator_GetsAsyncSupportThroughTheInterfaceDefault()
    {
        var custom = new CustomValidator();
 
        var typed = await ((IValidator<Person>)custom).ValidateAsync(new Person());
        var untyped = await ((IValidator)custom).ValidateAsync(new Person());
 
        Assert.Equal("custom", Assert.Single(typed.Errors).ErrorMessage);
        Assert.Equal("custom", Assert.Single(untyped.Errors).ErrorMessage);
        Assert.Equal(2, custom.Calls);
 
        var parent = new Rules(r => r.For(p => p.Friend).SetValidator(custom));
        var result = await parent.ValidateAsync(new Person { Friend = new Person() });
        Assert.Equal("Friend.X", Assert.Single(result.Errors).PropertyName);
    }
 
    // ---- cancellation, exceptions, argument checks
 
    [Fact]
    public async Task PreCancelledToken_Throws_AndRunsNothing()
    {
        var probe = new Probe();
        var v = new Rules(r => r.For(p => p.Name).MustAsync((n, ct) => Later(true, probe)));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
 
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => v.ValidateAsync(new Person(), cts.Token));
        Assert.Equal(0, probe.Calls);
    }
 
    [Fact]
    public async Task TheTokenReachesThePredicate_AndCancellationBetweenRulesStopsValidation()
    {
        var probe = new Probe();
        using var cts = new CancellationTokenSource();
        CancellationToken seen = default;
        var v = new Rules(r =>
        {
            r.For(p => p.Name).MustAsync((n, ct) => { seen = ct; cts.Cancel(); return Task.FromResult(true); });
            r.For(p => p.Email).MustAsync((e, ct) => Later(true, probe));
        });
 
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => v.ValidateAsync(new Person(), cts.Token));
        Assert.Equal(cts.Token, seen);
        Assert.Equal(0, probe.Calls);
    }
 
    [Fact]
    public async Task ExceptionFromAPredicate_Propagates()
    {
        var v = new Rules(r => r.For(p => p.Name).MustAsync(async (n, ct) => { await Task.Yield(); throw new FormatException("boom"); }));
 
        var ex = await Assert.ThrowsAsync<FormatException>(() => v.ValidateAsync(new Person()));
        Assert.Equal("boom", ex.Message);
    }
 
    [Fact]
    public async Task PredicateReturningNullTask_IsAClearError()
    {
        var v = new Rules(r => r.For(p => p.Name).MustAsync((n, ct) => null!));
 
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => v.ValidateAsync(new Person()));
        Assert.Contains("Name", ex.Message);
    }
 
    [Fact]
    public void NullOrWrongTypeInstance_ThrowsImmediately()
    {
        var v = new Rules(_ => { });
 
        Assert.Throws<ArgumentNullException>(() => { _ = v.ValidateAsync(null!); });
        Assert.Throws<ArgumentNullException>(() => { _ = ((IValidator)v).ValidateAsync(null!); });
        Assert.Throws<ArgumentException>(() => { _ = ((IValidator)v).ValidateAsync("not a person"); });
        Assert.Throws<ArgumentNullException>(() => { _ = v.ValidateAndThrowAsync(null!); });
    }
 
    [Fact]
    public async Task ValidateAndThrowAsync_ThrowsWithTheFailures_OrCompletes()
    {
        var v = new Rules(r => r.For(p => p.Name).MustAsync((n, ct) => Later(n == "ok")));
 
        var ex = await Assert.ThrowsAsync<ValidationException>(() => v.ValidateAndThrowAsync(new Person { Name = "no" }));
        Assert.Single(ex.Errors);
        await v.ValidateAndThrowAsync(new Person { Name = "ok" });
    }
 
    [Fact]
    public async Task NonGenericValidateAsync_ValidatesTheInstance()
    {
        IValidator v = new Rules(r => r.For(p => p.Name).MustAsync((n, ct) => Later(false)));
        Assert.False((await v.ValidateAsync(new Person())).IsValid);
    }
 
    // ---- cycles and concurrency across awaits
 
    [Fact]
    public async Task CyclicGraph_Terminates_AcrossAwaits_AndReportsEachFailureOnce()
    {
        Rules? validator = null;
        validator = new Rules(r =>
        {
            r.For(p => p.Name).MustAsync(async (n, ct) => { await Task.Yield(); return !string.IsNullOrEmpty(n); });
            r.For(p => p.Friend).SetValidator((_, _) => validator!);
        });
        var a = new Person { Name = "" };
        var b = new Person { Name = "b", Friend = a };
        a.Friend = b;
 
        var result = await validator.ValidateAsync(a);
 
        Assert.Equal("Name", Assert.Single(result.Errors).PropertyName);
    }
 
    [Fact]
    public async Task TheSameInstance_ValidatedConcurrently_IsNotMistakenForACycle()
    {
        var v = new Rules(r => r.For(p => p.Name).MustAsync((n, ct) => Later(false)));
        var person = new Person();
 
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => v.ValidateAsync(person)));
 
        Assert.All(results, res => Assert.Single(res.Errors));
    }
 
    [Fact]
    public async Task ManyInstances_ValidatedConcurrently_EachGetTheirOwnResult()
    {
        var v = new Rules(r => r.For(p => p.Age).MustAsync(async (a, ct) => { await Task.Delay(a % 3); return a % 2 == 0; }));
 
        var results = await Task.WhenAll(Enumerable.Range(0, 100).Select(i => v.ValidateAsync(new Person { Age = i })));
 
        for (var i = 0; i < 100; i++)
            Assert.Equal(i % 2 == 0, results[i].IsValid);
    }
 
    // ---- gaps found by mutation checks
 
    private sealed class WholePerson : AbstractValidator<Person>
    {
        public WholePerson() => RuleFor(p => p.Name).NotEmpty().WithMessage("whole");
    }
 
    [Fact]
    public async Task ADifferentValidator_ForTheSameInstance_IsNotMistakenForACycle()
    {
        // The parent validates Person and delegates the very same instance (a self-reference) to another validator.
        var v = new Rules(r => r.For(p => p.Friend).SetValidator(new WholePerson()));
        var person = new Person();
        person.Friend = person;
 
        Assert.Equal("whole", Assert.Single(v.Validate(person).Errors).ErrorMessage);
        Assert.Equal("whole", Assert.Single((await v.ValidateAsync(person)).Errors).ErrorMessage);
    }
 
    [Fact]
    public async Task Cascade_StopOnFirstFailure_StopsAfterAFailingAsyncChild()
    {
        var child = new Rules(c => c.For(p => p.Name).NotEmpty());
        var v = new Rules(r => r.For(p => p.Friend).Cascade(CascadeMode.StopOnFirstFailure)
            .SetValidator(child).Must(f => false).WithMessage("after child"));
        var person = new Person { Friend = new Person() };
 
        Assert.Equal("Friend.Name", Assert.Single(v.Validate(person).Errors).PropertyName);
        Assert.Equal("Friend.Name", Assert.Single((await v.ValidateAsync(person)).Errors).PropertyName);
    }
 
    [Fact]
    public async Task EmptyValidator_WithACancelledToken_StillThrows()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
 
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new Rules(_ => { }).ValidateAsync(new Person(), cts.Token));
    }
 
    [Fact]
    public async Task Cancellation_IsObservedBetweenRules_EvenWhenTheNextRuleHasNothingToRun()
    {
        using var cts = new CancellationTokenSource();
        var v = new Rules(r =>
        {
            r.For(p => p.Name).MustAsync((n, ct) => { cts.Cancel(); return Task.FromResult(true); });
            r.For(p => p.Email).NotNull().When(p => false);
        });
 
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => v.ValidateAsync(new Person(), cts.Token));
    }
 
    [Fact]
    public async Task SequentialValidations_OfTheSameInstance_AreNotMistakenForACycle()
    {
        var v = new Rules(r => r.For(p => p.Name).NotEmpty());
        var person = new Person();
 
        Assert.Single(v.Validate(person).Errors);
        Assert.Single((await v.ValidateAsync(person)).Errors);
        Assert.Single(v.Validate(person).Errors);
        Assert.Single((await v.ValidateAsync(person)).Errors);
    }
}