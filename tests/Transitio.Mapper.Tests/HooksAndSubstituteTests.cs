using Transitio.Mapper;
using Xunit;
 
namespace Transitio.Mapper.Tests;
 
public class HooksAndSubstituteTests
{
    public class Src { public string? Name { get; set; } public int Age { get; set; } public int? Score { get; set; } public List<string>? Tags { get; set; } }
    public class Dst { public string? Name { get; set; } public int Age { get; set; } public int? Score { get; set; } public List<string>? Tags { get; set; } public string? Log { get; set; } }
    public class BaseSrc { public string? Name { get; set; } }
    public class BaseDst { public string? Name { get; set; } public string? Log { get; set; } }
    public class ChildSrc : BaseSrc { public int Age { get; set; } }
    public class ChildDst : BaseDst { public int Age { get; set; } }
 
    private static IMapper Build(Action<TransitioConfigBuilder> cfg, bool ignoreNull = false)
        => new TransitioMapperConfiguration(b => { if (ignoreNull) b.SetIgnoreNullValues(true); cfg(b); }).BuildMapper();
 
    // ---- BeforeMap / AfterMap
 
    [Fact]
    public void BeforeMap_SeesAFreshDestination_BeforeMembersAreMapped()
    {
        string? seenName = "unset"; int seenAge = -1;
        var mapper = Build(c => c.CreateMap<Src, Dst>().BeforeMap((s, d) => { seenName = d.Name; seenAge = d.Age; d.Log = "before"; }));
 
        var dst = mapper.Map<Dst>(new Src { Name = "A", Age = 5 });
 
        Assert.Null(seenName);
        Assert.Equal(0, seenAge);
        Assert.Equal("A", dst.Name);
        Assert.Equal("before", dst.Log);
    }
 
    [Fact]
    public void AfterMap_SeesFullyMappedDestination_IncludingForMemberResults()
    {
        var mapper = Build(c => c.CreateMap<Src, Dst>()
            .ForMember(d => d.Age, o => o.MapFrom(s => s.Age * 2))
            .AfterMap((s, d) => d.Log = $"{d.Name}:{d.Age}"));
 
        var dst = mapper.Map<Dst>(new Src { Name = "A", Age = 5 });
 
        Assert.Equal("A:10", dst.Log);
    }
 
    [Fact]
    public void AfterMap_CanOverrideAMappedValue()
    {
        var mapper = Build(c => c.CreateMap<Src, Dst>().AfterMap((s, d) => d.Name = d.Name!.ToUpperInvariant()));
        Assert.Equal("ABC", mapper.Map<Dst>(new Src { Name = "abc" }).Name);
    }
 
    [Fact]
    public void Hooks_RunInRegistrationOrder_AndSupportTheContextOverloads()
    {
        var order = new List<string>();
        var mapper = Build(c => c.CreateMap<Src, Dst>()
            .BeforeMap((s, d) => order.Add("b1"))
            .BeforeMap((s, d, ctx) => { order.Add("b2"); Assert.NotNull(ctx.Mapper); })
            .AfterMap((s, d) => order.Add("a1"))
            .AfterMap((s, d, ctx) => order.Add("a2")));
 
        mapper.Map<Dst>(new Src());
 
        Assert.Equal(new[] { "b1", "b2", "a1", "a2" }, order);
    }
 
    [Fact]
    public void Hooks_RunOncePerElement_WhenMappingCollections()
    {
        var count = 0;
        var mapper = Build(c => c.CreateMap<Src, Dst>().AfterMap((s, d) => count++));
 
        var list = mapper.Map<List<Dst>>(new List<Src> { new(), new(), new() });
 
        Assert.Equal(3, list.Count);
        Assert.Equal(3, count);
    }
 
    [Fact]
    public void Hooks_AlsoRun_WhenMappingIntoAnExistingInstance_AndAfterMapRunsLast()
    {
        var order = new List<string>();
        var mapper = Build(c => c.CreateMap<Src, Dst>()
            .ForMember(d => d.Log, o => o.Ignore())
            .BeforeMap((s, d) => { order.Add($"before:{d.Name}"); })
            .AfterMap((s, d) => { order.Add($"after:{d.Name}"); d.Log = "hooked"; }));
 
        var dst = new Dst { Name = "old", Log = "keep?" };
        mapper.Map(new Src { Name = "new" }, dst);
 
        Assert.Equal(new[] { "before:old", "after:new" }, order);
        Assert.Equal("hooked", dst.Log);   // AfterMap runs after the Ignore-preservation, so it wins
    }
 
    [Fact]
    public void Hooks_OfAnIncludedBaseMap_RunFirst()
    {
        var order = new List<string>();
        var mapper = Build(c =>
        {
            c.CreateMap<BaseSrc, BaseDst>().AfterMap((s, d) => order.Add("base"));
            c.CreateMap<ChildSrc, ChildDst>().Include<BaseSrc, BaseDst>().AfterMap((s, d) => order.Add("child"));
        });
 
        mapper.Map<ChildDst>(new ChildSrc());
 
        Assert.Equal(new[] { "base", "child" }, order);
    }
 
