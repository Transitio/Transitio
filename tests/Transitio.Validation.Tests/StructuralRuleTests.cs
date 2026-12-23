using Transitio.Assertions;
 
namespace Transitio.Validation.Tests;
 
public class Address
{
    public string? City { get; set; }
    public string? Zip { get; set; }
}
 
public class OrderLine
{
    public string? Sku { get; set; }
    public int Quantity { get; set; }
}
 
public class Order
{
    public string? Coupon { get; set; }
    public bool IsGift { get; set; }
    public Address? Shipping { get; set; }
    public List<OrderLine>? Lines { get; set; }
    public string[]? Tags { get; set; }
}
 
public class AddressValidator : AbstractValidator<Address>
{
    public AddressValidator()
    {
        RuleFor(a => a.City).NotEmpty().WithErrorCode("CityRequired");
        RuleFor(a => a.Zip).MinimumLength(5);
    }
}
 
public class OrderLineValidator : AbstractValidator<OrderLine>
{
    public OrderLineValidator()
    {
        RuleFor(l => l.Sku).NotEmpty();
        RuleFor(l => l.Quantity).GreaterThan(0);
    }
}
 
public class ConditionalTests
{
    private sealed class V : AbstractValidator<Order>
    {
        public V(Action<V> configure) => configure(this);
        public IRuleBuilder<Order, TP> For<TP>(System.Linq.Expressions.Expression<Func<Order, TP>> e) => RuleFor(e);
        public IRuleBuilder<Order, TE> Each<TE>(System.Linq.Expressions.Expression<Func<Order, IEnumerable<TE>>> e) => RuleForEach(e);
        public void WhenBlock(Func<Order, bool> c, Action a) => When(c, a);
        public void UnlessBlock(Func<Order, bool> c, Action a) => Unless(c, a);
    }
 
    [Fact]
    public void When_RunsTheRuleOnlyWhenTheConditionHolds()
    {
        var v = new V(x => x.For(o => o.Coupon).NotEmpty().When(o => o.IsGift));
 
        v.Validate(new Order { IsGift = false }).IsValid.Should().BeTrue();
        v.Validate(new Order { IsGift = true }).Errors.Should().HaveCount(1);
    }
 
    [Fact]
    public void Unless_RunsTheRuleOnlyWhenTheConditionIsFalse()
    {
        var v = new V(x => x.For(o => o.Coupon).NotEmpty().Unless(o => o.IsGift));
 
        v.Validate(new Order { IsGift = true }).IsValid.Should().BeTrue();
        v.Validate(new Order { IsGift = false }).IsValid.Should().BeFalse();
    }
 
    [Fact]
    public void When_AppliesToTheWholeChain_RegardlessOfPosition()
    {
        var v = new V(x => x.For(o => o.Coupon).When(o => o.IsGift).NotEmpty().MinimumLength(3));
 
        v.Validate(new Order { IsGift = false }).IsValid.Should().BeTrue();
        v.Validate(new Order { IsGift = true, Coupon = "" }).Errors.Should().HaveCount(2); // both validators ran
    }
 
    [Fact]
    public void MultipleConditions_AllMustHold()
    {
        var v = new V(x => x.For(o => o.Coupon).NotEmpty().When(o => o.IsGift).Unless(o => o.Tags != null));
 
        v.Validate(new Order { IsGift = true }).IsValid.Should().BeFalse();
        v.Validate(new Order { IsGift = true, Tags = new[] { "x" } }).IsValid.Should().BeTrue();
        v.Validate(new Order { IsGift = false }).IsValid.Should().BeTrue();
    }
 
    [Fact]
    public void When_IsEvaluatedBeforeThePropertyIsRead_SoItGuardsANullParent()
    {
        var v = new V(x => x.For(o => o.Shipping!.City).NotEmpty().When(o => o.Shipping != null));
 
        v.Validate(new Order { Shipping = null }).IsValid.Should().BeTrue();   // would NRE if the property were read first
        v.Validate(new Order { Shipping = new Address() }).IsValid.Should().BeFalse();
    }
 
