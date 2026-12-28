using Transitio.Mapper;
using Xunit;
 
namespace Transitio.Mapper.Tests;
 
public class ConstructorMappingInteractionTests
{
    public class Src { public int Id { get; set; } public string? Name { get; set; } public string? Notes { get; set; } }
    public record PosRecord(int Id, string Name);
    public class Labeled { public Labeled(int id, string label) { Id = id; Title = label; } public int Id { get; } public string Title { get; } }
    public class NeedsUnknown { public NeedsUnknown(int id, string unknownThing) { } public int Id { get; } }
    public class Ambiguous { public Ambiguous(int id) { } public Ambiguous(string name) { } }
    public class Mutable { public string? Name { get; set; } public string? Notes { get; set; } = "initial"; }
    public record WithNotes(int Id) { public string? Notes { get; init; } = "initial"; public string? Name { get; init; } }
 
    private static TransitioMapperConfiguration Config(Action<TransitioConfigBuilder> cfg, bool ignoreNull = false)
        => new(b => { if (ignoreNull) b.SetIgnoreNullValues(true); cfg(b); });
 
    private static IMapper Build(Action<TransitioConfigBuilder> cfg, bool ignoreNull = false) => Config(cfg, ignoreNull).BuildMapper();
 
    // ---- AssertConfigurationIsValid / ValidateConfiguration
 
    [Fact]
    public void Validation_AcceptsAConstructorBuiltMap_IncludingAReadOnlyMemberFilledByAnUnrelatedParameter()
    {
        // Labeled.Title has no source member and no setter; the 'label' parameter fills it. That is fine.
        var config = Config(c => c.CreateMap<Src, Labeled>().ForCtorParam("label", o => o.MapFrom(s => s.Name!)));
        config.AssertConfigurationIsValid();
    }
 
    [Fact]
    public void Validation_ReportsAnUnsatisfiableConstructor_WithTheParameterName()
    {
        var config = Config(c => c.CreateMap<Src, NeedsUnknown>());
        var ex = Assert.Throws<InvalidOperationException>(config.AssertConfigurationIsValid);
        Assert.Contains("unknownThing", ex.Message);
    }
 
    [Fact]
    public void Validation_ReportsAmbiguousConstructors()
    {
        var config = Config(c => c.CreateMap<Src, Ambiguous>());
        var ex = Assert.Throws<InvalidOperationException>(config.AssertConfigurationIsValid);
        Assert.Contains("ConstructUsing", ex.Message);
    }
 
