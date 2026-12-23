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
 
 