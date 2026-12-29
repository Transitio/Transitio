using System.Text.Json;
using Transitio.Mapper;
 
namespace Transitio.Mapper.Tests;
 
// Regression tests for defects found while reviewing ProjectTo.
public class ProjectionReviewTests
{
    public class Src { public string? Name { get; set; } public byte[]? Blob { get; set; } public List<string>? Tags { get; set; } public IEnumerable<Pet>? Pets { get; set; } }
    public class Pet { public string? Name { get; set; } }
    public class PetDto { public string? Name { get; set; } }
 
    public class PrivateSetter { public string? Name { get; private set; } public string? Open { get; set; } }
    public class PrivOnly { private PrivOnly() { } public string? Name { get; set; } }
 
    public class WithBlob { public byte[]? Blob { get; set; } public List<string>? Tags { get; set; } }
    public class PetsDto { public List<PetDto>? Pets { get; set; } }
 
    public class Init { public Init(int id) { Id = id; } public int Id { get; } public string? Name { get; set; } = "init"; }
    public class IdSrc { public int Id { get; set; } public string? Name { get; set; } }
 
    public class BaseA { public string? Name { get; set; } }
    public class DerivedSrc : BaseA { public int Id { get; set; } }
    public class TargetA { public string? Name { get; set; } }
    public class DerivedTarget : TargetA { public int Id { get; set; } }
 
    private static IMapper Build(Action<TransitioConfigBuilder> configure) => new TransitioMapperConfiguration(configure).BuildMapper();
    private static string Json(object? v) => JsonSerializer.Serialize(v);
 
    private static void AssertParity<TS, TD>(IMapper mapper, params TS[] items) where TS : class
        => Assert.Equal(Json(items.Select(i => mapper.Map<TD>(i)).ToList()), Json(items.AsQueryable().ProjectTo<TD>(mapper).ToList()));
 
    [Fact]
    public void MembersWithAPrivateSetter_AreProjectedLikeMap()
    {
        var mapper = Build(c => c.CreateMap<Src, PrivateSetter>());
 
        Assert.Equal("n", new[] { new Src { Name = "n" } }.AsQueryable().ProjectTo<PrivateSetter>(mapper).Single().Name);
        AssertParity<Src, PrivateSetter>(mapper, new Src { Name = "n" });
    }
 
    [Fact]
    public void ANonPublicParameterlessConstructor_IsAccepted_LikeMap()
    {
        var mapper = Build(c => c.CreateMap<Src, PrivOnly>());
 
        Assert.Equal("n", new[] { new Src { Name = "n" } }.AsQueryable().ProjectTo<PrivOnly>(mapper).Single().Name);
    }
 
    [Fact]
    public void NullPassThroughCollections_StayNull_LikeMap()
    {
        var mapper = Build(c => { c.CreateMap<Src, WithBlob>(); });
 
        AssertParity<Src, WithBlob>(mapper, new Src { Blob = null, Tags = null }, new Src { Blob = new byte[] { 1 }, Tags = new() { "a" } });
    }
 
    [Fact]
    public void AnIgnoredSettableMember_OnAConstructorBuiltDestination_KeepsItsInitializer_LikeMap()
    {
        var mapper = Build(c => c.CreateMap<IdSrc, Init>().ForMember(d => d.Name, o => o.Ignore()));
        var src = new IdSrc { Id = 1, Name = "x" };
 
        Assert.Equal("init", mapper.Map<Init>(src).Name);
        Assert.Equal("init", new[] { src }.AsQueryable().ProjectTo<Init>(mapper).Single().Name);
    }
 
    [Fact]
    public void AnEmptyForMember_DoesNotHideAnIncludedProjectableConfiguration()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<BaseA, TargetA>().ForMember(d => d.Name, o => o.MapFromExpression(s => "base"));
            c.CreateMap<DerivedSrc, DerivedTarget>().Include<BaseA, TargetA>().ForMember(d => d.Name, o => { });
        });
 
        Assert.Equal("base", new[] { new DerivedSrc { Name = "src" } }.AsQueryable().ProjectTo<DerivedTarget>(mapper).Single().Name);
        Assert.Equal("base", mapper.Map<DerivedTarget>(new DerivedSrc { Name = "src" }).Name);
    }
}