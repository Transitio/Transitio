using Microsoft.Extensions.DependencyInjection;
using Transitio.Assertions;
 
namespace Transitio.Validation.Tests;
 
public class StructuralEdgeCaseTests
{
    private class Base { public string? Name { get; set; } }
    private sealed class Derived : Base { }
    private sealed class BaseValidator : AbstractValidator<Base> { public BaseValidator() => RuleFor(b => b.Name).NotEmpty(); }
    private sealed class Holder
    {
        public Derived? Item { get; set; }
        public int?[]? Numbers { get; set; }
        public int[]? Ints { get; set; }
        public IEnumerable<string>? Lazy { get; set; }
    }
    private sealed class Probe : AbstractValidator<Holder>
    {
        public Probe(Action<Probe> c) => c(this);
        public new IRuleBuilder<Holder, TP> RuleFor<TP>(System.Linq.Expressions.Expression<Func<Holder, TP>> e) => base.RuleFor(e);
        public new IRuleBuilder<Holder, TE> RuleForEach<TE>(System.Linq.Expressions.Expression<Func<Holder, IEnumerable<TE>>> e) => base.RuleForEach(e);
    }
 
    [Fact]
    public void ContravariantChildValidator_BaseValidatorOnDerivedProperty()
    {
        var v = new Probe(p => p.RuleFor(h => h.Item!).SetValidator(new BaseValidator()));
        var r = v.Validate(new Holder { Item = new Derived() });
        r.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(new[] { "Item.Name" });
    }
 
    [Fact]
    public void NullableValueElements_NullIsSeenByElementRules()
    {
        var v = new Probe(p => p.RuleForEach(h => h.Numbers!).NotNull());
        var r = v.Validate(new Holder { Numbers = new int?[] { 1, null, 3 } });
        r.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(new[] { "Numbers[1]" });
    }
 
    [Fact]
    public void ValueTypeElements_WorkWithComparisons()
    {
        var v = new Probe(p => p.RuleForEach(h => h.Ints!).GreaterThan(0));
        var r = v.Validate(new Holder { Ints = new[] { 1, -1, 0 } });
        r.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(new[] { "Ints[1]", "Ints[2]" });
        r.Errors[0].AttemptedValue.Should().Be(-1);
    }
 
    [Fact]
    public void SharedValidator_IsSafeAcrossParallelCalls()
    {
        var v = new Probe(p => p.RuleForEach(h => h.Ints!).GreaterThan(0));
        var failures = new System.Collections.Concurrent.ConcurrentBag<int>();
        Parallel.For(0, 2000, i =>
        {
            var r = v.Validate(new Holder { Ints = new[] { 1, -1, i % 3 } });
            failures.Add(r.Errors.Count);
        });
        failures.Count(c => c < 1 || c > 2).Should().Be(0);
    }
 
    [Fact]
    public void ThrowingLazyCollection_PropagatesTheException_NotSwallowed()
    {
        static IEnumerable<string> Boom() { yield return "ok"; throw new InvalidOperationException("boom"); }
        var v = new Probe(p => p.RuleForEach(h => h.Lazy!).NotEmpty());
        Assert.Throws<InvalidOperationException>(() => v.Validate(new Holder { Lazy = Boom() }));
    }
 
    [Fact]
    public void DiScan_StillRegistersOnlyParameterlessValidators_AndResolvesNested()
    {
        var provider = new ServiceCollection().AddTransitioValidation(typeof(StructuralEdgeCaseTests).Assembly).BuildServiceProvider();
        provider.GetRequiredService<IValidator<Address>>().Validate(new Address()).IsValid.Should().BeFalse();
        provider.GetRequiredService<IValidator<OrderLine>>().Should().NotBeNull();
    }
 
    [Fact]
    public void FailureOrder_FollowsRuleDeclarationThenElementOrder()
    {
        var v = new Probe(p =>
        {
            p.RuleForEach(h => h.Ints!).GreaterThan(0);
            p.RuleFor(h => h.Item!).NotNull();
        });
        var r = v.Validate(new Holder { Ints = new[] { -1, -2 } });
        r.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(new[] { "Ints[0]", "Ints[1]", "Item" });
        r.Errors.Select(e => e.PropertyName).First().Should().Be("Ints[0]");
    }
 
    [Fact]
    public void WithMessage_StillTargetsTheLastValidator_WhenWhenIsInterleaved()
    {
        var v = new Probe(p => p.RuleFor(h => h.Item!).NotNull().When(h => true).WithMessage("custom").WithErrorCode("X"));
        var e = v.Validate(new Holder()).Errors.Single();
        e.ErrorMessage.Should().Be("custom");
        e.ErrorCode.Should().Be("X");
    }
}