    [Fact]
    public void WhenBlock_GroupsRules_AndSupportsNesting()
    {
        var v = new V(x => x.WhenBlock(o => o.IsGift, () =>
        {
            x.For(o => o.Coupon).NotEmpty();
            x.WhenBlock(o => o.Tags != null, () => x.For(o => o.Shipping).NotNull());
        }));
 
        v.Validate(new Order()).IsValid.Should().BeTrue();
        v.Validate(new Order { IsGift = true }).Errors.Should().HaveCount(1);                       // coupon only
        v.Validate(new Order { IsGift = true, Tags = new string[0] }).Errors.Should().HaveCount(2); // coupon + shipping
        v.Validate(new Order { IsGift = false, Tags = new string[0] }).IsValid.Should().BeTrue();   // outer condition false
    }
 
    [Fact]
    public void RulesDeclaredAfterABlock_AreNotConditional()
    {
        var v = new V(x =>
        {
            x.WhenBlock(o => false, () => x.For(o => o.Coupon).NotEmpty());
            x.For(o => o.Coupon).NotNull();
        });
 
        v.Validate(new Order()).Errors.Should().HaveCount(1);
    }
 
    [Fact]
    public void WhenBlock_RestoresTheConditionStack_EvenWhenTheBodyThrows()
    {
        var v = new V(x =>
        {
            try { x.WhenBlock(o => false, () => throw new InvalidOperationException()); } catch (InvalidOperationException) { }
            x.For(o => o.Coupon).NotNull();
        });
 
        v.Validate(new Order()).IsValid.Should().BeFalse();
    }
 
    [Fact]
    public void UnlessBlock_InvertsTheCondition()
    {
        var v = new V(x => x.UnlessBlock(o => o.IsGift, () => x.For(o => o.Coupon).NotEmpty()));
 
        v.Validate(new Order { IsGift = true }).IsValid.Should().BeTrue();
        v.Validate(new Order { IsGift = false }).IsValid.Should().BeFalse();
    }
 
    [Fact]
    public void Conditions_RejectNull()
    {
        var v = new V(_ => { });
        var b = v.For(o => o.Coupon);
        Assert.Throws<ArgumentNullException>(() => b.When(null!));
        Assert.Throws<ArgumentNullException>(() => b.Unless(null!));
        Assert.Throws<ArgumentNullException>(() => v.WhenBlock(null!, () => { }));
        Assert.Throws<ArgumentNullException>(() => v.WhenBlock(_ => true, null!));
        Assert.Throws<ArgumentNullException>(() => v.UnlessBlock(null!, () => { }));
    }
 
    [Fact]
    public void RuleForEach_ReportsEachFailingElement_WithItsIndex()
    {
        var v = new V(x => x.Each(o => o.Tags!).NotEmpty());
 
        var result = v.Validate(new Order { Tags = new[] { "a", "", "b", "" } });
 
        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(new[] { "Tags[1]", "Tags[3]" });
        result.Errors[0].ErrorMessage.Should().Be("'Tags' must not be empty."); // message names the property, PropertyName carries the index
    }
 
    [Fact]
    public void RuleForEach_NullOrEmptyCollection_ProducesNoFailures()
    {
        var v = new V(x => x.Each(o => o.Tags!).NotEmpty());
 
        v.Validate(new Order { Tags = null }).IsValid.Should().BeTrue();
        v.Validate(new Order { Tags = new string[0] }).IsValid.Should().BeTrue();
    }
 
    [Fact]
    public void RuleForEach_CascadeStopsPerElement_NotAcrossElements()
    {
        var v = new V(x => x.Each<string?>(o => o.Tags!).Cascade(CascadeMode.StopOnFirstFailure).NotEmpty().MinimumLength(3));
 
        var result = v.Validate(new Order { Tags = new[] { "", "ab" } });
 
        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(new[] { "Tags[0]", "Tags[1]" });
        result.Errors.Should().HaveCount(2);  // "" fails NotEmpty only (stopped); "ab" fails MinimumLength
    }
 
