# Core Mapping Features
 
[← Back to README](../README.md) · [Getting Started](getting-started.md)
 
## Profiles
 
Group related maps into a `MappingProfile` for modular configuration:
 
```csharp
public class UserProfile : MappingProfile
{
    public override void Configure(TransitioConfigBuilder cfg)
    {
        cfg.CreateMap<User, UserDto>().ReverseMap();
    }
}
 
var config = new TransitioMapperConfiguration(cfg =>
{
    cfg.AddProfile<UserProfile>();
    // or: cfg.AddProfiles(new UserProfile(), new OrderProfile());
});
```
 
> With DI, profiles can be discovered automatically by scanning assemblies — see
> [Assembly scanning](dependency-injection.md#assembly-scanning-for-profiles).
 
## Custom member mapping – `ForMember(...).MapFrom(...)`
 
```csharp
cfg.CreateMap<User, UserViewDto>()
    .ForMember(dest => dest.DisplayName, opt => opt.MapFrom(src => src.Name.ToUpper()));
```
 
## Ignore a property – `ForMember(...).Ignore()`
 
```csharp
cfg.CreateMap<User, UserDto>()
    .ForMember(dest => dest.Age, opt => opt.Ignore()); // Age keeps its default
```
 
## Conditional mapping – `ForMember(...).Condition(...)`
 
```csharp
cfg.CreateMap<User, UserViewDto>()
    // Age is only mapped when the source user is an adult; otherwise it stays default.
    .ForMember(dest => dest.Age, opt => opt.Condition(src => src.Age >= 18));
```
 
## Reverse mapping – `ReverseMap()`
 
```csharp
cfg.CreateMap<User, UserDto>().ReverseMap();
 
var dto = mapper.Map<UserDto>(user);      // User -> UserDto
var back = mapper.Map<User>(dto);         // UserDto -> User
```
 
Collections whose elements need no mapping are copied too: `List<string>`, `string[]`, `List<int>`,
enum and `Guid` lists, `HashSet<T>` / `ISet<T>`, and so on, into any destination shape (`List<T>`,
arrays, `IList<T>`, `IReadOnlyList<T>`, sets). The result is a new collection, so changing it doesn't
change the source's. Elements of a type the destination already accepts but that has no `CreateMap`
(for example `List<Tag>` to `List<Tag>`) are copied by reference. Elements that need a conversion
that isn't configured (such as `List<int>` to `List<string>`) and dictionaries are not mapped and
leave the destination property at its default. 

## Preserve destination defaults – `SetIgnoreNullValues(true)`
 
```csharp
cfg.SetIgnoreNullValues(true);
cfg.CreateMap<UserWithNullableName, UserWithDefaultNameDto>();
```
 
## Configuration validation – `AssertConfigurationIsValid()`
 
Validate that every destination property has a compatible source (or is handled by
`ForMember` / `Ignore` / a converter). Useful in a unit test or at startup:
 
```csharp
var config = new TransitioMapperConfiguration(cfg =>
{
    cfg.CreateMap<User, UserDto>();
});
 
config.AssertConfigurationIsValid(); // throws InvalidOperationException if anything is off
```
 
> With DI you can opt in to the same checks at startup via `cfg.ValidateConfiguration()` –
> see [fail-fast configuration validation](dependency-injection.md#fail-fast-configuration-validation)
 
## Mapping into an existing instance – `Map(source, destination)`
 
```csharp
var dto = new UserDto();
mapper.Map(user, dto); // populates dto in place and returns it
 
// Useful for updating an already-tracked entity/DTO without allocating a new one:
mapper.Map(updateRequest, existingEntity);
```
 
With `SetIgnoreNullValues(true)`, a null-sourced property preserves whatever value was already on
the destination instance, rather than falling back to a type default (there's no freshly
constructed instance to fall back to here, unlike `Map<TDestination>(source)`).
 
> Known limitations (v1): a `ConvertUsing` converter configured for the pair is not supported by
> this overload and throws `InvalidOperationException` — use `Map<TDestination>(source)` for
> converter-backed maps. Nested object/collection properties are still freshly allocated; only the
> top-level destination instance is reused.
 
## Nested & collection mapping
 
Nested objects and collections map automatically when a `CreateMap` exists for the element types — including `List<T>`, arrays, and interface destinations like `IList<T>`:
 
```csharp
cfg.CreateMap<User, UserDto>();
cfg.CreateMap<Order, OrderDto>(); // Order has a User Customer; Cart has List<Order> Orders
cfg.CreateMap<Cart, CartDto>();
 
var cartDto = mapper.Map<CartDto>(cart);        // nested Orders + each Customer mapped
var dtos    = mapper.Map<List<OrderDto>>(orders); // List -> List
var array   = mapper.Map<OrderDto[]>(orders);     // IEnumerable -> array
var asList  = mapper.Map<IList<OrderDto>>(orders); // IEnumerable -> interface
```
 
## Preserve destination defaults – `SetIgnoreNullValues(true)`
 
When enabled, a `null` source value does not overwrite the destination property, so the destination keeps its default:
 
```csharp
var config = new TransitioMapperConfiguration(cfg =>
{
    cfg.SetIgnoreNullValues(true);
    cfg.CreateMap<UserWithNullableName, UserWithDefaultNameDto>();
});
```
 
 
 
## Hooks – `BeforeMap` / `AfterMap`
 
Run code on the destination around the member mapping. `BeforeMap` sees a freshly created destination
(or the instance you passed to `Map(source, destination)`) before any member is mapped; `AfterMap`
sees the final result, including `ForMember` values, and may adjust it. Both have an overload that
also receives the `IMappingContext`. Hooks run in registration order, base (`Include`d) maps first,
and once per element when mapping collections.
 
```csharp
cfg.CreateMap<Order, OrderDto>()
   .BeforeMap((src, dest) => dest.Status = "New")
   .AfterMap((src, dest) => dest.Summary = $"{dest.Id}: {dest.Total:C}");
```
 
A member that is `Ignore`d, or whose `Condition` is false, is reset after `BeforeMap` exactly as it is
without hooks, so seed such members in `AfterMap`. Hooks are not run when `ConvertUsing` replaces the
mapping; with `Using`, `BeforeMap` cannot run (there is no destination yet) but `AfterMap` still runs on
the object `Using` produced.
 
## Substituting nulls – `NullSubstitute`
 
`NullSubstitute` supplies the value to write when the source member (or a `MapFrom` result) is `null`.
A non-null source, including `""`, is left alone. It takes precedence over `SetIgnoreNullValues`, and
it is validated when the map is configured (a value that can't be assigned to the member throws then).
 
```csharp
cfg.CreateMap<User, UserDto>()
   .ForMember(d => d.Nickname, o => o.NullSubstitute("N/A"))
   // a shared instance would be mutable, so build collections per mapping:
   .ForMember(d => d.Tags, o => o.NullSubstituteWith(() => new List<string>()));
```
 
`NullSubstituteWith` invokes its factory once at configuration to check the type, then once per null.
`ReverseMap()` does not copy a substitute.
 
## Flattening convention
 
A destination member with no same-named source member is matched to a nested source path by splitting
its PascalCase name: `CustomerAddressCity` reads `source.Customer.Address.City`.
 
```csharp
public class Order { public Customer Customer { get; set; } }          // Customer.Name, Customer.Address.City
public class OrderDto { public string CustomerName { get; set; } public string CustomerAddressCity { get; set; } }
 
cfg.CreateMap<Order, OrderDto>(); // no ForMember needed
```
 
- An exact same-name member always wins; `ForMember` (`MapFrom`/`Ignore`) overrides flattening.
- When several prefixes fit, the longest wins. Each remainder must start at an upper-case boundary.
- Only simple leaf types (primitives, enums, string, `DateTime`, `decimal`, `Guid`, and their nullable forms)
  with the same underlying type as the destination member are flattened; a nullable source can't feed a non-nullable member.
- A `null` anywhere along the path leaves the destination at its default (or, with `Map(source, destination)`,
  at its existing value). Combine with `NullSubstitute` to give it a value.
- `AssertConfigurationIsValid()` accepts flattened members. `ReverseMap()` does not un-flatten.