    [Fact]
    public void Hook_Exceptions_Propagate()
    {
        var mapper = Build(c => c.CreateMap<Src, Dst>().AfterMap((s, d) => throw new InvalidOperationException("hook failed")));
        var ex = Assert.Throws<InvalidOperationException>(() => mapper.Map<Dst>(new Src()));
        Assert.Equal("hook failed", ex.Message);
    }
 
    [Fact]
    public void Hooks_RejectNull()
    {
        Build(c =>
        {
            var m = c.CreateMap<Src, Dst>();
            Assert.Throws<ArgumentNullException>(() => m.BeforeMap((Action<Src, Dst>)null!));
            Assert.Throws<ArgumentNullException>(() => m.AfterMap((Action<Src, Dst>)null!));
            Assert.Throws<ArgumentNullException>(() => m.BeforeMap((Action<Src, Dst, IMappingContext>)null!));
            Assert.Throws<ArgumentNullException>(() => m.AfterMap((Action<Src, Dst, IMappingContext>)null!));
        });
    }
 
    // ---- NullSubstitute
 
    [Fact]
    public void NullSubstitute_ReplacesANullSourceValue_ButNotANonNullOne()
    {
        var mapper = Build(c => c.CreateMap<Src, Dst>().ForMember(d => d.Name, o => o.NullSubstitute("N/A")));
 
        Assert.Equal("N/A", mapper.Map<Dst>(new Src { Name = null }).Name);
        Assert.Equal("Bob", mapper.Map<Dst>(new Src { Name = "Bob" }).Name);
        Assert.Equal("", mapper.Map<Dst>(new Src { Name = "" }).Name);   // empty is not null
    }
 
    [Fact]
    public void NullSubstitute_WorksForANullableValueSource()
    {
        var mapper = Build(c => c.CreateMap<Src, Dst>().ForMember(d => d.Score, o => o.NullSubstitute(-1)));
 
        Assert.Equal((int?)-1, mapper.Map<Dst>(new Src { Score = null }).Score);
        Assert.Equal((int?)7, mapper.Map<Dst>(new Src { Score = 7 }).Score);
    }
 
    [Fact]
    public void NullSubstitute_AppliesToAMapFromResult()
    {
        var mapper = Build(c => c.CreateMap<Src, Dst>()
            .ForMember(d => d.Name, o => { o.MapFrom(s => s.Name == "x" ? null! : s.Name!); o.NullSubstitute("fallback"); }));
 
        Assert.Equal("fallback", mapper.Map<Dst>(new Src { Name = "x" }).Name);
        Assert.Equal("y", mapper.Map<Dst>(new Src { Name = "y" }).Name);
    }
 
    [Fact]
    public void NullSubstituteWith_BuildsAFreshValuePerMap_SoNullCollectionsBecomeEmptyLists()
    {
        var mapper = Build(c => c.CreateMap<Src, Dst>().ForMember(d => d.Tags, o => o.NullSubstituteWith(() => new List<string>())));
 
        var a = mapper.Map<Dst>(new Src { Tags = null });
        var b = mapper.Map<Dst>(new Src { Tags = null });
 
        Assert.Empty(a.Tags!);
        Assert.NotSame(a.Tags, b.Tags);
    }
 
    [Fact]
    public void NullSubstitute_WinsOverIgnoreNullValues_OnCreate_AndOnMapIntoExisting()
    {
        var mapper = Build(c => c.CreateMap<Src, Dst>().ForMember(d => d.Name, o => o.NullSubstitute("N/A")), ignoreNull: true);
 
        Assert.Equal("N/A", mapper.Map<Dst>(new Src()).Name);
 
        var existing = new Dst { Name = "keep" };
        mapper.Map(new Src(), existing);
        Assert.Equal("N/A", existing.Name);
    }
 
    [Fact]
    public void NullSubstitute_WithAWrongTypedValue_FailsAtConfiguration()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Build(c => c.CreateMap<Src, Dst>().ForMember(d => d.Age, o => o.NullSubstitute("not an int"))));
        Assert.Contains("Age", ex.Message);
    }
 
    [Fact]
    public void NullSubstitute_RejectsNullArguments()
    {
        Build(c => c.CreateMap<Src, Dst>().ForMember(d => d.Name, o =>
        {
            Assert.Throws<ArgumentNullException>(() => o.NullSubstitute(null!));
            Assert.Throws<ArgumentNullException>(() => o.NullSubstituteWith(null!));
        }));
    }
 
    [Fact]
    public void NullSubstitute_IsNotCopiedByReverseMap()
    {
        var mapper = Build(c => c.CreateMap<Src, Dst>().ForMember(d => d.Name, o => o.NullSubstitute("N/A")).ReverseMap());
        Assert.Null(mapper.Map<Src>(new Dst { Name = null }).Name);
    }
}