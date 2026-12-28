using Transitio.Mapper;
 
namespace Transitio.Mapper.Tests;
 
// Regression tests for defects found while reviewing constructor mapping.
public class ConstructorMappingReviewTests
{
    public class S { public int Id { get; set; } public string? Name { get; set; } }
    public record Rec(int Id, string? Name);
 
    public class PrivOnly
    {
        private PrivOnly() { }
        public int Id { get; set; }
        public string? Name { get; set; }
    }
 
    public class PrivAndPublic
    {
        private PrivAndPublic() { }
        public PrivAndPublic(int id, string? currency) { Id = id; Currency = currency; }
        public int Id { get; set; }
        public string? Currency { get; set; }
        public string? Name { get; set; }
    }
 
    public class Animal { public string? Name { get; set; } }
    public class Dog : Animal { }
    public class AnimalDto { public string? Name { get; set; } }
    public class Owner { public Animal? Pet { get; set; } public IEnumerable<Animal> Pets { get; set; } = new List<Animal>(); }
    public record OwnerRec(AnimalDto? Pet, List<AnimalDto> Pets);
 
    public class BaseA { public string? Name { get; set; } }
    public class BaseB : BaseA { }
    public class DerivedSrc : BaseB { public int Id { get; set; } }
    public class TargetA { public string? Name { get; set; } }
    public class TargetB : TargetA { }
    public class DerivedCtor : TargetB { public DerivedCtor(string? name) { Name = name; } }
 
    public enum Col { Red, Blue }
    public record EnumDefault(int Id, Col? Color = Col.Blue);
 
    public struct St { public int Id { get; set; } public string? Name { get; set; } public int Extra { get; set; } }
 
    public class BothCtors
    {
        public BothCtors() { }
        public BothCtors(string title) { Title = title; }
        public string? Title { get; set; }
    }
 
    private static IMapper Build(Action<TransitioConfigBuilder> configure) => new TransitioMapperConfiguration(configure).BuildMapper();
 
    [Fact]
    public void Using_ReplacesTheWholeMapping_EvenWhenTheDestinationNeedsAConstructor()
    {
        var mapper = Build(c => c.CreateMap<S, Rec>().Using(s => new Rec(s.Id + 100, "using")));
 
        var result = mapper.Map<Rec>(new S { Id = 1, Name = "n" });
 
        Assert.Equal(new Rec(101, "using"), result);
    }
 
    [Fact]
    public void Using_ForADestinationWithNoSatisfiableConstructor_StillWorks()
    {
        var mapper = Build(c => c.CreateMap<S, Money>().Using(s => new Money(s.Id)));
 
        Assert.Equal(5, mapper.Map<Money>(new S { Id = 5 }).Amount);
    }
 
    public class Money { public Money(int amount, string currencyCode) { Amount = amount; CurrencyCode = currencyCode; } public Money(int amount) : this(amount, "EUR") { } public int Amount { get; } public string CurrencyCode { get; } }
 
    [Fact]
    public void ANonPublicParameterlessConstructor_StillMapsLikeBefore()
    {
        var mapper = Build(c => c.CreateMap<S, PrivOnly>());
 
        var result = mapper.Map<PrivOnly>(new S { Id = 3, Name = "n" });
 
        Assert.Equal((3, "n"), (result.Id, result.Name));
    }
 
    [Fact]
    public void ANonPublicParameterlessConstructor_IsPreferredOverAPublicParameterizedOne_LikeBefore()
    {
        var mapper = Build(c => c.CreateMap<S, PrivAndPublic>());
 
        var result = mapper.Map<PrivAndPublic>(new S { Id = 3, Name = "n" });
 
        Assert.Equal((3, "n", (string?)null), (result.Id, result.Name, result.Currency));
    }
 
