using Transitio.Mapper;
using Xunit;
 
namespace Transitio.Mapper.Tests;
 
public class ConstructorMappingTests
{
    // ---- source models
    public class Line { public string Sku { get; set; } = ""; public int Qty { get; set; } }
    public class Address { public string City { get; set; } = ""; }
    public class Customer { public string Name { get; set; } = ""; public Address? Address { get; set; } }
    public class Src
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public int? Score { get; set; }
        public string? Notes { get; set; }
        public List<string> Tags { get; set; } = new();
        public Address? Address { get; set; }
        public Customer? Customer { get; set; }
        public List<Line> Lines { get; set; } = new();
    }
 
    // ---- destination shapes
    public record PosRecord(int Id, string Name);
    public class GetOnly { public GetOnly(int id, string name) { Id = id; Name = name; } public int Id { get; } public string Name { get; } }
    public class CamelCtor { public CamelCtor(int id, string name) { Id = id; Name = name; } public int Id { get; } public string Name { get; } }
    public record MixedRecord(int Id) { public string Name { get; init; } = ""; public string Notes { get; init; } = "initial"; }
    public record FlatRecord(string CustomerName, string CustomerAddressCity);
    public record AddressDto(string City);
    public record WithAddress(int Id, AddressDto? Address);
    public record LineDto(string Sku, int Qty);
    public record WithLines(int Id, IReadOnlyList<LineDto> Lines, string[] Tags);
    public record WithTagSet(HashSet<string> Tags);
    public class Normalizing
    {
        public Normalizing(string name) { Name = name.Trim().ToUpperInvariant(); }
        public string Name { get; set; }
    }
    public class WithDefault { public WithDefault(int id, string label = "n/a") { Id = id; Label = label; } public int Id { get; } public string Label { get; } }
    public class Labeled { public Labeled(int id, string label) { Id = id; Title = label; } public int Id { get; } public string Title { get; } }
    public record Scored(int Id, int Score);
    public record Noted(int Id, string Notes) { public string Extra { get; init; } = "keep"; }
    public class Manyctors
    {
        public Manyctors(int id) { Used = "1"; Id = id; }
        public Manyctors(int id, string name) { Used = "2"; Id = id; Name = name; }
        public Manyctors(int id, string name, int? score) { Used = "3"; Id = id; Name = name; Score = score; }
        public string Used { get; }
        public int Id { get; }
        public string? Name { get; }
        public int? Score { get; }
    }
    public class Ambiguous { public Ambiguous(int id) { } public Ambiguous(string name) { } }
    public class NeedsUnknown { public NeedsUnknown(int id, string unknownThing) { } }
    public class WrongType { public WrongType(int id, Customer name) { } }
    public record PointRecordStruct(int X, int Y);
    public record struct Pt(int X, int Y);
 
    private static IMapper Build(Action<TransitioConfigBuilder> cfg, bool ignoreNull = false)
        => new TransitioMapperConfiguration(b => { if (ignoreNull) b.SetIgnoreNullValues(true); cfg(b); }).BuildMapper();
 
    private static Src Sample() => new() { Id = 7, Name = "Ada", Score = 9, Notes = "n", Tags = { "x", "y" } };
 
    // ---- the shapes that threw "does not have a default constructor" before
 
    [Fact]
    public void PositionalRecord_IsConstructedFromSameNamedMembers()
    {
        var dto = Build(c => c.CreateMap<Src, PosRecord>()).Map<PosRecord>(Sample());
        Assert.Equal(new PosRecord(7, "Ada"), dto);
    }
 
    [Fact]
    public void GetOnlyClass_IsConstructedThroughItsConstructor()
    {
        var dto = Build(c => c.CreateMap<Src, GetOnly>()).Map<GetOnly>(Sample());
        Assert.Equal(7, dto.Id);
        Assert.Equal("Ada", dto.Name);
    }
 
    [Fact]
    public void CamelCaseParameters_MatchPascalCaseSourceMembers()
    {
        var dto = Build(c => c.CreateMap<Src, CamelCtor>()).Map<CamelCtor>(Sample());
        Assert.Equal(7, dto.Id);
        Assert.Equal("Ada", dto.Name);
    }
 
    [Fact]
    public void Parameters_CanBeFilledByTheFlatteningConvention()
    {
        var src = new Src { Customer = new Customer { Name = "Grace", Address = new Address { City = "Paris" } } };
        var dto = Build(c => c.CreateMap<Src, FlatRecord>()).Map<FlatRecord>(src);
        Assert.Equal("Grace", dto.CustomerName);
        Assert.Equal("Paris", dto.CustomerAddressCity);
    }
 
    [Fact]
    public void NullIntermediateInAFlattenedPath_GivesDefaultNotAnException()
    {
        var dto = Build(c => c.CreateMap<Src, FlatRecord>()).Map<FlatRecord>(new Src { Customer = new Customer { Name = "G", Address = null } });
        Assert.Equal("G", dto.CustomerName);
        Assert.Null(dto.CustomerAddressCity);
    }
 
    [Fact]
    public void NestedObjectParameter_IsMappedThroughItsOwnMap()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<Address, AddressDto>();
            c.CreateMap<Src, WithAddress>();
        });
        var dto = mapper.Map<WithAddress>(new Src { Id = 1, Address = new Address { City = "Rome" } });
        Assert.Equal("Rome", dto.Address!.City);
    }
 
    [Fact]
    public void CollectionParameters_AreMappedAndCopiedIntoTheRequestedShape()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<Line, LineDto>();
            c.CreateMap<Src, WithLines>();
            c.CreateMap<Src, WithTagSet>();
        });
        var src = new Src { Id = 3, Tags = { "a", "b", "a" }, Lines = { new Line { Sku = "S1", Qty = 2 }, new Line { Sku = "S2", Qty = 5 } } };
 
        var dto = mapper.Map<WithLines>(src);
        Assert.Equal(new[] { new LineDto("S1", 2), new LineDto("S2", 5) }, dto.Lines);
        Assert.Equal(new[] { "a", "b", "a" }, dto.Tags);
        Assert.NotSame(src.Tags, dto.Tags);
 
        Assert.Equal(new HashSet<string> { "a", "b" }, mapper.Map<WithTagSet>(src).Tags);
    }
 
    [Fact]
    public void ConstructorAndInitMembers_AreBothMapped()
    {
        var dto = Build(c => c.CreateMap<Src, MixedRecord>()).Map<MixedRecord>(Sample());
        Assert.Equal(7, dto.Id);        // constructor
        Assert.Equal("Ada", dto.Name);  // init-only property, assigned after construction as before
        Assert.Equal("n", dto.Notes);
    }
 
    [Fact]
    public void ConstructorBoundMember_IsNotAssignedAgainAfterConstruction()
    {
        // The constructor normalizes the name; overwriting it from the source would undo that.
        var dto = Build(c => c.CreateMap<Src, Normalizing>()).Map<Normalizing>(new Src { Name = "  ada  " });
        Assert.Equal("ADA", dto.Name);
    }
 
    [Fact]
    public void ParameterDefault_IsUsedWhenTheSourceHasNoMatchingMember()
    {
        var dto = Build(c => c.CreateMap<Src, WithDefault>()).Map<WithDefault>(Sample());
        Assert.Equal(7, dto.Id);
        Assert.Equal("n/a", dto.Label);
    }
 
    // ---- configuration: ForMember / ForCtorParam / Ignore / Condition / NullSubstitute
 
    [Fact]
    public void ForMember_OnABoundMember_FeedsTheConstructorParameter()
    {
        var dto = Build(c => c.CreateMap<Src, PosRecord>().ForMember(d => d.Name, o => o.MapFrom(s => s.Name + "!")))
            .Map<PosRecord>(Sample());
        Assert.Equal("Ada!", dto.Name);
    }
 
    [Fact]
    public void ForCtorParam_ConfiguresAParameterThatIsNotAMember()
    {
        var dto = Build(c => c.CreateMap<Src, Labeled>().ForCtorParam("label", o => o.MapFrom(s => $"#{s.Id}")))
            .Map<Labeled>(Sample());
        Assert.Equal("#7", dto.Title);
        Assert.Equal(7, dto.Id);
    }
 
    [Fact]
    public void ForCtorParam_RejectsAnUnknownParameterName()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Build(c => c.CreateMap<Src, Labeled>().ForCtorParam("lable", o => o.MapFrom(s => "x"))));
        Assert.Contains("lable", ex.Message);
    }
 
    [Fact]
    public void Ignore_PassesTheDefaultForTheParameter()
    {
        var dto = Build(c => c.CreateMap<Src, PosRecord>().ForMember(d => d.Name, o => o.Ignore())).Map<PosRecord>(Sample());
        Assert.Null(dto.Name);
        Assert.Equal(7, dto.Id);
    }
 
    [Fact]
    public void Condition_False_PassesTheDefault()
    {
        var dto = Build(c => c.CreateMap<Src, PosRecord>().ForMember(d => d.Name, o => o.Condition(s => s.Id > 100)))
            .Map<PosRecord>(Sample());
        Assert.Null(dto.Name);
    }
 
    [Fact]
    public void NullSubstitute_AppliesToAConstructorArgument()
    {
        var dto = Build(c => c.CreateMap<Src, PosRecord>().ForMember(d => d.Name, o => o.NullSubstitute("anon")))
            .Map<PosRecord>(new Src { Id = 1, Name = null });
        Assert.Equal("anon", dto.Name);
    }
 
    [Fact]
    public void NullForANonNullableValueTypeParameter_BecomesDefault()
    {
        var dto = Build(c => c.CreateMap<Src, Scored>()).Map<Scored>(new Src { Id = 1, Score = null });
        Assert.Equal(0, dto.Score);
    }
 
    [Fact]
    public void NullableSourceWithValue_FeedsANonNullableParameter()
    {
        Assert.Equal(9, Build(c => c.CreateMap<Src, Scored>()).Map<Scored>(Sample()).Score);
    }
 
    // ---- constructor selection
 
    [Fact]
    public void TheConstructorWithTheMostSatisfiableParameters_IsChosen()
    {
        var dto = Build(c => c.CreateMap<Src, Manyctors>()).Map<Manyctors>(Sample());
        Assert.Equal("3", dto.Used);
        Assert.Equal(9, dto.Score);
    }
 
    [Fact]
    public void AConstructorWithAnUnsatisfiableParameter_IsSkipped()
    {
        // Only Id and Name exist on this source; the 3-parameter constructor needs Score, which is missing.
        var mapper = Build(c => c.CreateMap<NoScore, Manyctors>());
        var dto = mapper.Map<Manyctors>(new NoScore { Id = 1, Name = "n" });
        Assert.Equal("2", dto.Used);
    }
 
    public class NoScore { public int Id { get; set; } public string? Name { get; set; } }
 
    [Fact]
    public void TiedConstructors_FailWithAClearError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Build(c => c.CreateMap<Src, Ambiguous>()).Map<Ambiguous>(Sample()));
        Assert.Contains("ConstructUsing", ex.Message);
        Assert.Contains(nameof(Ambiguous), ex.Message);
    }
 
    [Fact]
    public void NoUsableConstructor_NamesTheUnsatisfiedParameter()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Build(c => c.CreateMap<Src, NeedsUnknown>()).Map<NeedsUnknown>(Sample()));
        Assert.Contains("unknownThing", ex.Message);
    }
 
    [Fact]
    public void ParameterTypeMismatch_NamesTheParameterAndBothTypes()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Build(c => c.CreateMap<Src, WrongType>()).Map<WrongType>(Sample()));
        Assert.Contains("name", ex.Message);
        Assert.Contains("String", ex.Message);
        Assert.Contains("Customer", ex.Message);
    }
 
    // ---- ConstructUsing
 
    [Fact]
    public void ConstructUsing_SuppliesTheInstance_AndRemainingMembersAreMapped()
    {
        var dto = Build(c => c.CreateMap<Src, PosRecord>().ConstructUsing(s => new PosRecord(s.Id * 10, "fixed")))
            .Map<PosRecord>(Sample());
        // Id/Name are init-only on a positional record, so the normal member mapping still applies after the factory.
        Assert.Equal(7, dto.Id);
        Assert.Equal("Ada", dto.Name);
    }
 
    [Fact]
    public void ConstructUsing_WorksForTypesWithAParameterlessConstructorToo()
    {
        var created = 0;
        var dto = Build(c => c.CreateMap<Src, MutableDto>().ConstructUsing(_ => { created++; return new MutableDto { Tag = "from-factory" }; }))
            .Map<MutableDto>(Sample());
        Assert.Equal(1, created);
        Assert.Equal("from-factory", dto.Tag);
        Assert.Equal("Ada", dto.Name);
    }
 
    public class MutableDto { public string? Name { get; set; } public string Tag { get; set; } = ""; }
 
    [Fact]
    public void ConstructUsing_WithContext_ReceivesTheMappingContext()
    {
        IMappingContext? seen = null;
        Build(c => c.CreateMap<Src, MutableDto>().ConstructUsing((s, ctx) => { seen = ctx; return new MutableDto(); })).Map<MutableDto>(Sample());
        Assert.NotNull(seen);
    }
 
    // ---- unchanged behavior
 
    [Fact]
    public void TypesWithAParameterlessConstructor_KeepTheExistingPath()
    {
        var dto = Build(c => c.CreateMap<Src, MutableDto>()).Map<MutableDto>(Sample());
        Assert.Equal("Ada", dto.Name);
        Assert.Equal("", dto.Tag);
    }
 
    [Fact]
    public void RecordStruct_UsesTheImplicitParameterlessConstructor()
    {
        var dto = Build(c => c.CreateMap<Pt, Pt>()).Map<Pt>(new Pt(1, 2));
        Assert.Equal(new Pt(1, 2), dto);
    }
 
    [Fact]
    public void MapIntoExistingInstance_StillUpdatesAPositionalRecord()
    {
        var existing = new PosRecord(1, "old");
        var result = Build(c => c.CreateMap<Src, PosRecord>()).Map(Sample(), existing);
        Assert.Same(existing, result);
        Assert.Equal(7, result.Id);
        Assert.Equal("Ada", result.Name);
    }
 
    [Fact]
    public void ConvertUsing_TakesPrecedenceOverConstructorMapping()
    {
        var dto = Build(c => c.CreateMap<Src, PosRecord>().ConvertUsing((s, _) => new PosRecord(-1, "converted"))).Map<PosRecord>(Sample());
        Assert.Equal(new PosRecord(-1, "converted"), dto);
    }
 
    // ---- SetIgnoreNullValues
    [Fact]
    public void SetIgnoreNullValues_DoesNotCrashForConstructorBuiltTypes_AndKeepsInitializers()
    {
        var dto = Build(c => c.CreateMap<Src, Noted>(), ignoreNull: true).Map<Noted>(new Src { Id = 4, Notes = null });
        Assert.Equal(4, dto.Id);
        Assert.Null(dto.Notes);        // bound by the constructor: the null is what the source had
        Assert.Equal("keep", dto.Extra);
    }
 
    [Fact]
    public void SetIgnoreNullValues_KeepsTheInitializerOfAnUnboundMember()
    {
        var dto = Build(c => c.CreateMap<Src, MixedRecord>(), ignoreNull: true).Map<MixedRecord>(new Src { Id = 4, Name = null, Notes = null });
        Assert.Equal("initial", dto.Notes);
        Assert.Equal("", dto.Name);
    }
 
    // ---- hooks
    [Fact]
    public void BeforeMap_RunsAfterConstruction_AndAfterMapLast()
    {
        var log = new List<string>();
        var mapper = Build(c => c.CreateMap<MixedSrc, MixedRecord>()
            .ForMember(d => d.Notes, o => o.MapFrom(s => s.Notes + "!"))
            .BeforeMap((s, d) => log.Add($"before id={d.Id} notes={d.Notes}"))
            .AfterMap((s, d) => log.Add($"after id={d.Id} notes={d.Notes}")));
 
        mapper.Map<MixedRecord>(new MixedSrc { Id = 5, Name = "n", Notes = "x" });
 
        Assert.Equal(new[] { "before id=5 notes=initial", "after id=5 notes=x!" }, log);
    }
 
    public class MixedSrc { public int Id { get; set; } public string? Name { get; set; } public string? Notes { get; set; } }
}