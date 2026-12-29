using System.Linq.Expressions;
using System.Text.Json;
using Transitio.Mapper;
 
namespace Transitio.Mapper.Tests;
 
public class ProjectionTests
{
    // ---- models
 
    public enum Status { New, Paid }
 
    public class Address { public string? City { get; set; } public string? Zip { get; set; } }
    public class Customer { public string? Name { get; set; } public Address? Address { get; set; } }
    public class Line { public int Id { get; set; } public string? Sku { get; set; } public decimal Price { get; set; } public int Quantity { get; set; } }
    public class Order
    {
        public int Id { get; set; }
        public string? Reference { get; set; }
        public DateTime Placed { get; set; }
        public int Discount { get; set; }
        public Status Status { get; set; }
        public Customer? Customer { get; set; }
        public List<Line> Lines { get; set; } = new();
        public string[] Tags { get; set; } = Array.Empty<string>();
    }
 
    public class AddressDto { public string? City { get; set; } public string? Zip { get; set; } }
    public class CustomerDto { public string? Name { get; set; } public AddressDto? Address { get; set; } }
    public class LineDto { public int Id { get; set; } public string? Sku { get; set; } public decimal Price { get; set; } }
 
    public class SimpleDto { public int Id { get; set; } public string? Reference { get; set; } public DateTime Placed { get; set; } public Status Status { get; set; } }
    public class NullableDto { public int? Discount { get; set; } public int Id { get; set; } }
    public class FlatDto { public int Id { get; set; } public string? CustomerName { get; set; } public string? CustomerAddressCity { get; set; } }
    public class NestedDto { public int Id { get; set; } public CustomerDto? Customer { get; set; } }
    public class ListDto { public int Id { get; set; } public List<LineDto> Lines { get; set; } = new(); public List<string> Tags { get; set; } = new(); }
    public class ArrayDto { public LineDto[] Lines { get; set; } = Array.Empty<LineDto>(); public string[] Tags { get; set; } = Array.Empty<string>(); }
    public class InterfaceDto
    {
        public IReadOnlyList<LineDto>? Lines { get; set; }
    }
    public class EnumerableDto { public IEnumerable<LineDto>? Lines { get; set; } public ICollection<string>? Tags { get; set; } }
    public class CustomDto { public int Id { get; set; } public decimal Total { get; set; } public string? Label { get; set; } public string? Ignored { get; set; } = "init"; }
 
    public record OrderRecord(int Id, string? Reference, string? CustomerName, IReadOnlyList<LineDto> Lines);
    public record WithDefaults(int Id, string Note = "none", int Count = 7);
    public class MixedCtor
    {
        public MixedCtor(int id) => Id = id;
        public int Id { get; }
        public string? Reference { get; set; }
        public string? CustomerAddressCity { get; set; }
    }
 
    private static Order SampleOrder(int id) => new()
    {
        Id = id, Reference = id % 2 == 0 ? "ref" + id : null, Placed = new DateTime(2026, 1, id), Discount = id * 5, Status = (Status)(id % 2),
        Customer = new Customer { Name = "Cust" + id, Address = new Address { City = "City" + id, Zip = "Z" + id } },
        Lines = { new Line { Id = id * 10, Sku = "A", Price = 1.5m * id, Quantity = id }, new Line { Id = id * 10 + 1, Sku = "B", Price = 2m, Quantity = 1 } },
        Tags = new[] { "t" + id, "u" },
    };
 
    private static List<Order> Orders() => Enumerable.Range(1, 4).Select(SampleOrder).ToList();
 
    private static IMapper Build(Action<TransitioConfigBuilder> configure)
        => new TransitioMapperConfiguration(configure).BuildMapper();
 
    private static string Json(object? value) => JsonSerializer.Serialize(value);
 