    [Fact]
    public void RuleForEach_RespectsWhen()
    {
        var v = new V(x => x.Each(o => o.Tags!).NotEmpty().When(o => o.IsGift));
 
        v.Validate(new Order { IsGift = false, Tags = new[] { "" } }).IsValid.Should().BeTrue();
        v.Validate(new Order { IsGift = true, Tags = new[] { "" } }).IsValid.Should().BeFalse();
    }
 
    [Fact]
    public void RuleForEach_AcceptsAListTypedProperty_AndRejectsNonMemberExpressions()
    {
        var ok = new V(x => x.Each(o => o.Lines!).NotNull());   // List<OrderLine> -> IEnumerable<OrderLine>
        ok.Validate(new Order { Lines = new() { null! } }).Errors[0].PropertyName.Should().Be("Lines[0]");
 
        Assert.Throws<ArgumentException>(() => new V(x => x.Each(o => o.Lines!.Select(l => l.Sku))));
    }
}
 
public class SetValidatorTests
{
    private sealed class OrderValidator : AbstractValidator<Order>
    {
        public OrderValidator()
        {
            RuleFor(o => o.Shipping).NotNull().SetValidator(new AddressValidator());
            RuleForEach(o => o.Lines!).SetValidator(new OrderLineValidator());
        }
    }
 
    [Fact]
    public void ChildFailures_AreReportedUnderTheParentPropertyPath()
    {
        var result = new OrderValidator().Validate(new Order { Shipping = new Address { City = "", Zip = "12" } });
 
        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(new[] { "Shipping.City", "Shipping.Zip" });
        result.Errors.First(e => e.PropertyName == "Shipping.City").ErrorCode.Should().Be("CityRequired");
        result.Errors.First(e => e.PropertyName == "Shipping.City").ErrorMessage.Should().Be("'City' must not be empty.");
        result.Errors.First(e => e.PropertyName == "Shipping.Zip").AttemptedValue.Should().Be("12");
    }
 
    [Fact]
    public void ValidChild_ProducesNoFailures()
    {
        new OrderValidator().Validate(new Order { Shipping = new Address { City = "Oslo", Zip = "12345" } })
            .IsValid.Should().BeTrue();
    }
 
    [Fact]
    public void NullChild_IsSkipped_UnlessNotNullIsAlsoDeclared()
    {
        var onlyChild = new ConfigurableOrder(v => v.RuleFor(o => o.Shipping).SetValidator(new AddressValidator()));
        onlyChild.Validate(new Order()).IsValid.Should().BeTrue();
 
        var result = new OrderValidator().Validate(new Order());
        result.Errors.Should().HaveCount(1);
        result.Errors[0].PropertyName.Should().Be("Shipping");
    }
 
    [Fact]
    public void RuleForEach_WithSetValidator_UsesIndexedPaths()
    {
        var result = new OrderValidator().Validate(new Order
        {
            Shipping = new Address { City = "Oslo", Zip = "12345" },
            Lines = new()
            {
                new OrderLine { Sku = "A", Quantity = 1 },
                new OrderLine { Sku = "", Quantity = 0 },
            },
        });
 
        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(new[] { "Lines[1].Sku", "Lines[1].Quantity" });
    }
 
    [Fact]
    public void NestedChildren_ComposeThePath()
    {
        var customer = new ConfigurableOrder(v => v.RuleFor(o => o.Shipping).SetValidator(new AddressValidator()));
        var wrapper = new WrapperValidator(customer);
 
        var result = wrapper.Validate(new Wrapper { Order = new Order { Shipping = new Address() } });
 
        result.Errors.Select(e => e.PropertyName).Should().Contain("Order.Shipping.City");
    }
 
