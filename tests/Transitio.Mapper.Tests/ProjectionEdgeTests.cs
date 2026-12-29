using System.Text.Json;
using Transitio.Mapper;
 
namespace Transitio.Mapper.Tests;
 
// Edge cases found by mutation-checking ProjectionBuilder: each test pins a behavior the first suite did not.
public class ProjectionEdgeTests
{
    public class Addr { public string? City { get; set; } }
    public class AddrDto { public string? City { get; set; } }
    public class TwoAddr { public Addr? Home { get; set; } public Addr? Work { get; set; } }
    public class TwoAddrDto { public AddrDto? Home { get; set; } public AddrDto? Work { get; set; } }
 
    public struct Point { public int X { get; set; } public int Y { get; set; } }
    public class PointDto { public int X { get; set; } public int Y { get; set; } }
    public class HasPoint { public Point Pt { get; set; } }
    public class HasPointDto { public PointDto? Pt { get; set; } }
 
    public class WithDict { public int Id { get; set; } public Dictionary<string, int>? Extras { get; set; } }
    public class WithDictDto { public int Id { get; set; } public Dictionary<string, int>? Extras { get; set; } }
 
    public class Names { public List<string> Tags { get; set; } = new(); }
    public class NamesDto { public List<string> Tags { get; set; } = new(); }
 
    public class Src { public int Id { get; set; } public string? Note { get; set; } public int Other { get; set; } public string? Name { get; set; } public int? Maybe { get; set; } public string? Title { get; set; } }
 
    public class TwoCtors
    {
        public TwoCtors(int id) { Id = id; Note = "short"; }
        public TwoCtors(int id, string? note) { Id = id; Note = note; }
        public int Id { get; }
        public string? Note { get; }
    }
 
    public class NumberCtor
    {
        public NumberCtor(int number) => Number = number;
        public int Number { get; }
    }
 
    public class CaseSrc { public int NUMBER { get; set; } public int Number { get; set; } }
 
    public class MaybeCtor
    {
        public MaybeCtor(int maybe) => Maybe = maybe;
        public int Maybe { get; }
    }
 
    public class TrimmedCtor
    {
        public TrimmedCtor(string? title) => Title = title?.Trim();
        public string? Title { get; set; }
    }
 
    public class ObjectDto { public object? Name { get; set; } }
 
    public class Converter : ITypeConverter<Src, SrcDto> { public SrcDto Convert(Src source, IMappingContext context) => new(); }
    public class SrcDto { public int Id { get; set; } }
 
    public class BaseA { public string? Name { get; set; } }
    public class BaseB : BaseA { }
    public class DerivedSrc : BaseB { public int Id { get; set; } }
    public class TargetA { public string? Name { get; set; } }
    public class TargetB : TargetA { }
    public class DerivedTarget : TargetB { public int Id { get; set; } }
 
    private static IMapper Build(Action<TransitioConfigBuilder> configure) => new TransitioMapperConfiguration(configure).BuildMapper();
 