    private static void AssertParity<TSource, TDestination>(IMapper mapper, IEnumerable<TSource> items)
        where TSource : class
    {
        var list = items.ToList();
        var expected = list.Select(i => mapper.Map<TDestination>(i)).ToList();
        var actual = list.AsQueryable().ProjectTo<TDestination>(mapper).ToList();
 
        Assert.Equal(Json(expected), Json(actual));
    }
 
    // ---- parity with Map
 
    [Fact]
    public void SimpleMembers_MatchMap()
        => AssertParity<Order, SimpleDto>(Build(c => c.CreateMap<Order, SimpleDto>()), Orders());
 
    [Fact]
    public void NullableWidening_ThroughMapFromExpression_Works()
    {
        var mapper = Build(c => c.CreateMap<Order, NullableDto>().ForMember(d => d.Discount, o => o.MapFromExpression(s => s.Discount)));
        var projected = Orders().AsQueryable().ProjectTo<NullableDto>(mapper).ToList();
 
        Assert.Equal(new int?[] { 5, 10, 15, 20 }, projected.Select(p => p.Discount));
    }
 
    [Fact]
    public void Flattening_MatchesMap()
        => AssertParity<Order, FlatDto>(Build(c => c.CreateMap<Order, FlatDto>()), Orders());
 
