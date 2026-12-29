using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Transitio.Mapper;
 
namespace Transitio.Integration.Tests;
 
// Proves what in-memory tests cannot: that ProjectTo produces expressions a real provider translates to SQL, and
// that only the needed columns are read. SQLite in-memory, one connection kept open for the context's lifetime.
public class EfCoreProjectionTests : IDisposable
{
    public class ShopCustomer { public int Id { get; set; } public string Name { get; set; } = ""; public string? City { get; set; } public string InternalNotes { get; set; } = ""; public int Age { get; set; } }
    public class ShopLine { public int Id { get; set; } public int ShopOrderId { get; set; } public string Sku { get; set; } = ""; public int Cents { get; set; } public int Quantity { get; set; } public string Secret { get; set; } = ""; }
    public class ShopOrder
    {
        public int Id { get; set; }
        public string? Reference { get; set; }
        public string ConfidentialMemo { get; set; } = ""; public byte[]? Blob { get; set; } public List<string>? Tags { get; set; }
        public int? ShopCustomerId { get; set; }
        public ShopCustomer? ShopCustomer { get; set; }
        public List<ShopLine> Lines { get; set; } = new();
    }
 
    public class ShopContext : DbContext
    {
        public ShopContext(DbContextOptions<ShopContext> options) : base(options) { }
        public DbSet<ShopOrder> Orders => Set<ShopOrder>();
    }
 
    public class OrderSummary { public int Id { get; set; } public string? Reference { get; set; } }
    public class OrderFlat { public int Id { get; set; } public string? ShopCustomerName { get; set; } public string? ShopCustomerCity { get; set; } }
    public class CustomerCard { public string? Name { get; set; } public string? City { get; set; } }
    public class OrderCard { public int Id { get; set; } public CustomerCard? ShopCustomer { get; set; } }
    public class LineRow { public string? Sku { get; set; } public int Quantity { get; set; } }
    public class OrderWithLines { public int Id { get; set; } public List<LineRow> Lines { get; set; } = new(); }
    public class OrderTotal { public int Id { get; set; } public int Total { get; set; } public string? Label { get; set; } }
    public class FlatAge { public int Id { get; set; } public int ShopCustomerId2 { get; set; } public int ShopCustomerAge { get; set; } public int? ShopCustomerMaybe { get; set; } }
    public record FlatAgeRec(int Id, int ShopCustomerAge);
    public class NullableAge { public int Id { get; set; } public int? ShopCustomerAge { get; set; } }
    public record NullableAgeRec(int Id, int? ShopCustomerAge);
    public class BlobDto { public int Id { get; set; } public byte[]? Blob { get; set; } public List<string>? Tags { get; set; } }
    public record OrderRecord(int Id, string? Reference, IReadOnlyList<LineRow> Lines);
 
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ShopContext _db;
    private readonly IMapper _mapper;
 
