using Transitio.Mapper;
using Xunit;
 
namespace Transitio.Mapper.Tests;
 
/// <summary>
/// Collections whose elements need no mapping (strings, numbers, enums, Guids, or any element type
/// assignable to the destination's) are copied, instead of silently left null.
/// </summary>
public class SimpleElementCollectionTests
{
    public enum Color { Red, Green }
    public class Tag { public string? Label { get; set; } }
 
    public class Src
    {
        public List<string>? Names { get; set; }
        public string[]? Words { get; set; }
        public List<int>? Numbers { get; set; }
        public List<Color>? Colors { get; set; }
        public List<Guid>? Ids { get; set; }
        public List<string>? ToSet { get; set; }
        public List<string>? ToInterface { get; set; }
        public List<string>? ToISet { get; set; }
        public List<string>? ToReadOnly { get; set; }
        public List<int>? ToArray { get; set; }
        public HashSet<string>? Unique { get; set; }
        public List<Tag>? Tags { get; set; }
        public Dictionary<string, int>? Lookup { get; set; }
        public List<int>? Mismatch { get; set; }
    }
 
    public class Dst
    {
        public List<string>? Names { get; set; }
        public string[]? Words { get; set; }
        public List<int>? Numbers { get; set; }
        public List<Color>? Colors { get; set; }
        public List<Guid>? Ids { get; set; }
        public HashSet<string>? ToSet { get; set; }
        public IList<string>? ToInterface { get; set; }
        public ISet<string>? ToISet { get; set; }
        public IReadOnlyList<string>? ToReadOnly { get; set; }
        public int[]? ToArray { get; set; }
        public HashSet<string>? Unique { get; set; }
        public List<Tag>? Tags { get; set; }
        public Dictionary<string, int>? Lookup { get; set; }
        public List<string>? Mismatch { get; set; }
    }
 
    private static IMapper Mapper() => new TransitioMapperConfiguration(c => c.CreateMap<Src, Dst>()).BuildMapper();
 
    [Fact]
    public void ListOfStrings_IsCopied_ToANewList()
    {
        var src = new Src { Names = new() { "a", "b" } };
 
        var dst = Mapper().Map<Dst>(src);
 
        Assert.Equal(new[] { "a", "b" }, dst.Names);
        Assert.NotSame(src.Names, dst.Names);          // a copy, not the source's list
        dst.Names!.Add("c");
        Assert.Equal(2, src.Names.Count);
    }
 
    [Fact]
    public void ArrayList_Enum_Guid_Collections_AreCopied()
    {
        var id = Guid.NewGuid();
        var dst = Mapper().Map<Dst>(new Src
        {
            Words = new[] { "x", "y" },
            Numbers = new() { 1, 2, 3 },
            Colors = new() { Color.Green, Color.Red },
            Ids = new() { id },
        });
 
        Assert.Equal(new[] { "x", "y" }, dst.Words);
        Assert.Equal(new[] { 1, 2, 3 }, dst.Numbers);
        Assert.Equal(new[] { Color.Green, Color.Red }, dst.Colors);
        Assert.Equal(new[] { id }, dst.Ids);
    }
 
    [Fact]
    public void DestinationShapes_Set_Interface_ReadOnly_Array_AndSetToSet()
    {
        var dst = Mapper().Map<Dst>(new Src
        {
            ToSet = new() { "a", "a", "b" },
            ToInterface = new() { "i" },
            ToISet = new() { "s", "s" },
            ToReadOnly = new() { "r" },
            ToArray = new() { 7, 8 },
            Unique = new() { "u" },
        });
 
        Assert.Equal(new HashSet<string> { "a", "b" }, dst.ToSet);
        Assert.Equal(new[] { "i" }, dst.ToInterface);
        Assert.Equal(new HashSet<string> { "s" }, dst.ToISet);
        Assert.Equal(new[] { "r" }, dst.ToReadOnly);
        Assert.Equal(new[] { 7, 8 }, dst.ToArray);
        Assert.Equal(new[] { "u" }, dst.Unique);
    }
 
    [Fact]
    public void Null_StaysNull_Empty_StaysEmpty_NullElementsArePreserved()
    {
        var dst = Mapper().Map<Dst>(new Src { Names = null, Words = new string[0], Numbers = new() });
        Assert.Null(dst.Names);
        Assert.NotNull(dst.Words);
        Assert.Empty(dst.Words!);
        Assert.NotNull(dst.Numbers);
        Assert.Empty(dst.Numbers!);
 
        var withNull = Mapper().Map<Dst>(new Src { Names = new() { "a", null!, "b" } });
        Assert.Equal(new string?[] { "a", null, "b" }, withNull.Names);
    }
 
    [Fact]
    public void UnmappedElementsOfAnAssignableType_AreCopiedByReference()
    {
        var tag = new Tag { Label = "t" };
        var dst = Mapper().Map<Dst>(new Src { Tags = new() { tag } });
 
        Assert.Single(dst.Tags!);
        Assert.Same(tag, dst.Tags![0]);
    }
 
    [Fact]
    public void IncompatibleElementTypes_AndDictionaries_AreLeftAlone_WithoutThrowing()
    {
        var dst = Mapper().Map<Dst>(new Src { Mismatch = new() { 1 }, Lookup = new() { ["k"] = 1 } });
 
        Assert.Null(dst.Mismatch);   // int -> string needs a mapping/converter; unchanged behaviour
        Assert.Null(dst.Lookup);     // dictionary mapping is a separate feature; must not crash or mangle
    }
 
    [Fact]
    public void MapIntoExistingInstance_CopiesThem_Too()
    {
        var dst = new Dst();
        Mapper().Map(new Src { Names = new() { "n" }, Words = new[] { "w" } }, dst);
 
        Assert.Equal(new[] { "n" }, dst.Names);
        Assert.Equal(new[] { "w" }, dst.Words);
    }
 
    [Fact]
    public void TopLevelCollections_OfSimpleElements_Map()
    {
        var mapper = Mapper();
 
        Assert.Equal(new[] { "a", "b" }, mapper.Map<List<string>>(new List<string> { "a", "b" }));
        Assert.Equal(new[] { 1, 2 }, mapper.Map<int[]>(new List<int> { 1, 2 }));
        Assert.Equal(new[] { "a" }, mapper.Map<IReadOnlyList<string>>(new[] { "a" }));
        Assert.Equal(new HashSet<string> { "a" }, mapper.Map<HashSet<string>>(new List<string> { "a", "a" }));
    }
 
    public class WithTags { public List<string>? Tags { get; set; } public Inner? Child { get; set; } }
    public class Inner { public List<string>? Items { get; set; } }
    public class WithTagsDto { public List<string>? Tags { get; set; } public InnerDto? Child { get; set; } }
    public class InnerDto { public List<string>? Items { get; set; } }
 
    [Fact]
    public void CollectionsInsideNestedMappedObjects_AreCopied_AndElementsWithAMapStillMap()
    {
        var mapper = new TransitioMapperConfiguration(c =>
        {
            c.CreateMap<WithTags, WithTagsDto>();
            c.CreateMap<Inner, InnerDto>();
        }).BuildMapper();
 
        var dto = mapper.Map<WithTagsDto>(new WithTags { Tags = new() { "t" }, Child = new Inner { Items = new() { "i" } } });
 
        Assert.Equal(new[] { "t" }, dto.Tags);
        Assert.Equal(new[] { "i" }, dto.Child!.Items);
    }
}