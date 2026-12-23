using Transitio.Mapper;
using Xunit;
 
namespace Transitio.Mapper.Tests;
 
public class HookInteractionTests
{
    public class Inner { public string? Name { get; set; } public int? Count { get; set; } }
    public class Src { public Inner? Customer { get; set; } public string? Title { get; set; } public string? Note { get; set; } }
    public class Dst
    {
        public string? CustomerName { get; set; } = "init-name";
        public int? CustomerCount { get; set; } = 99;
        public string? Title { get; set; } = "init-title";
        public string? Note { get; set; }
        public string? Hooked { get; set; }
    }
 
    // A: flattening must honour SetIgnoreNullValues exactly like a same-named member does.
    [Fact]
    public void Flattened_NullLeaf_WithIgnoreNullValues_KeepsTheInitializerDefault_OnCreate()
    {
        var mapper = new TransitioMapperConfiguration(c => { c.SetIgnoreNullValues(true); c.CreateMap<Src, Dst>(); }).BuildMapper();
 
        var dto = mapper.Map<Dst>(new Src { Customer = new Inner { Name = null, Count = null }, Title = null });
 
        Assert.Equal("init-title", dto.Title);          // same-name member: already honoured
        Assert.Equal("init-name", dto.CustomerName);    // flattened member must behave the same
        Assert.Equal(99, dto.CustomerCount);
    }
 
    [Fact]
    public void Flattened_NullLeaf_WithIgnoreNullValues_PreservesTheExistingValue_OnMapInto()
    {
        var mapper = new TransitioMapperConfiguration(c => { c.SetIgnoreNullValues(true); c.CreateMap<Src, Dst>(); }).BuildMapper();
 
        var existing = new Dst { CustomerName = "keep", Title = "keep-title" };
        mapper.Map(new Src { Customer = new Inner { Name = null }, Title = null }, existing);
 
        Assert.Equal("keep-title", existing.Title);
        Assert.Equal("keep", existing.CustomerName);
    }
 
    // B: a null intermediate must behave the same on create and on map-into: the member is not written.
    [Fact]
    public void Flattened_NullIntermediate_KeepsTheInitializerDefault_OnCreate()
    {
        var mapper = new TransitioMapperConfiguration(c => c.CreateMap<Src, Dst>()).BuildMapper();
 
        var dto = mapper.Map<Dst>(new Src { Customer = null });
 
        Assert.Equal("init-name", dto.CustomerName);
        Assert.Equal(99, dto.CustomerCount);
    }
 
    // C: AfterMap/BeforeMap vs Using
    [Fact]
    public void Using_AfterMapRuns_BeforeMapCannot_AndThisIsDocumented()
    {
        var before = 0; var after = 0;
        var mapper = new TransitioMapperConfiguration(c => c.CreateMap<Src, Dst>()
            .Using(s => new Dst { Title = s.Title })
            .BeforeMap((s, d) => before++)
            .AfterMap((s, d) => after++)).BuildMapper();
 
        mapper.Map<Dst>(new Src { Title = "t" });
 
        Assert.Equal(0, before);
        Assert.Equal(1, after);
    }
 
    // D: documented behaviour - an Ignore'd member (or one whose Condition is false) is reset to its
    // default after BeforeMap, exactly as it is without hooks; seed such members in AfterMap instead.
    [Fact]
    public void IgnoredMember_IsResetAfterBeforeMap_SoSeedItInAfterMap()
    {
        var mapper = new TransitioMapperConfiguration(c => c.CreateMap<Src, Dst>()
            .ForMember(d => d.Note, o => o.Ignore())
            .BeforeMap((s, d) => d.Note = "seeded-before")
            .AfterMap((s, d) => d.Note ??= "seeded-after")).BuildMapper();
 
        Assert.Equal("seeded-after", mapper.Map<Dst>(new Src { Note = "from-source" }).Note);
    }
 
    // E: hooks fire for nested mapped objects, once each, and cyclic graphs don't re-fire
    public class Node { public string? Name { get; set; } public Node? Next { get; set; } }
    public class NodeDto { public string? Name { get; set; } public NodeDto? Next { get; set; } }
 
    [Fact]
    public void Hooks_OnACyclicGraph_RunOncePerObject()
    {
        var after = 0; var before = 0;
        var mapper = new TransitioMapperConfiguration(c => c.CreateMap<Node, NodeDto>()
            .BeforeMap((s, d) => before++).AfterMap((s, d) => after++)).BuildMapper();
 
        var a = new Node { Name = "a" }; var b = new Node { Name = "b", Next = a }; a.Next = b;
 
        var dto = mapper.Map<NodeDto>(a);
 
        Assert.Equal("b", dto.Next!.Name);
        Assert.Same(dto, dto.Next.Next);
        Assert.Equal(2, before);
        Assert.Equal(2, after);
    }
 
    // F: NullSubstitute on a flattened member
    [Fact]
    public void NullSubstitute_OnAFlattenedMember_AppliesForANullLeafAndANullIntermediate()
    {
        var mapper = new TransitioMapperConfiguration(c => c.CreateMap<Src, Dst>()
            .ForMember(d => d.CustomerName, o => o.NullSubstitute("unknown"))).BuildMapper();
 
        Assert.Equal("unknown", mapper.Map<Dst>(new Src { Customer = null }).CustomerName);
        Assert.Equal("unknown", mapper.Map<Dst>(new Src { Customer = new Inner() }).CustomerName);
        Assert.Equal("Ada", mapper.Map<Dst>(new Src { Customer = new Inner { Name = "Ada" } }).CustomerName);
    }
 
    // G: parallel mapping with hooks + flattening
    [Fact]
    public void ConcurrentMapping_WithHooksAndFlattening_IsConsistent()
    {
        var mapper = new TransitioMapperConfiguration(c => c.CreateMap<Src, Dst>()
            .BeforeMap((s, d) => d.Hooked = "b").AfterMap((s, d) => d.Hooked += "a")).BuildMapper();
 
        Parallel.For(0, 2000, i =>
        {
            var d = mapper.Map<Dst>(new Src { Customer = new Inner { Name = "n" + i } });
            Assert.Equal("n" + i, d.CustomerName);
            Assert.Equal("ba", d.Hooked);
        });
    }
}