    public EfCoreProjectionTests()
    {
        _connection.Open();
        _db = new ShopContext(new DbContextOptionsBuilder<ShopContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
 
        var ada = new ShopCustomer { Name = "Ada", City = "Oslo", InternalNotes = "vip", Age = 36 };
        _db.Orders.Add(
            new ShopOrder
            {
                Reference = "R1", ConfidentialMemo = "m1", ShopCustomer = ada,
                Lines = { new ShopLine { Sku = "A", Cents = 150, Quantity = 2, Secret = "s" }, new ShopLine { Sku = "B", Cents = 200, Quantity = 1, Secret = "s" } },
            });
        _db.SaveChanges(); // separate saves keep ids deterministic (EF orders inserts by dependency)
        _db.Orders.Add(
            new ShopOrder { Reference = null, ConfidentialMemo = "m2", Lines = { new ShopLine { Sku = "C", Cents = 10, Quantity = 5, Secret = "s" } } });
        _db.SaveChanges();
 
        _mapper = new TransitioMapperConfiguration(c =>
        {
            c.CreateMap<ShopOrder, OrderSummary>();
            c.CreateMap<ShopOrder, OrderFlat>();
            c.CreateMap<ShopCustomer, CustomerCard>();
            c.CreateMap<ShopOrder, OrderCard>();
            c.CreateMap<ShopLine, LineRow>();
            c.CreateMap<ShopOrder, OrderWithLines>();
            c.CreateMap<ShopOrder, OrderRecord>();
            c.CreateMap<ShopOrder, FlatAge>();
            c.CreateMap<ShopOrder, FlatAgeRec>();
            c.CreateMap<ShopOrder, NullableAge>();
            c.CreateMap<ShopOrder, NullableAgeRec>();
            c.CreateMap<ShopOrder, BlobDto>();
            c.CreateMap<ShopOrder, OrderTotal>()
                .ForMember(d => d.Total, o => o.MapFromExpression(s => s.Lines.Sum(l => l.Cents * l.Quantity)))
                .ForMember(d => d.Label, o => o.MapFromExpression(s => s.Reference ?? "none"));
        }).BuildMapper();
    }
 
    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
 
    [Fact]
    public void SelectsOnlyTheColumnsTheDestinationNeeds()
    {
        var query = _db.Orders.OrderBy(o => o.Id).ProjectTo<OrderSummary>(_mapper);
 
        var sql = query.ToQueryString();
        var rows = query.ToList();
 
        Assert.DoesNotContain("ConfidentialMemo", sql);
        Assert.DoesNotContain("ShopCustomerId", sql);
        Assert.Equal(new (int, string?)[] { (1, "R1"), (2, null) }, rows.Select(r => (r.Id, r.Reference)));
    }
 
    [Fact]
    public void FlattenedMembers_TranslateToAJoin_AndTolerateAMissingParent()
    {
        var query = _db.Orders.OrderBy(o => o.Id).ProjectTo<OrderFlat>(_mapper);
 
        Assert.DoesNotContain("InternalNotes", query.ToQueryString());
        var rows = query.ToList();
 
        Assert.Equal(("Ada", "Oslo"), (rows[0].ShopCustomerName, rows[0].ShopCustomerCity));
        Assert.Equal((null, null), (rows[1].ShopCustomerName, rows[1].ShopCustomerCity));
    }
 
    [Fact]
    public void NestedObject_IsNullWhenTheRelatedRowIsMissing()
    {
        var rows = _db.Orders.OrderBy(o => o.Id).ProjectTo<OrderCard>(_mapper).ToList();
 
        Assert.Equal("Ada", rows[0].ShopCustomer!.Name);
        Assert.Null(rows[1].ShopCustomer);
    }
 
    [Fact]
    public void CollectionOfMappedElements_IsLoadedWithoutTheUnusedColumns()
    {
        var query = _db.Orders.OrderBy(o => o.Id).ProjectTo<OrderWithLines>(_mapper);
 
        var sql = query.ToQueryString();
        var rows = query.ToList();
 
        Assert.DoesNotContain("Secret", sql);
        Assert.DoesNotContain("Cents", sql);
        Assert.Equal(new[] { "A", "B" }, rows[0].Lines.Select(l => l.Sku).OrderBy(x => x));
        Assert.Equal(5, rows[1].Lines.Single().Quantity);
    }
 
    [Fact]
    public void MapFromExpression_AggregatesInSql()
    {
        var query = _db.Orders.OrderBy(o => o.Id).ProjectTo<OrderTotal>(_mapper);
 
        Assert.Contains("SUM", query.ToQueryString().ToUpperInvariant());
        var rows = query.ToList();
 
        Assert.Equal(new[] { 500, 50 }, rows.Select(r => r.Total));
        Assert.Equal(new[] { "R1", "none" }, rows.Select(r => r.Label));
    }
 
    [Fact]
    public void PositionalRecord_WithACollectionParameter_Translates()
    {
        var rows = _db.Orders.OrderBy(o => o.Id).ProjectTo<OrderRecord>(_mapper).ToList();
 
        Assert.Equal(1, rows[0].Id);
        Assert.Equal(2, rows[0].Lines.Count);
        Assert.Equal("C", rows[1].Lines.Single().Sku);
    }
 
    [Fact]
    public void ProjectTo_ComposesWithWhereAndPaging()
    {
        var rows = _db.Orders.Where(o => o.Reference != null).OrderBy(o => o.Id).Skip(0).Take(5).ProjectTo<OrderSummary>(_mapper).ToList();
 
        Assert.Equal("R1", Assert.Single(rows).Reference);
    }
 
    [Fact]
    public void FlatteningIntoANonNullableValue_ThroughAMissingParent_YieldsTheDefault()
    {
        var rows = _db.Orders.OrderBy(o => o.Id).ProjectTo<FlatAge>(_mapper).ToList();
        var records = _db.Orders.OrderBy(o => o.Id).ProjectTo<FlatAgeRec>(_mapper).ToList();
 
        Assert.Equal(new[] { 36, 0 }, rows.Select(r => r.ShopCustomerAge));
        Assert.Equal(new[] { 36, 0 }, records.Select(r => r.ShopCustomerAge));
    }
 
    [Fact]
    public void FlatteningIntoANullableValue_ThroughAMissingParent_YieldsNull()
    {
        var rows = _db.Orders.OrderBy(o => o.Id).ProjectTo<NullableAge>(_mapper).ToList();
        var records = _db.Orders.OrderBy(o => o.Id).ProjectTo<NullableAgeRec>(_mapper).ToList();
 
        Assert.Equal(new int?[] { 36, null }, rows.Select(r => r.ShopCustomerAge));
        Assert.Equal(new int?[] { 36, null }, records.Select(r => r.ShopCustomerAge));
    }
 
    [Fact]
    public void NullByteArrayAndListColumns_PassThrough()
    {
        var rows = _db.Orders.OrderBy(o => o.Id).ProjectTo<BlobDto>(_mapper).ToList();
 
        Assert.All(rows, r => Assert.Null(r.Blob));
    }
}