    [Fact]
    public void ANestedConstructorArgument_IsMatchedByItsDeclaredType_NotItsRuntimeType()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<Animal, AnimalDto>();
            c.CreateMap<Owner, OwnerRec>();
        });
 
        var result = mapper.Map<OwnerRec>(new Owner { Pet = new Dog { Name = "rex" }, Pets = new List<Dog> { new() { Name = "a" } } });
 
        Assert.Equal("rex", result.Pet!.Name);
        Assert.Equal("a", Assert.Single(result.Pets).Name);
    }
 
    [Fact]
    public void WithSeveralIncludes_ConstructorParametersTakeTheLastOne_LikeSettableMembers()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<BaseA, TargetA>().ForMember(d => d.Name, o => o.MapFrom(s => "first"));
            c.CreateMap<BaseB, TargetB>().ForMember(d => d.Name, o => o.MapFrom(s => "second"));
            c.CreateMap<DerivedSrc, DerivedCtor>().Include<BaseA, TargetA>().Include<BaseB, TargetB>();
        });
 
        Assert.Equal("second", mapper.Map<DerivedCtor>(new DerivedSrc()).Name);
    }
 
    [Fact]
    public void AnEmptyForMember_DoesNotHideAnIncludedConfiguration_ForAConstructorParameter()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<BaseA, TargetA>().ForMember(d => d.Name, o => o.MapFrom(s => "base"));
            c.CreateMap<DerivedSrc, DerivedCtor>().Include<BaseA, TargetA>().ForMember(d => d.Name, o => { });
        });
 
        Assert.Equal("base", mapper.Map<DerivedCtor>(new DerivedSrc { Name = "src" }).Name);
    }
 
    [Fact]
    public void ANullableEnumParameterDefault_IsConverted()
    {
        var mapper = Build(c => c.CreateMap<S, EnumDefault>());
 
        var result = mapper.Map<EnumDefault>(new S { Id = 1 });
 
        Assert.Equal(Col.Blue, result.Color);
    }
 
    [Fact]
    public void ConstructUsing_OnAValueType_IsRefused()
    {
        var e = Assert.Throws<InvalidOperationException>(() =>
            Build(c => c.CreateMap<S, St>().ConstructUsing(s => new St { Extra = 9 })));
 
        Assert.Contains("value type", e.Message);
    }
 
    [Fact]
    public void ForCtorParam_OnADestinationWithAParameterlessConstructor_IsRefused()
    {
        var e = Assert.Throws<InvalidOperationException>(() =>
            Build(c => c.CreateMap<S, BothCtors>().ForCtorParam("title", o => o.MapFrom(s => "T"))));
 
        Assert.Contains("parameterless", e.Message);
    }
 
    public class SelfSummary { public int Id { get; set; } }
    public class SelfSummary2 { public int Id { get; set; } }
    public record SelfRec(int Id, SelfSummary Summary);
    public record SelfRec2(int Id, SelfSummary A, SelfSummary2 B);
 
    [Fact]
    public void ACtorParameter_MappedFromTheSourceItself_ReturnsTheRightTypes()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<S, SelfSummary>();
            c.CreateMap<S, SelfSummary2>();
            c.CreateMap<S, SelfRec>().ForCtorParam("summary", o => o.MapFrom(s => s));
            c.CreateMap<S, SelfRec2>()
                .ForCtorParam("a", o => o.MapFrom(s => s))
                .ForCtorParam("b", o => o.MapFrom(s => s));
        });
 
        var one = mapper.Map<SelfRec>(new S { Id = 7 });
        var two = mapper.Map<SelfRec2>(new S { Id = 8 });
 
        Assert.Equal(7, one.Summary.Id);
        Assert.Equal(8, two.A.Id);
        Assert.Equal(8, two.B.Id);
    }
 
    // ---- the cycle cache is per destination type
 
    public class CyOrder { public int Id { get; set; } public CyCustomer? Customer { get; set; } }
    public class CyCustomer { public List<CyOrder> Orders { get; set; } = new(); }
    public class OrderDto2 { public int Id { get; set; } public CustomerSummary2? Customer { get; set; } }
    public class CustomerSummary2 { public List<OrderSummary2> Orders { get; set; } = new(); }
    public class OrderSummary2 { public int Id { get; set; } public CustomerDto2? Customer { get; set; } }
    public class CustomerDto2 { public List<OrderDto2> Orders { get; set; } = new(); }
 
    [Fact]
    public void ACycleAlternatingBetweenTwoDestinationTypes_Terminates()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<CyOrder, OrderDto2>();
            c.CreateMap<CyCustomer, CustomerSummary2>();
            c.CreateMap<CyOrder, OrderSummary2>();
            c.CreateMap<CyCustomer, CustomerDto2>();
        });
        var customer = new CyCustomer();
        var order = new CyOrder { Id = 1, Customer = customer };
        customer.Orders.Add(order);
 
        var dto = mapper.Map<OrderDto2>(order);
 
        Assert.Same(dto, dto.Customer!.Orders[0].Customer!.Orders[0]);
    }
 
    public class Par { public List<Chi> Children { get; set; } = new(); }
    public class Chi { public Par? Parent { get; set; } public Par? Owner { get; set; } }
    public class ParDto { public List<ChiDto> Children { get; set; } = new(); }
    public class ParSum { public int Dummy { get; set; } }
    public class ChiDto { public ParSum? Parent { get; set; } public ParDto? Owner { get; set; } }
 
    [Fact]
    public void ASourceMappedToTwoDestinationTypes_KeepsEachResult_ForCycleDetection()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<Par, ParDto>();
            c.CreateMap<Par, ParSum>();
            c.CreateMap<Chi, ChiDto>();
        });
        var p = new Par();
        p.Children.Add(new Chi { Parent = p, Owner = p });
 
        var root = mapper.Map<ParDto>(p);
 
        Assert.Same(root, root.Children[0].Owner);
    }
 
    // ---- a back-reference typed as an interface / base class gets the parent being built
 
    public class BrP { public List<BrK> Kids { get; set; } = new(); }
    public class BrK { public BrP? Parent { get; set; } }
    public interface IBrPDto { }
    public abstract class BrPBase { }
    public class BrPDto : BrPBase, IBrPDto { public List<BrKDto> Kids { get; set; } = new(); }
    public class BrKDto { public IBrPDto? Parent { get; set; } }
    public class BrKDtoBase { public BrPBase? Parent { get; set; } }
    public class BrPDtoB : BrPBase { public List<BrKDtoBase> Kids { get; set; } = new(); }
 
    [Fact]
    public void ABackReferenceTypedAsAnInterfaceOrBase_GetsTheParentBeingBuilt()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<BrP, BrPDto>();
            c.CreateMap<BrP, IBrPDto>();
            c.CreateMap<BrP, BrPBase>();
            c.CreateMap<BrK, BrKDto>();
            c.CreateMap<BrP, BrPDtoB>();
            c.CreateMap<BrK, BrKDtoBase>();
        });
        var p = new BrP();
        p.Kids.Add(new BrK { Parent = p });
 
        var viaInterface = mapper.Map<BrPDto>(p);
        var viaBase = mapper.Map<BrPDtoB>(p);
 
        Assert.Same(viaInterface, viaInterface.Kids[0].Parent);
        Assert.Same(viaBase, viaBase.Kids[0].Parent);
    }
}