    private static void AssertParity<TS, TD>(IMapper mapper, params TS[] items) where TS : class
    {
        var expected = items.Select(i => mapper.Map<TD>(i)).ToList();
        var actual = items.AsQueryable().ProjectTo<TD>(mapper).ToList();
        Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(actual));
    }
 
    [Fact]
    public void SiblingMembers_OfTheSameNestedType_AreNotMistakenForACycle()
    {
        var mapper = Build(c => { c.CreateMap<Addr, AddrDto>(); c.CreateMap<TwoAddr, TwoAddrDto>(); });
 
        AssertParity<TwoAddr, TwoAddrDto>(mapper, new TwoAddr { Home = new Addr { City = "a" }, Work = new Addr { City = "b" } });
    }
 
    [Fact]
    public void ConvertUsingConverterType_AndInstance_AreRefused()
    {
        var byType = Build(c => c.CreateMap<Src, SrcDto>().ConvertUsing<Converter>());
        var byInstance = Build(c => c.CreateMap<Src, SrcDto>().ConvertUsing(new Converter()));
 
        Assert.Contains("ConvertUsing", Assert.Throws<InvalidOperationException>(() => byType.ProjectionFor<Src, SrcDto>()).Message);
        Assert.Contains("ConvertUsing", Assert.Throws<InvalidOperationException>(() => byInstance.ProjectionFor<Src, SrcDto>()).Message);
    }
 
    [Fact]
    public void ANestedValueTypeSource_IsProjectedWithoutANullCheck()
    {
        var mapper = Build(c => { c.CreateMap<Point, PointDto>(); c.CreateMap<HasPoint, HasPointDto>(); });
 
        AssertParity<HasPoint, HasPointDto>(mapper, new HasPoint { Pt = new Point { X = 1, Y = 2 } });
    }
 
    [Fact]
    public void DictionaryMembers_AreSkippedLikeMap()
    {
        var mapper = Build(c => c.CreateMap<WithDict, WithDictDto>());
 
        var projected = new[] { new WithDict { Id = 3, Extras = new() { ["a"] = 1 } } }.AsQueryable().ProjectTo<WithDictDto>(mapper).Single();
 
        Assert.Equal(3, projected.Id);
        AssertParity<WithDict, WithDictDto>(mapper, new WithDict { Id = 3, Extras = new() { ["a"] = 1 } });
    }
 
    [Fact]
    public void ListOfTheSameItemType_IsCopiedWithoutAnElementSelect()
    {
        var mapper = Build(c => c.CreateMap<Names, NamesDto>());
 
        Assert.DoesNotContain("Select(", mapper.ProjectionFor<Names, NamesDto>().ToString());
        AssertParity<Names, NamesDto>(mapper, new Names { Tags = { "x", "y" } });
    }
 
    [Fact]
    public void TheConstructorWithTheMostSatisfiableParameters_Wins()
    {
        var mapper = Build(c => c.CreateMap<Src, TwoCtors>());
 
        var projected = new[] { new Src { Id = 4, Note = "full" } }.AsQueryable().ProjectTo<TwoCtors>(mapper).Single();
 
        Assert.Equal("full", projected.Note);
        AssertParity<Src, TwoCtors>(mapper, new Src { Id = 4, Note = "full" });
    }
 
    [Fact]
    public void ConstructorParameter_FindsAForMemberConfiguredUnderADifferentCase()
    {
        var mapper = Build(c => c.CreateMap<Src, NumberCtor>().ForMember(d => d.Number, o => o.MapFromExpression(s => s.Other)));
 
        Assert.Equal(9, new[] { new Src { Other = 9 } }.AsQueryable().ProjectTo<NumberCtor>(mapper).Single().Number);
    }
 
    [Fact]
    public void ConstructorParameter_PrefersThePascalCasedSourceMember_OverAnyCaseInsensitiveOne()
    {
        var mapper = Build(c => c.CreateMap<CaseSrc, NumberCtor>());
        var item = new CaseSrc { NUMBER = 1, Number = 2 };
 
        Assert.Equal(mapper.Map<NumberCtor>(item).Number, new[] { item }.AsQueryable().ProjectTo<NumberCtor>(mapper).Single().Number);
        Assert.Equal(2, new[] { item }.AsQueryable().ProjectTo<NumberCtor>(mapper).Single().Number);
    }
 
    [Fact]
    public void ANullableSourceForANonNullableConstructorParameter_BecomesTheDefault()
    {
        var mapper = Build(c => c.CreateMap<Src, MaybeCtor>());
 
        var projected = new[] { new Src { Maybe = null }, new Src { Maybe = 5 } }.AsQueryable().ProjectTo<MaybeCtor>(mapper).ToList();
 
        Assert.Equal(new[] { 0, 5 }, projected.Select(p => p.Maybe));
    }
 
    [Fact]
    public void AMemberBoundByAConstructor_IsNotAssignedAgain()
    {
        var mapper = Build(c => c.CreateMap<Src, TrimmedCtor>());
 
        Assert.Equal("x", new[] { new Src { Title = "  x " } }.AsQueryable().ProjectTo<TrimmedCtor>(mapper).Single().Title);
        AssertParity<Src, TrimmedCtor>(mapper, new Src { Title = "  x " });
    }
 
    [Fact]
    public void AReferenceResult_IsWidenedToTheDestinationMemberType()
    {
        var mapper = Build(c => c.CreateMap<Src, ObjectDto>().ForMember(d => d.Name, o => o.MapFromExpression(s => s.Name)));
 
        Assert.Equal("n", new[] { new Src { Name = "n" } }.AsQueryable().ProjectTo<ObjectDto>(mapper).Single().Name);
    }
 
    [Fact]
    public void WhenTwoIncludedMapsConfigureAMember_TheLaterIncludeWins_LikeMap()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<BaseA, TargetA>().ForMember(d => d.Name, o => o.MapFromExpression(s => "first"));
            c.CreateMap<BaseB, TargetB>().ForMember(d => d.Name, o => o.MapFromExpression(s => "second"));
            c.CreateMap<DerivedSrc, DerivedTarget>().Include<BaseA, TargetA>().Include<BaseB, TargetB>();
        });
 
        var mapped = mapper.Map<DerivedTarget>(new DerivedSrc()).Name;
        var projected = new[] { new DerivedSrc() }.AsQueryable().ProjectTo<DerivedTarget>(mapper).Single().Name;
 
        Assert.Equal(mapped, projected);
    }
}