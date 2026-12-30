using Transitio.Mapper;
using Xunit;
 
namespace Transitio.Mapper.Tests;
 
public class FlatteningTests
{
    public class Address { public string? City { get; set; } public string? Zip { get; set; } }
    public class Customer { public string? Name { get; set; } public Address? Address { get; set; } public int? Age { get; set; } }
    public class Order { public int Id { get; set; } public Customer? Customer { get; set; } public Address? ShipTo { get; set; } }
 
    public class OrderDto
    {
        public int Id { get; set; }
        public string? CustomerName { get; set; }
        public string? CustomerAddressCity { get; set; }
        public int? CustomerAge { get; set; }
        public string? ShipToZip { get; set; }
        public string? Unrelated { get; set; }
    }
 
    private static TransitioMapperConfiguration Config(Action<TransitioConfigBuilder>? extra = null)
        => new(c => { c.CreateMap<Order, OrderDto>(); extra?.Invoke(c); });
 
    private static Order Full() => new()
    {
        Id = 1,
        Customer = new Customer { Name = "Ada", Age = 36, Address = new Address { City = "Oslo", Zip = "0150" } },
        ShipTo = new Address { Zip = "9999" },
    };
 
    [Fact]
    public void FlattensNestedPropertiesByPascalCaseConvention()
    {
        var dto = Config().BuildMapper().Map<OrderDto>(Full());
 
        Assert.Equal("Ada", dto.CustomerName);
        Assert.Equal("Oslo", dto.CustomerAddressCity);   // two levels deep
        Assert.Equal(36, dto.CustomerAge);               // int? -> int?
        Assert.Equal("9999", dto.ShipToZip);
        Assert.Equal(1, dto.Id);
        Assert.Null(dto.Unrelated);
    }
 
    [Fact]
    public void NullIntermediate_LeavesTheDestinationAtDefault_WithoutThrowing()
    {
        var dto = Config().BuildMapper().Map<OrderDto>(new Order { Id = 2, Customer = null, ShipTo = null });
 
        Assert.Equal(2, dto.Id);
        Assert.Null(dto.CustomerName);
        Assert.Null(dto.CustomerAddressCity);
        Assert.Null(dto.ShipToZip);
 
        var half = Config().BuildMapper().Map<OrderDto>(new Order { Customer = new Customer { Name = "n", Address = null } });
        Assert.Equal("n", half.CustomerName);
        Assert.Null(half.CustomerAddressCity);
    }
 
    [Fact]
    public void FlatteningAlsoWorks_WhenMappingIntoAnExistingInstance_AndSkipsNullIntermediates()
    {
        var mapper = Config().BuildMapper();
 
        var dto = new OrderDto { CustomerName = "stale", CustomerAddressCity = "stale-city" };
        mapper.Map(new Order { Customer = new Customer { Name = "Ada", Address = null } }, dto);
 
        Assert.Equal("Ada", dto.CustomerName);
        Assert.Equal("stale-city", dto.CustomerAddressCity);   // null intermediate: not overwritten
    }
 
    [Fact]
    public void ForMember_Overrides_AndIgnoreDisablesAFlattenedMember()
    {
        var mapper = new TransitioMapperConfiguration(c => c.CreateMap<Order, OrderDto>()
            .ForMember(d => d.CustomerName, o => o.MapFrom(s => "custom"))
            .ForMember(d => d.CustomerAge, o => o.Ignore())).BuildMapper();
 
        var dto = mapper.Map<OrderDto>(Full());
 
        Assert.Equal("custom", dto.CustomerName);
        Assert.Null(dto.CustomerAge);
        Assert.Equal("Oslo", dto.CustomerAddressCity);
    }
 
    public class Exact { public string? CustomerName { get; set; } public Customer? Customer { get; set; } }
    public class ExactDto { public string? CustomerName { get; set; } }
 
    [Fact]
    public void AnExactNameMatch_WinsOverFlattening()
    {
        var dto = new TransitioMapperConfiguration(c => c.CreateMap<Exact, ExactDto>()).BuildMapper()
            .Map<ExactDto>(new Exact { CustomerName = "exact", Customer = new Customer { Name = "nested" } });
        Assert.Equal("exact", dto.CustomerName);
    }
 
    public class Wide { public Customer? Cust { get; set; } public Customer? Customer { get; set; } }
    public class WideDto { public string? CustomerName { get; set; } }
 
    [Fact]
    public void LongestMatchingPrefixWins()
    {
        var dto = new TransitioMapperConfiguration(c => c.CreateMap<Wide, WideDto>()).BuildMapper()
            .Map<WideDto>(new Wide { Cust = new Customer { Name = "short" }, Customer = new Customer { Name = "long" } });
        Assert.Equal("long", dto.CustomerName);
    }
 
    public class TwoPaths { public Customer? Customer { get; set; } public Address? CustomerAddress { get; set; } }
    public class TwoPathsDto { public string? CustomerAddressCity { get; set; } }
 
    [Fact]
    public void WhenSeveralPrefixesResolve_TheLongestWins()
    {
        // CustomerAddressCity resolves as Customer.Address.City and as CustomerAddress.City: the longer prefix is preferred.
        var dto = new TransitioMapperConfiguration(c => c.CreateMap<TwoPaths, TwoPathsDto>()).BuildMapper()
            .Map<TwoPathsDto>(new TwoPaths
            {
                Customer = new Customer { Address = new Address { City = "via-customer" } },
                CustomerAddress = new Address { City = "via-customer-address" },
            });
        Assert.Equal("via-customer-address", dto.CustomerAddressCity);
    }
 
    public class LowerInner { public string? name { get; set; } }
    public class LowerHolder { public LowerInner? Customer { get; set; } }
    public class LowerHolderDto { public string? Customername { get; set; } }
 
    [Fact]
    public void ARemainderThatStartsLowerCase_IsNotAWordBoundary()
    {
        var dto = new TransitioMapperConfiguration(c => c.CreateMap<LowerHolder, LowerHolderDto>()).BuildMapper()
            .Map<LowerHolderDto>(new LowerHolder { Customer = new LowerInner { name = "x" } });
        Assert.Null(dto.Customername);
    }
 
    public class Lower { public Customer? Customer { get; set; } }
    public class LowerDto { public string? Customername { get; set; } public string? CustomerNam { get; set; } }
 
    [Fact]
    public void MatchingRespectsPascalCaseBoundaries_AndCase()
    {
        var dto = new TransitioMapperConfiguration(c => c.CreateMap<Lower, LowerDto>()).BuildMapper()
            .Map<LowerDto>(new Lower { Customer = new Customer { Name = "x" } });
        Assert.Null(dto.Customername);   // remainder must start at an upper-case boundary
        Assert.Null(dto.CustomerNam);    // and must name a whole property
    }
 
    public class TypeMismatchDto { public int CustomerName { get; set; } }
 
    [Fact]
    public void IncompatibleLeafTypes_AreNotFlattened()
    {
        var dto = new TransitioMapperConfiguration(c => c.CreateMap<Order, TypeMismatchDto>()).BuildMapper()
            .Map<TypeMismatchDto>(Full());
        Assert.Equal(0, dto.CustomerName);
    }
 
    [Fact]
    public void ConfigurationValidation_AcceptsFlattenedMembers_AndStillRejectsUnmatchedOnes()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Config().AssertConfigurationIsValid());
 
        Assert.Contains("Unrelated", ex.Message);
        Assert.DoesNotContain("CustomerName", ex.Message);
        Assert.DoesNotContain("CustomerAddressCity", ex.Message);
        Assert.DoesNotContain("ShipToZip", ex.Message);
    }
}