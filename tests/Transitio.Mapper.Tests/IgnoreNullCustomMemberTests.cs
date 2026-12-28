using Transitio.Mapper;
using Xunit;
 
namespace Transitio.Mapper.Tests;
 
/// <summary>
/// A member configured with ForMember(MapFrom) takes its value from that expression, so a null in the
/// same-named source member must not make SetIgnoreNullValues restore the destination's old value.
/// </summary>
public class IgnoreNullCustomMemberTests
{
    public class Src { public string? Name { get; set; } }
    public class Dst { public string? Name { get; set; } }
 
    private static IMapper Build(bool ignoreNull)
        => new TransitioMapperConfiguration(c =>
        {
            if (ignoreNull) c.SetIgnoreNullValues(true);
            c.CreateMap<Src, Dst>().ForMember(d => d.Name, o => o.MapFrom(s => "custom"));
        }).BuildMapper();
 
    [Fact]
    public void ForMemberResult_IsNotClobbered_BySetIgnoreNullValues_WhenMappingIntoAnExistingInstance()
    {
        var result = Build(ignoreNull: true).Map(new Src { Name = null }, new Dst { Name = "old" });
 
        Assert.Equal("custom", result.Name);
    }
 
    [Fact]
    public void ForMemberResult_IsUsed_WhenMappingToANewInstance()
    {
        Assert.Equal("custom", Build(ignoreNull: true).Map<Dst>(new Src { Name = null }).Name);
    }
 
    [Fact]
    public void WithoutIgnoreNull_ForMemberResult_IsUsed_WhenMappingIntoAnExistingInstance()
    {
        var result = Build(ignoreNull: false).Map(new Src { Name = null }, new Dst { Name = "old" });
 
        Assert.Equal("custom", result.Name);
    }
 
    [Fact]
    public void PlainMembers_StillKeepTheirOldValue_WhenTheSourceIsNull()
    {
        var mapper = new TransitioMapperConfiguration(c => { c.SetIgnoreNullValues(true); c.CreateMap<Src, Dst>(); }).BuildMapper();
 
        Assert.Equal("old", mapper.Map(new Src { Name = null }, new Dst { Name = "old" }).Name);
    }
 
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void ADerivedNullSubstitute_Wins_OverAnIncludedBaseIgnoreOrFailedCondition(bool baseIgnores, bool ignoreNull)
    {
        var mapper = new TransitioMapperConfiguration(c =>
        {
            if (ignoreNull) c.SetIgnoreNullValues(true);
            c.CreateMap<BaseSrc, BaseDst>().ForMember(d => d.Name, o =>
            {
                if (baseIgnores) o.Ignore(); else o.Condition(s => false);
            });
            c.CreateMap<DerivedSrc, DerivedDst>().Include<BaseSrc, BaseDst>()
                .ForMember(d => d.Name, o => o.NullSubstitute("n/a"));
        }).BuildMapper();
 
        var into = mapper.Map(new DerivedSrc { Name = null }, new DerivedDst { Name = "old" });
 
        Assert.Equal("n/a", into.Name);
        Assert.Equal("n/a", mapper.Map<DerivedDst>(new DerivedSrc { Name = null }).Name);
    }
 
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void AnIgnoredOrConditionFailedMember_KeepsItsValue_EvenWithItsOwnNullSubstitute(bool ignores, bool ignoreNull)
    {
        var mapper = new TransitioMapperConfiguration(c =>
        {
            if (ignoreNull) c.SetIgnoreNullValues(true);
            c.CreateMap<Src, Dst>().ForMember(d => d.Name, o =>
            {
                if (ignores) o.Ignore(); else o.Condition(s => false);
                o.NullSubstitute("n/a");
            });
        }).BuildMapper();
 
        var into = mapper.Map(new Src { Name = null }, new Dst { Name = "keep" });
 
        Assert.Equal("keep", into.Name);
    }
 
    public class DSrc { public string? X { get; set; } }
    public class DiA { public string? X { get; set; } }
    public class DiB { public string? X { get; set; } }
    public class DiC { public string? X { get; set; } }
    public class DiD { public string? X { get; set; } }
 
    [Theory]
    [InlineData(false, "fromA")]   // A maps, B ignores: ApplyPropertyMaps runs A again (via C) after B
    [InlineData(true, "old")]      // A ignores, B maps: the run of A via C resets it again
    public void ADiamondOfIncludes_ReplaysSharedBasesEachTimeTheyApply(bool baseIgnores, string expected)
    {
        var mapper = new TransitioMapperConfiguration(c =>
        {
            c.CreateMap<DSrc, DiA>().ForMember(d => d.X, o => { if (baseIgnores) o.Ignore(); else o.MapFrom(s => "fromA"); });
            c.CreateMap<DSrc, DiB>().Include<DSrc, DiA>().ForMember(d => d.X, o => { if (baseIgnores) o.MapFrom(s => "fromB"); else o.Ignore(); });
            c.CreateMap<DSrc, DiC>().Include<DSrc, DiA>();
            c.CreateMap<DSrc, DiD>().Include<DSrc, DiB>().Include<DSrc, DiC>();
        }).BuildMapper();
 
        var viaExisting = mapper.Map(new DSrc { X = "s" }, new DiD { X = "old" }).X;
 
        Assert.Equal(expected, viaExisting);
    }
 
    public class BaseSrc { public string? Name { get; set; } }
    public class BaseDst { public string? Name { get; set; } }
    public class DerivedSrc : BaseSrc { }
    public class DerivedDst : BaseDst { }
 
    [Fact]
    public void MapFrom_OnAnIncludedBaseMap_IsNotClobbered_BySetIgnoreNullValues()
    {
        var mapper = new TransitioMapperConfiguration(c =>
        {
            c.SetIgnoreNullValues(true);
            c.CreateMap<BaseSrc, BaseDst>().ForMember(d => d.Name, o => o.MapFrom(s => "custom"));
            c.CreateMap<DerivedSrc, DerivedDst>().Include<BaseSrc, BaseDst>();
        }).BuildMapper();
 
        Assert.Equal("custom", mapper.Map<DerivedDst>(new DerivedSrc { Name = null }).Name);
        Assert.Equal("custom", mapper.Map(new DerivedSrc { Name = null }, new DerivedDst { Name = "old" }).Name);
    }
 
    [Fact]
    public void Ignore_OnAnIncludedBaseMap_PreservesTheExistingValue_WhenMappingIntoAnExistingInstance()
    {
        var mapper = new TransitioMapperConfiguration(c =>
        {
            c.CreateMap<BaseSrc, BaseDst>().ForMember(d => d.Name, o => o.Ignore());
            c.CreateMap<DerivedSrc, DerivedDst>().Include<BaseSrc, BaseDst>();
        }).BuildMapper();
 
        Assert.Equal("old", mapper.Map(new DerivedSrc { Name = "new" }, new DerivedDst { Name = "old" }).Name);
    }
 
    [Fact]
    public void ADerivedMapFrom_OverridesAnIncludedIgnore()
    {
        var mapper = new TransitioMapperConfiguration(c =>
        {
            c.SetIgnoreNullValues(true);
            c.CreateMap<BaseSrc, BaseDst>().ForMember(d => d.Name, o => o.Ignore());
            c.CreateMap<DerivedSrc, DerivedDst>().Include<BaseSrc, BaseDst>().ForMember(d => d.Name, o => o.MapFrom(s => "derived"));
        }).BuildMapper();
 
        Assert.Equal("derived", mapper.Map(new DerivedSrc { Name = null }, new DerivedDst { Name = "old" }).Name);
    }
}