    [Fact]
    public void ValidateConfiguration_FailsFast_ForAnUnsatisfiableConstructor()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Config(c => { c.ValidateConfiguration(); c.CreateMap<Src, NeedsUnknown>(); }));
        Assert.Contains("unknownThing", ex.Message);
    }
 
    [Fact]
    public void Validation_TreatsConstructUsingAsSatisfied()
    {
        Config(c => c.CreateMap<Src, NeedsUnknown>().ConstructUsing(s => new NeedsUnknown(s.Id, "x")))
            .AssertConfigurationIsValid();
    }
 
    // ---- cycles
 
    public class NodeSrc { public string Name { get; set; } = ""; public NodeSrc? Next { get; set; } }
    public record NodeDto(string Name, NodeDto? Next);
 
    [Fact]
    public void ACycleThroughAConstructorParameter_FailsWithAClearError_NotAStackOverflow()
    {
        var node = new NodeSrc { Name = "a" };
        node.Next = node;
 
        var ex = Assert.Throws<InvalidOperationException>(() => Build(c => c.CreateMap<NodeSrc, NodeDto>()).Map<NodeDto>(node));
        Assert.Contains("constructor", ex.Message);
        Assert.Contains("ConstructUsing", ex.Message);
    }
 
    [Fact]
    public void ATwoStepCycleThroughConstructorParameters_AlsoFails()
    {
        var a = new NodeSrc { Name = "a" };
        var b = new NodeSrc { Name = "b", Next = a };
        a.Next = b;
 
        Assert.Throws<InvalidOperationException>(() => Build(c => c.CreateMap<NodeSrc, NodeDto>()).Map<NodeDto>(a));
    }
 
    [Fact]
    public void ANonCyclicChain_ThroughConstructorParameters_Works()
    {
        var chain = new NodeSrc { Name = "a", Next = new NodeSrc { Name = "b", Next = new NodeSrc { Name = "c" } } };
        var dto = Build(c => c.CreateMap<NodeSrc, NodeDto>()).Map<NodeDto>(chain);
        Assert.Equal("c", dto.Next!.Next!.Name);
        Assert.Null(dto.Next.Next.Next);
    }
 
    [Fact]
    public void TheSameSourceObjectUsedTwice_IsNotMistakenForACycle()
    {
        var shared = new Child { Name = "shared" };
        var dto = Build(c =>
        {
            c.CreateMap<Child, ChildDto>();
            c.CreateMap<Pair, PairDto>();
        }).Map<PairDto>(new Pair { Left = shared, Right = shared });
 
        Assert.Equal("shared", dto.Left.Name);
        Assert.Same(dto.Left, dto.Right);   // one mapped instance per source object, as elsewhere in the mapper
    }
 
    public class Child { public string Name { get; set; } = ""; }
    public record ChildDto(string Name);
    public class Pair { public Child Left { get; set; } = new(); public Child Right { get; set; } = new(); }
    public record PairDto(ChildDto Left, ChildDto Right);
 
    public class ParentSrc { public string Name { get; set; } = ""; public List<KidSrc> Kids { get; set; } = new(); }
    public class KidSrc { public string Name { get; set; } = ""; public ParentSrc? Parent { get; set; } }
    public class ParentDto { public ParentDto(string name) { Name = name; } public string Name { get; } public List<KidDto> Kids { get; set; } = new(); }
    public class KidDto { public string Name { get; set; } = ""; public ParentDto? Parent { get; set; } }
 
    [Fact]
    public void ACycleThroughSettableMembers_StillWorks_OnAConstructorBuiltRoot()
    {
        var parent = new ParentSrc { Name = "p" };
        parent.Kids.Add(new KidSrc { Name = "k1", Parent = parent });
        parent.Kids.Add(new KidSrc { Name = "k2", Parent = parent });
 
        var dto = Build(c =>
        {
            c.CreateMap<KidSrc, KidDto>();
            c.CreateMap<ParentSrc, ParentDto>();
        }).Map<ParentDto>(parent);
 
        Assert.Equal(2, dto.Kids.Count);
        Assert.Same(dto, dto.Kids[0].Parent);
        Assert.Same(dto, dto.Kids[1].Parent);
    }
 
    // ---- ReverseMap / Include
 
    [Fact]
    public void ReverseMap_FromAConstructorBuiltDestination_BuildsTheSourceBack()
    {
        var mapper = Build(c => c.CreateMap<Src, PosRecord>().ReverseMap());
        var back = mapper.Map<Src>(new PosRecord(3, "Zed"));
        Assert.Equal(3, back.Id);
        Assert.Equal("Zed", back.Name);
    }
 
    [Fact]
    public void ReverseMap_ToAConstructorBuiltType_IsPlannedOnItsOwn()
    {
        var mapper = Build(c => c.CreateMap<PosRecord, Src>().ReverseMap());   // reverse: Src -> PosRecord
        var dto = mapper.Map<PosRecord>(new Src { Id = 4, Name = "Q" });
        Assert.Equal(new PosRecord(4, "Q"), dto);
    }
 
    public class BaseSrc { public string Name { get; set; } = ""; }
    public class ChildSrc : BaseSrc { public int Age { get; set; } }
    public record BaseRec(string Name);
    public record ChildRec(string Name, int Age) : BaseRec(Name);
 
    [Fact]
    public void IncludedBaseMap_ForMember_IsVisibleToAConstructorParameter()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<BaseSrc, BaseRec>().ForMember(d => d.Name, o => o.MapFrom(s => "base:" + s.Name));
            c.CreateMap<ChildSrc, ChildRec>().Include<BaseSrc, BaseRec>();
        });
 
        var dto = mapper.Map<ChildRec>(new ChildSrc { Name = "n", Age = 9 });
 
        Assert.Equal("base:n", dto.Name);
        Assert.Equal(9, dto.Age);
    }
 
    // ---- concurrency
 
    [Fact]
    public void ConcurrentFirstMaps_BuildOneWorkingPlan()
    {
        var mapper = Build(c => c.CreateMap<Src, PosRecord>());
        var results = new PosRecord[200];
 
        Parallel.For(0, results.Length, i => results[i] = mapper.Map<PosRecord>(new Src { Id = i, Name = "n" + i }));
 
        for (var i = 0; i < results.Length; i++)
            Assert.Equal(new PosRecord(i, "n" + i), results[i]);
    }
 
    // ---- ForMember results must survive SetIgnoreNullValues (map-into-existing semantics)
 
    [Fact]
    public void ForMemberResult_IsNotClobbered_BySetIgnoreNullValues_WhenMappingIntoAnExistingInstance()
    {
        var mapper = Build(c => c.CreateMap<Src, Mutable>().ForMember(d => d.Name, o => o.MapFrom(s => "custom")), ignoreNull: true);
 
        var result = mapper.Map(new Src { Name = null }, new Mutable { Name = "old" });
 
        Assert.Equal("custom", result.Name);
    }
 
    [Fact]
    public void ForMemberResult_IsNotClobbered_BySetIgnoreNullValues_OnAConstructorBuiltDestination()
    {
        var mapper = Build(c => c.CreateMap<Src, WithNotes>().ForMember(d => d.Name, o => o.MapFrom(s => "custom")), ignoreNull: true);
 
        var dto = mapper.Map<WithNotes>(new Src { Id = 1, Name = null });
 
        Assert.Equal("custom", dto.Name);
    }
 
    // ---- bound members stay untouched by later pipeline steps; selection details
 
    public class Normalizing { public Normalizing(string name) { Name = name.Trim().ToUpperInvariant(); } public string Name { get; set; } }
 
    [Fact]
    public void ForMemberResult_ForABoundMember_FeedsTheConstructorOnly_AndIsNotApplied_Again()
    {
        // The ForMember value goes into the constructor, which normalizes it; applying ForMember again after
        // construction would overwrite "X" with the raw "  x  ".
        var dto = Build(c => c.CreateMap<Src, Normalizing>().ForMember(d => d.Name, o => o.MapFrom(s => "  x  ")))
            .Map<Normalizing>(new Src { Name = "ignored" });
        Assert.Equal("X", dto.Name);
    }
 
    public struct Money { public Money(int unrelatedParameterName) { Amount = unrelatedParameterName; } public int Amount { get; set; } }
    public class MoneySrc { public int Amount { get; set; } }
 
    [Fact]
    public void AStructWithAParameterizedConstructor_KeepsUsingItsImplicitDefaultConstructor()
    {
        // The only declared constructor cannot be satisfied (no source member 'unrelatedParameterName'); a
        // struct does not need it, so the existing path must still work.
        var money = Build(c => c.CreateMap<MoneySrc, Money>()).Map<Money>(new MoneySrc { Amount = 5 });
        Assert.Equal(5, money.Amount);
    }
 
    public class Customer { public string Name { get; set; } = ""; }
    public class TwoShapes
    {
        public TwoShapes(int id) { Used = "id"; }
        public TwoShapes(int id, Customer name) { Used = "id+customer"; }
        public string Used { get; }
    }
 
    [Fact]
    public void AConstructorWhoseParameterTypeCannotBeFed_IsNotUsable_SoTheOtherOneIsChosen()
    {
        // Src.Name is a string; the 2-parameter constructor wants a Customer and no map exists.
        var dto = Build(c => c.CreateMap<Src, TwoShapes>()).Map<TwoShapes>(new Src { Id = 1, Name = "n" });
        Assert.Equal("id", dto.Used);
    }
 
    public class OnlyBadShape { public OnlyBadShape(int id, Customer name) { } }
 
    [Fact]
    public void Validation_ReportsATypeMismatchedParameter()
    {
        var config = Config(c => c.CreateMap<Src, OnlyBadShape>());
        var ex = Assert.Throws<InvalidOperationException>(config.AssertConfigurationIsValid);
        Assert.Contains("name", ex.Message);
        Assert.Contains("Customer", ex.Message);
    }
 
    public class AddrSrc { public string City { get; set; } = ""; }
    public class HolderSrc { public AddrSrc? Address { get; set; } public List<AddrSrc> Others { get; set; } = new(); }
    public record AddrDto(string City);
    public class Holder
    {
        public Holder(AddrDto address, List<AddrDto> others)
        {
            Address = address with { City = address.City.ToUpperInvariant() };
            Others = others.Select(o => o with { City = o.City.ToUpperInvariant() }).ToList();
        }
 
        public AddrDto Address { get; set; }
        public List<AddrDto> Others { get; set; }
    }
 
    [Fact]
    public void ANestedObjectAndCollection_BoundByTheConstructor_AreNotReMappedOverItsResult()
    {
        var holder = Build(c =>
        {
            c.CreateMap<AddrSrc, AddrDto>();
            c.CreateMap<HolderSrc, Holder>();
        }).Map<Holder>(new HolderSrc { Address = new AddrSrc { City = "rome" }, Others = { new AddrSrc { City = "oslo" } } });
 
        Assert.Equal("ROME", holder.Address.City);
        Assert.Equal("OSLO", holder.Others[0].City);
    }
}