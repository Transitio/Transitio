using Transitio.Mapper;
using Xunit;
 
namespace Transitio.Mapper.Tests;
 
public class ConstructorMappingEdgeTests
{
    public enum Level { Low, High }
    public class Src
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public List<string> Tags { get; set; } = new();
        public Dictionary<string, int> Counts { get; set; } = new();
        public int? Maybe { get; set; }
        public Level Level { get; set; }
    }
 
    public class Optionals
    {
        public Optionals(int id, Level level = Level.High, decimal price = 12.5m, int? limit = null, DateTime when = default, string label = "n/a")
        { Id = id; Level = level; Price = price; Limit = limit; When = when; Label = label; }
        public int Id { get; } public Level Level { get; } public decimal Price { get; } public int? Limit { get; } public DateTime When { get; } public string Label { get; }
    }
    public record Generic<T>(T Value, int Id);
    public class GenSrc { public string Value { get; set; } = ""; public int Id { get; set; } }
    public record Seqs(IEnumerable<string> Tags, IReadOnlyCollection<string> Same, ICollection<string> Writable);
    public record WithDict(Dictionary<string, int> Counts);
    public record WithEnum(Level Level, int? Maybe);
    public abstract class Abstract { public int Id { get; set; } }
    public record Named(int Id, string Name);
 
    private static IMapper Build(Action<TransitioConfigBuilder> cfg) => new TransitioMapperConfiguration(cfg).BuildMapper();
 
    [Fact]
    public void OptionalParameters_WithNoSourceMember_GetTheirDeclaredDefaults()
    {
        var o = Build(c => c.CreateMap<Src, Optionals>()).Map<Optionals>(new Src { Id = 3, Level = Level.Low });
        // Id and Level exist on the source; price/limit/when/label do not -> their declared defaults.
        Assert.Equal(Level.Low, o.Level);
        Assert.Equal(12.5m, o.Price);
        Assert.Null(o.Limit);
        Assert.Equal(default, o.When);
        Assert.Equal("n/a", o.Label);
    }
 
    [Fact]
    public void GenericDestination_IsConstructed()
    {
        var dto = Build(c => c.CreateMap<GenSrc, Generic<string>>()).Map<Generic<string>>(new GenSrc { Value = "v", Id = 2 });
        Assert.Equal(new Generic<string>("v", 2), dto);
    }
 
    [Fact]
    public void InterfaceTypedCollectionParameters_AreFilled()
    {
        var dto = Build(c => c.CreateMap<SeqSrc, Seqs>()).Map<Seqs>(new SeqSrc { Tags = { "a", "b" }, Same = { "c" }, Writable = { "d" } });
        Assert.Equal(new[] { "a", "b" }, dto.Tags);
        Assert.Equal(new[] { "c" }, dto.Same);
        Assert.Equal(new[] { "d" }, dto.Writable);
    }
    public class SeqSrc { public List<string> Tags { get; set; } = new(); public List<string> Same { get; set; } = new(); public List<string> Writable { get; set; } = new(); }
 
    [Fact]
    public void DictionaryParameter_IsPassedThrough_WhenAssignable()
    {
        var src = new Src { Counts = { ["a"] = 1 } };
        var dto = Build(c => c.CreateMap<Src, WithDict>()).Map<WithDict>(src);
        Assert.Equal(1, dto.Counts["a"]);
    }
 
    [Fact]
    public void EnumAndNullableParameters_FromMatchingSourceMembers()
    {
        var dto = Build(c => c.CreateMap<Src, WithEnum>()).Map<WithEnum>(new Src { Level = Level.High, Maybe = 4 });
        Assert.Equal(Level.High, dto.Level);
        Assert.Equal(4, dto.Maybe);
        Assert.Null(Build(c => c.CreateMap<Src, WithEnum>()).Map<WithEnum>(new Src { Maybe = null }).Maybe);
    }
 
    [Fact]
    public void AbstractDestination_FailsAsBefore_NotWithAConstructorMessage()
    {
        var ex = Record.Exception(() => Build(c => c.CreateMap<Src, Abstract>()).Map<Abstract>(new Src()));
        Assert.NotNull(ex);
        Assert.DoesNotContain("ConstructUsing", ex!.Message);
    }
 
    [Fact]
    public void NullSourceMember_ForAParameterWithADefault_PassesNull_NotTheDeclaredDefault()
    {
        // A declared default is for "no source member"; a source member that exists and is null maps to null,
        // as it would for a property.
        var dto = Build(c => c.CreateMap<LabelSrc, WithLabel>()).Map<WithLabel>(new LabelSrc { Label = null });
        Assert.Null(dto.Label);
    }
    public class LabelSrc { public string? Label { get; set; } }
    public class WithLabel { public WithLabel(string? label = "dflt") { Label = label; } public string? Label { get; } }
 
    [Fact]
    public void MapIntoExisting_ForAConstructorBuiltType_DoesNotNeedAConstructorPlan()
    {
        // The plan would be unsatisfiable (no 'unknown' member), but mapping onto an instance never builds one.
        var existing = new NeedsUnknown(1, "x");
        var result = Build(c => c.CreateMap<Src, NeedsUnknown>()).Map(new Src { Id = 9 }, existing);
        Assert.Same(existing, result);
    }
    public class NeedsUnknown { public NeedsUnknown(int id, string unknown) { Id = id; } public int Id { get; set; } }
 
    [Fact]
    public void TheSameMapper_BuildsConstructorAndParameterlessDestinations_Side_By_Side()
    {
        var mapper = Build(c => { c.CreateMap<Src, Named>(); c.CreateMap<Src, Plain>(); });
        var s = new Src { Id = 1, Name = "n" };
        Assert.Equal(new Named(1, "n"), mapper.Map<Named>(s));
        Assert.Equal("n", mapper.Map<Plain>(s).Name);
    }
    public class Plain { public string? Name { get; set; } }
}