namespace Transitio.Validation.Tests;
 
// Regression tests for defects found while reviewing async validation.
public class AsyncReviewTests
{
    public class Parent { public Child? C { get; set; } public int Counter { get; set; } }
    public class Child { public string? N { get; set; } }
    public class P { public string? N { get; set; } }
 
    // A background task started from inside a rule outlives the validation that started it. It must not be mistaken
    // for a cycle later: the validation it re-runs is a fresh one.
    private sealed class Leaky : AbstractValidator<P>
    {
        public readonly TaskCompletionSource Gate = new();
        public Task<int>? Background;
 
        public Leaky()
        {
            RuleFor(x => x.N).Must((x, n) =>
            {
                Background ??= Task.Run(async () => { await Gate.Task; return Validate(x).Errors.Count; });
                return true;
            }).NotEmpty();
        }
    }
 
    [Fact]
    public async Task ABackgroundTaskStartedInARule_ValidatesNormally_AfterTheOuterValidationFinished()
    {
        var v = new Leaky();
        var p = new P { N = null };
 
        v.Validate(p);
        v.Gate.SetResult();
 
        Assert.Equal(1, await v.Background!);
    }
 
    [Fact]
    public async Task ABackgroundTaskStartedInAnAsyncRule_ValidatesNormally_AfterTheOuterValidationFinished()
    {
        var v = new Leaky();
        var p = new P { N = null };
 
        await v.ValidateAsync(p);
        v.Gate.SetResult();
 
        Assert.Equal(1, await v.Background!);
    }
 
    // A decorator that overrides only the typed ValidateAsync(T) must still be used asynchronously as a child.
    private sealed class Decorator : IValidator<Child>
    {
        private readonly IValidator<Child> _inner;
        public Decorator(IValidator<Child> inner) => _inner = inner;
        public ValidationResult Validate(Child instance) => _inner.Validate(instance);
        public ValidationResult Validate(object instance) => _inner.Validate(instance);
        public Task<ValidationResult> ValidateAsync(Child instance, CancellationToken cancellationToken = default) => _inner.ValidateAsync(instance, cancellationToken);
    }
 
    private sealed class ChildRules : AbstractValidator<Child>
    {
        public ChildRules() => RuleFor(c => c.N).MustAsync((n, ct) => Task.FromResult(n == "ok")).WithMessage("not ok");
    }
 
    private sealed class ParentRules : AbstractValidator<Parent>
    {
        public ParentRules(IValidator<Child> child) => RuleFor(p => p.C).SetValidator(child);
    }
 
    [Fact]
    public async Task ADecoratorOverridingOnlyTheTypedValidateAsync_IsUsedAsynchronously_AsAChild()
    {
        var parent = new ParentRules(new Decorator(new ChildRules()));
 
        var result = await parent.ValidateAsync(new Parent { C = new Child { N = "bad" } });
 
        Assert.Equal("C.N", Assert.Single(result.Errors).PropertyName);
    }
 
    [Fact]
    public async Task ASyncOnlyHandWrittenChildValidator_StillWorksAsAChild()
    {
        var parent = new ParentRules(new SyncOnly());
 
        var result = await parent.ValidateAsync(new Parent { C = new Child { N = "" } });
 
        Assert.Equal("C.N", Assert.Single(result.Errors).PropertyName);
    }
 
    private sealed class SyncOnly : IValidator<Child>
    {
        public ValidationResult Validate(Child instance)
            => new(instance.N == "" ? new[] { new ValidationFailure("N", "empty", instance.N, null) } : Array.Empty<ValidationFailure>());
        public ValidationResult Validate(object instance) => Validate((Child)instance);
    }
 
    [Fact]
    public async Task AValidatorForTwoTypes_StillWorksThroughTheNonGenericInterface()
    {
        IValidator validator = new Multi();
 
        var result = await validator.ValidateAsync(new Child { N = "bad" });
 
        Assert.True(result.IsValid);
    }
 
    // Two IValidator<T> implementations on one class must keep compiling and running (no ambiguous default).
    private sealed class Multi : IValidator<Child>, IValidator<Parent>
    {
        public ValidationResult Validate(Child instance) => new(Array.Empty<ValidationFailure>());
        public ValidationResult Validate(Parent instance) => new(Array.Empty<ValidationFailure>());
        public ValidationResult Validate(object instance) => new(Array.Empty<ValidationFailure>());
    }
 
    private sealed class NullChildParent : AbstractValidator<Parent>
    {
        public NullChildParent() => RuleFor(p => p.C).SetValidator<Parent, Child?, Child>((_, _) => null!);
    }
 
    [Fact]
    public async Task ANullChildValidator_NamesTheProperty_OnTheAsyncPathToo()
    {
        var v = new NullChildParent();
 
        var sync = Assert.Throws<InvalidOperationException>(() => v.Validate(new Parent { C = new Child() }));
        var async = await Assert.ThrowsAsync<InvalidOperationException>(() => v.ValidateAsync(new Parent { C = new Child() }));
 
        Assert.Contains("'C'", sync.Message);
        Assert.Contains("'C'", async.Message);
    }
}