    [Fact]
    public void NestedObjects_MatchMap_IncludingANullNestedObject()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<Address, AddressDto>();
            c.CreateMap<Customer, CustomerDto>();
            c.CreateMap<Order, NestedDto>();
        });
        var orders = Orders();
        orders[1].Customer = null;
        orders[2].Customer!.Address = null;
 
        AssertParity<Order, NestedDto>(mapper, orders);
        Assert.Null(orders.AsQueryable().ProjectTo<NestedDto>(mapper).ToList()[1].Customer);
    }
 
    [Fact]
    public void ListsOfMappedElements_AndOfPrimitives_MatchMap()
        => AssertParity<Order, ListDto>(Build(c => { c.CreateMap<Line, LineDto>(); c.CreateMap<Order, ListDto>(); }), Orders());
 
    [Fact]
    public void ArraysAsTheDestination_MatchMap()
        => AssertParity<Order, ArrayDto>(Build(c => { c.CreateMap<Line, LineDto>(); c.CreateMap<Order, ArrayDto>(); }), Orders());
 
    [Fact]
    public void InterfaceCollections_MatchMap()
    {
        AssertParity<Order, InterfaceDto>(Build(c => { c.CreateMap<Line, LineDto>(); c.CreateMap<Order, InterfaceDto>(); }), Orders());
        AssertParity<Order, EnumerableDto>(Build(c => { c.CreateMap<Line, LineDto>(); c.CreateMap<Order, EnumerableDto>(); }), Orders());
    }
 
    [Fact]
    public void IgnoredMember_IsLeftAtItsInitializer_LikeMap()
        => AssertParity<Order, CustomDto>(
            Build(c => c.CreateMap<Order, CustomDto>()
                .ForMember(d => d.Total, o => o.Ignore())
                .ForMember(d => d.Label, o => o.Ignore())
                .ForMember(d => d.Ignored, o => o.Ignore())), Orders());
 
    [Fact]
    public void MapFromExpression_DrivesBothMapAndProjection()
    {
        var mapper = Build(c => c.CreateMap<Order, CustomDto>()
            .ForMember(d => d.Total, o => o.MapFromExpression(s => s.Lines.Sum(l => l.Price * l.Quantity)))
            .ForMember(d => d.Label, o => o.MapFromExpression(s => s.Reference ?? "none"))
            .ForMember(d => d.Ignored, o => o.Ignore()));
 
        AssertParity<Order, CustomDto>(mapper, Orders());
        Assert.Equal("none", mapper.Map<CustomDto>(SampleOrder(1)).Label);
    }
 
    // ---- Include / ReverseMap
 
    public class BaseSource { public int Id { get; set; } public string? Name { get; set; } }
    public class DerivedSource : BaseSource { public string? Extra { get; set; } }
    public class BaseTarget { public int Id { get; set; } public string? Name { get; set; } }
    public class DerivedTarget : BaseTarget { public string? Extra { get; set; } }
 
    [Fact]
    public void IncludedBaseMap_Configuration_IsApplied()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<BaseSource, BaseTarget>().ForMember(d => d.Name, o => o.MapFromExpression(s => s.Name + "!"));
            c.CreateMap<DerivedSource, DerivedTarget>().Include<BaseSource, BaseTarget>();
        });
        var items = new[] { new DerivedSource { Id = 1, Name = "a", Extra = "x" } };
 
        AssertParity<DerivedSource, DerivedTarget>(mapper, items);
        Assert.Equal("a!", items.AsQueryable().ProjectTo<DerivedTarget>(mapper).Single().Name);
    }
 
    [Fact]
    public void DerivedForMember_OverridesTheIncludedOne()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<BaseSource, BaseTarget>().ForMember(d => d.Name, o => o.MapFromExpression(s => "base"));
            c.CreateMap<DerivedSource, DerivedTarget>().Include<BaseSource, BaseTarget>()
                .ForMember(d => d.Name, o => o.MapFromExpression(s => "derived"));
        });
 
        Assert.Equal("derived", new[] { new DerivedSource() }.AsQueryable().ProjectTo<DerivedTarget>(mapper).Single().Name);
    }
 
    [Fact]
    public void ReverseMap_Projects()
    {
        var mapper = Build(c => c.CreateMap<Order, SimpleDto>().ReverseMap());
        var dtos = new[] { new SimpleDto { Id = 3, Reference = "r", Placed = new DateTime(2026, 2, 2), Status = Status.Paid } };
 
        var back = dtos.AsQueryable().ProjectTo<Order>(mapper).Single();
 
        Assert.Equal(3, back.Id);
        Assert.Equal("r", back.Reference);
    }
 
    // ---- constructor-built destinations
 
    [Fact]
    public void PositionalRecord_MatchesMap()
    {
        var mapper = Build(c => { c.CreateMap<Line, LineDto>(); c.CreateMap<Order, OrderRecord>(); });
        AssertParity<Order, OrderRecord>(mapper, Orders());
    }
 
    [Fact]
    public void RecordParameter_FromForCtorParam_WithMapFromExpression()
    {
        var mapper = Build(c => c.CreateMap<Order, WithDefaults>().ForCtorParam("note", o => o.MapFromExpression(s => "ref:" + s.Reference)));
        AssertParity<Order, WithDefaults>(mapper, Orders());
        Assert.Equal(7, Orders().AsQueryable().ProjectTo<WithDefaults>(mapper).First().Count);
    }
 
    [Fact]
    public void Record_DeclaredDefaults_AreUsed_WhenNothingMatches()
    {
        var mapper = Build(c => c.CreateMap<Order, WithDefaults>());
        var first = Orders().AsQueryable().ProjectTo<WithDefaults>(mapper).First();
        Assert.Equal(("none", 7), (first.Note, first.Count));
        AssertParity<Order, WithDefaults>(mapper, Orders());
    }
 
    [Fact]
    public void ConstructorPlusSettableMembers_MatchMap()
        => AssertParity<Order, MixedCtor>(Build(c => c.CreateMap<Order, MixedCtor>()), Orders());
 
    // ---- refusals
 
    private static InvalidOperationException Refused(Action<TransitioConfigBuilder> configure)
    {
        var mapper = Build(configure);
        return Assert.Throws<InvalidOperationException>(() => mapper.ProjectionFor<Order, CustomDto>());
    }
 
    [Fact]
    public void DelegateMapFrom_IsRefused_NamingMemberAndFix()
    {
        var ex = Refused(c => c.CreateMap<Order, CustomDto>().ForMember(d => d.Label, o => o.MapFrom(s => s.Reference)));
        Assert.Contains("member 'Label'", ex.Message);
        Assert.Contains("MapFromExpression", ex.Message);
        Assert.Contains("Order -> CustomDto", ex.Message);
    }
 
    [Fact]
    public void ContextMapFrom_IsRefused()
        => Assert.Contains("MapFrom delegate", Refused(c => c.CreateMap<Order, CustomDto>().ForMember(d => d.Label, o => o.MapFrom((s, ctx) => s.Reference!))).Message);
 
    [Fact]
    public void Condition_IsRefused()
        => Assert.Contains("Condition", Refused(c => c.CreateMap<Order, CustomDto>().ForMember(d => d.Label, o => o.Condition(s => s.Id > 1))).Message);
 
    [Fact]
    public void NullSubstitute_IsRefused()
        => Assert.Contains("NullSubstitute", Refused(c => c.CreateMap<Order, CustomDto>().ForMember(d => d.Label, o => o.NullSubstitute("x"))).Message);
 
    [Fact]
    public void ConvertUsing_Using_ConstructUsing_AndHooks_AreRefused()
    {
        Assert.Contains("ConvertUsing", Refused(c => c.CreateMap<Order, CustomDto>().ConvertUsing((s, ctx) => new CustomDto())).Message);
        Assert.Contains("Using(", Refused(c => c.CreateMap<Order, CustomDto>().Using(s => new CustomDto())).Message);
        Assert.Contains("ConstructUsing", Refused(c => c.CreateMap<Order, CustomDto>().ConstructUsing(s => new CustomDto())).Message);
        Assert.Contains("BeforeMap", Refused(c => c.CreateMap<Order, CustomDto>().BeforeMap((s, d) => { })).Message);
        Assert.Contains("BeforeMap/AfterMap", Refused(c => c.CreateMap<Order, CustomDto>().AfterMap((s, d) => { })).Message);
    }
 
    public class HashSetDto { public HashSet<LineDto>? Lines { get; set; } }
    public class MismatchDto { public string? Id { get; set; } }
 
    [Fact]
    public void UnsupportedCollectionShape_AndTypeMismatch_AreRefused()
    {
        var mapper = Build(c => { c.CreateMap<Line, LineDto>(); c.CreateMap<Order, HashSetDto>(); c.CreateMap<Order, MismatchDto>(); });
 
        Assert.Contains("HashSet", Assert.Throws<InvalidOperationException>(() => mapper.ProjectionFor<Order, HashSetDto>()).Message);
        var mismatch = Assert.Throws<InvalidOperationException>(() => mapper.ProjectionFor<Order, MismatchDto>());
        Assert.Contains("member 'Id' is Int32 but the destination is String", mismatch.Message);
    }
 
    [Fact]
    public void MissingMap_IsRefused()
    {
        var mapper = Build(_ => { });
        Assert.Contains("no map is configured", Assert.Throws<InvalidOperationException>(() => mapper.ProjectionFor<Order, SimpleDto>()).Message);
    }
 
    [Fact]
    public void NestedMapWithADelegate_IsRefused_ThroughTheParent()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<Address, AddressDto>().ForMember(d => d.City, o => o.MapFrom(s => s.City));
            c.CreateMap<Customer, CustomerDto>();
            c.CreateMap<Order, NestedDto>();
        });
 
        var ex = Assert.Throws<InvalidOperationException>(() => mapper.ProjectionFor<Order, NestedDto>());
        Assert.Contains("Address -> AddressDto", ex.Message);
    }
 
    public record NeedsMore(int Id, Status Missing);
    public class TwoCtors { public TwoCtors(int id) { } public TwoCtors(string reference) { } }
    public record DelegateParam(int Id, string Label);
 
    [Fact]
    public void ConstructorProblems_AreRefused()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<Order, NeedsMore>();
            c.CreateMap<Order, TwoCtors>();
            c.CreateMap<Order, DelegateParam>().ForCtorParam("label", o => o.MapFrom(s => s.Reference!));
        });
 
        Assert.Contains("no constructor", Assert.Throws<InvalidOperationException>(() => mapper.ProjectionFor<Order, NeedsMore>()).Message);
        Assert.Contains("ambiguous", Assert.Throws<InvalidOperationException>(() => mapper.ProjectionFor<Order, TwoCtors>()).Message);
        var delegateMessage = Assert.Throws<InvalidOperationException>(() => mapper.ProjectionFor<Order, DelegateParam>()).Message;
        Assert.Contains("constructor parameter 'Label'", delegateMessage);
        Assert.Contains("MapFromExpression", delegateMessage);
    }
 
    public class OrderWithBack { public int Id { get; set; } public List<LineWithBack> Lines { get; set; } = new(); }
    public class LineWithBack { public int Id { get; set; } public OrderWithBack? Order { get; set; } }
    public class OrderWithBackDto { public int Id { get; set; } public List<LineWithBackDto> Lines { get; set; } = new(); }
    public class LineWithBackDto { public int Id { get; set; } public OrderWithBackDto? Order { get; set; } }
 
    [Fact]
    public void MapsThatReachThemselves_AreRefused_WithThePath()
    {
        var mapper = Build(c => { c.CreateMap<OrderWithBack, OrderWithBackDto>(); c.CreateMap<LineWithBack, LineWithBackDto>(); });
 
        var ex = Assert.Throws<InvalidOperationException>(() => mapper.ProjectionFor<OrderWithBack, OrderWithBackDto>());
 
        Assert.Contains("reach themselves", ex.Message);
        Assert.Contains("OrderWithBack=>OrderWithBackDto -> LineWithBack=>LineWithBackDto -> OrderWithBack=>OrderWithBackDto", ex.Message);
    }
 
    [Fact]
    public void BreakingTheLoop_WithIgnore_Works()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<OrderWithBack, OrderWithBackDto>();
            c.CreateMap<LineWithBack, LineWithBackDto>().ForMember(d => d.Order, o => o.Ignore());
        });
 
        var order = new OrderWithBack { Id = 1, Lines = { new LineWithBack { Id = 2 } } };
        var dto = new[] { order }.AsQueryable().ProjectTo<OrderWithBackDto>(mapper).Single();
 
        Assert.Equal(2, dto.Lines.Single().Id);
        Assert.Null(dto.Lines.Single().Order);
    }
 
    // ---- expression shape, caching, entry points
 
    private sealed class TranslatabilityCheck : ExpressionVisitor
    {
        public List<string> Problems { get; } = new();
 
        protected override Expression VisitInvocation(InvocationExpression node) { Problems.Add("Invoke"); return base.VisitInvocation(node); }
 
        protected override Expression VisitConstant(ConstantExpression node)
        {
            if (node.Value is Delegate) Problems.Add("delegate constant");
            if (node.Value != null && node.Type.IsClass && node.Type != typeof(string) && !node.Type.IsArray)
                Problems.Add("object constant " + node.Type.Name);
            return base.VisitConstant(node);
        }
 
        protected override Expression VisitBlock(BlockExpression node) { Problems.Add("Block"); return base.VisitBlock(node); }
    }
 
    [Fact]
    public void TheProjection_ContainsNoInvocationsDelegatesClosuresOrBlocks()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<Address, AddressDto>();
            c.CreateMap<Customer, CustomerDto>();
            c.CreateMap<Line, LineDto>();
            c.CreateMap<Order, NestedDto>();
            c.CreateMap<Order, OrderRecord>();
            c.CreateMap<Order, CustomDto>().ForMember(d => d.Total, o => o.MapFromExpression(s => s.Lines.Sum(l => l.Price)));
        });
 
        foreach (var (s, d) in new[] { (typeof(Order), typeof(NestedDto)), (typeof(Order), typeof(OrderRecord)), (typeof(Order), typeof(CustomDto)) })
        {
            var check = new TranslatabilityCheck();
            check.Visit(((IProjectionMapper)mapper).GetProjection(s, d));
            Assert.Empty(check.Problems);
        }
    }
 
    [Fact]
    public void TheProjection_UsesSelectForCollections_AndIsCached()
    {
        var mapper = Build(c => { c.CreateMap<Line, LineDto>(); c.CreateMap<Order, ListDto>(); });
        var projection = (IProjectionMapper)mapper;
 
        var first = projection.GetProjection<Order, ListDto>();
 
        Assert.Contains("Select", first.ToString());
        Assert.Contains("ToList", first.ToString());
        Assert.Same(first, projection.GetProjection<Order, ListDto>());
        Assert.Same(first, projection.GetProjection(typeof(Order), typeof(ListDto)));
    }
 
    [Fact]
    public void ProjectTo_ComposesWithTheRestOfTheQuery()
    {
        var mapper = Build(c => c.CreateMap<Order, SimpleDto>());
 
        var result = Orders().AsQueryable().Where(o => o.Id > 2).OrderByDescending(o => o.Id).ProjectTo<SimpleDto>(mapper).Select(d => d.Id).ToList();
 
        Assert.Equal(new[] { 4, 3 }, result);
    }
 
    [Fact]
    public void ProjectTo_ArgumentChecks_AndForeignMappers()
    {
        var mapper = Build(c => c.CreateMap<Order, SimpleDto>());
        IQueryable<Order> query = Orders().AsQueryable();
 
        Assert.Throws<ArgumentNullException>(() => ((IQueryable)null!).ProjectTo<SimpleDto>(mapper));
        Assert.Throws<ArgumentNullException>(() => query.ProjectTo<SimpleDto>(null!));
        Assert.Throws<NotSupportedException>(() => query.ProjectTo<SimpleDto>(new ForeignMapper()));
    }
 
    private sealed class ForeignMapper : IMapper
    {
        public TDestination Map<TDestination>(object source) => throw new NotImplementedException();
    }
 
    // ---- Map behavior stays as it was
 
    [Fact]
    public void MapFrom_StillAcceptsLambdasWithNullPropagation_AndClearsAnEarlierExpression()
    {
        var mapper = Build(c =>
        {
            c.CreateMap<Order, CustomDto>()
                .ForMember(d => d.Label, o =>
                {
                    o.MapFromExpression(s => s.Reference);
                    o.MapFrom(s => s.Customer?.Name!);   // would not compile as an expression tree
                });
        });
 
        Assert.Equal("Cust1", mapper.Map<CustomDto>(SampleOrder(1)).Label);
        Assert.Contains("MapFrom delegate", Assert.Throws<InvalidOperationException>(() => mapper.ProjectionFor<Order, CustomDto>()).Message);
    }
 
    [Fact]
    public void FlatteningThroughANullObject_ThrowsOnAnInMemoryQueryable_AsDocumented()
    {
        var mapper = Build(c => c.CreateMap<Order, FlatDto>());
        var order = SampleOrder(1);
        order.Customer = null;
 
        Assert.Throws<NullReferenceException>(() => new[] { order }.AsQueryable().ProjectTo<FlatDto>(mapper).ToList());
    }
 
    [Fact]
    public void MapFromExpression_NullExpression_Throws()
        => Assert.Throws<ArgumentNullException>(() =>
            Build(c => c.CreateMap<Order, CustomDto>().ForMember(d => d.Label, o => o.MapFromExpression<string>(null!))));
}
 
internal static class ProjectionTestExtensions
{
    public static LambdaExpression ProjectionFor<TSource, TDestination>(this IMapper mapper)
        => ((IProjectionMapper)mapper).GetProjection(typeof(TSource), typeof(TDestination));
}