    [Fact]
    public void StopOnFirstFailure_StopsAfterAFailingChild()
    {
        var v = new ConfigurableOrder(x => x.RuleFor(o => o.Shipping)
            .Cascade(CascadeMode.StopOnFirstFailure)
            .SetValidator(new AddressValidator())
            .Must(_ => false, "never reached"));
 
        var result = v.Validate(new Order { Shipping = new Address() });
 
        result.Errors.Select(e => e.ErrorMessage).Should().NotContain("never reached");
        result.IsValid.Should().BeFalse();
    }
 
    [Fact]
    public void WithMessageOrErrorCode_AfterSetValidator_Throws()
    {
        var v = new ConfigurableOrder(_ => { });
        var builder = v.RuleFor(o => o.Shipping).SetValidator(new AddressValidator());
 
        Assert.Throws<InvalidOperationException>(() => builder.WithMessage("x"));
        Assert.Throws<InvalidOperationException>(() => builder.WithErrorCode("x"));
    }
 
    [Fact]
    public void ValidatorFactory_CanBeSelfReferencing()
    {
        var tree = new Node { Name = "root", Children = new() { new Node { Name = "" } } };
 
        var result = new NodeValidator().Validate(tree);
 
        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(new[] { "Children[0].Name" });
    }
 
    [Fact]
    public void SetValidator_RejectsNullArguments_AndNullFactoryResult()
    {
        var v = new ConfigurableOrder(_ => { });
        var b = v.RuleFor(o => o.Shipping);
        Assert.Throws<ArgumentNullException>(() => b.SetValidator((IValidator<Address>)null!));
        Assert.Throws<ArgumentNullException>(() => b.SetValidator((Func<Order, Address?, IValidator<Address>>)null!));
 
        var bad = new ConfigurableOrder(x => x.RuleFor(o => o.Shipping).SetValidator<Order, Address?, Address>((_, _) => null!));
        Assert.Throws<InvalidOperationException>(() => bad.Validate(new Order { Shipping = new Address() }));
    }
 
    private sealed class Wrapper { public Order? Order { get; set; } }
 
    [Fact]
    public void CyclicObjectGraph_DoesNotRecurseForever_AndReportsEachFailureOnce()
    {
        var a = new Node { Name = "" };
        var b = new Node { Name = "b", Children = new() { a } };
        a.Children = new() { b, a };   // a -> b -> a and a -> a
 
        var result = new NodeValidator().Validate(a);
 
        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(new[] { "Name" });
    }
 
    [Fact]
    public void SharedInstance_ReachedByTwoPaths_IsValidatedOnBothPaths()
    {
        var shared = new Node { Name = "" };
        var root = new Node { Name = "root", Children = new() { shared, shared } };
 
        var result = new NodeValidator().Validate(root);
 
        result.Errors.Select(e => e.PropertyName).Should()
            .BeEquivalentTo(new[] { "Children[0].Name", "Children[1].Name" });
    }
 
    private sealed class WrapperValidator : AbstractValidator<Wrapper>
    {
        public WrapperValidator(IValidator<Order> inner) => RuleFor(w => w.Order).SetValidator(inner);
    }
 
    private sealed class Node
    {
        public string? Name { get; set; }
        public List<Node>? Children { get; set; }
    }
 
    private sealed class NodeValidator : AbstractValidator<Node>
    {
        public NodeValidator()
        {
            RuleFor(n => n.Name).NotEmpty();
            RuleForEach(n => n.Children!).SetValidator((_, _) => this);
        }
    }
 
    private sealed class ConfigurableOrder : AbstractValidator<Order>
    {
        public ConfigurableOrder(Action<ConfigurableOrder> configure) => configure(this);
        public new IRuleBuilder<Order, TP> RuleFor<TP>(System.Linq.Expressions.Expression<Func<Order, TP>> e) => base.RuleFor(e);
    }
}