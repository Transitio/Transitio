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

## Constructor mapping – records and immutable types
 
A destination without a public parameterless constructor (a positional record, a class with get-only
properties set by its constructor) is built through its constructor. Nothing needs configuring in the common case:
 
```csharp
public record OrderDto(int Id, string CustomerName, IReadOnlyList<LineDto> Lines);
 
cfg.CreateMap<Line, LineDto>();
cfg.CreateMap<Order, OrderDto>();   // Id, CustomerName (or Customer.Name, flattened) and Lines feed the constructor
```
 
**Which constructor.** Among the public constructors, those whose every parameter can be supplied are candidates,
and the one with the most parameters wins. If two tie, or none qualifies, mapping fails with an error that names the
constructors and the unsatisfied parameters (and `AssertConfigurationIsValid()` reports the same). Types with a public
parameterless constructor are not affected: they keep mapping exactly as before.
 
**Where a parameter's value comes from**, first match wins:
 
1. `ForCtorParam("name", o => ...)`, for a parameter that is not also a member (same options as `ForMember`).
2. `ForMember(d => d.Name, ...)` for the member with the same name (ignoring case): `MapFrom`, `Ignore`
   (passes the default), `Condition` (false passes the default) and `NullSubstitute` all apply.
3. A source member with the same name, ignoring case (`name` matches `Name`), then the flattening convention.
4. The parameter's declared default value.
 
Nested objects and collections are mapped through their own maps (so a `List<Line>` can feed an
`IReadOnlyList<LineDto>`, an array or a `HashSet<T>` parameter); a value that already fits is passed as is. A
`null` for a non-nullable value type becomes `default`. A value that cannot be passed is an error that names the
parameter and both types.
 
**After construction**, a member the constructor bound is never assigned again (so a constructor that trims or
validates its input keeps its result). Every other writable member - settable or `init`-only - is mapped as usual,
including `ForMember`, `Condition`, `SetIgnoreNullValues` (a null keeps the member's initializer) and flattening.
`BeforeMap` runs after construction (there is no instance earlier); `AfterMap` runs last.
 
```csharp
cfg.CreateMap<Order, Receipt>()
   .ForCtorParam("title", o => o.MapFrom(s => $"Order {s.Id}"))          // a parameter with no matching member
   .ConstructUsing(s => new Receipt(s.Id, "x"));                          // or build it yourself (see below)
```
 
`ConstructUsing(src => new Dest(...))` (also `(src, context) => ...`) supplies the instance instead. Nothing is then
considered bound, so every writable member is mapped onto it as usual. Use it to choose between equally good
constructors, to pass values the mapper cannot find, or for types with a parameterless constructor you want to
bypass.
 
Notes and limits:
 
- A loop in the object graph that passes through constructor parameters cannot be built (the destination does not
  exist while its arguments are mapped): mapping throws an `InvalidOperationException` that suggests making one side
  a settable property, or `ConstructUsing` with the back-reference set in `AfterMap`. Loops through settable members
  still work.
- `Map(source, destination)` never constructs anything. It maps onto the instance you pass exactly as before.
- Only public constructors are considered; resolve dependencies yourself inside `ConstructUsing`.
- Constructor mapping applies only where `new T()` cannot work: a class with no parameterless constructor (a non-public
  one counts, so such types map as before). `ForCtorParam` on a type that has one is refused, because it would have no
  effect; use `ForMember`, or `ConstructUsing` to build it through a constructor. `ConstructUsing` is refused for value
  types (structs are created with their default value).
- A constructor argument taken from a source member is matched by the member's *declared* type, as for settable members
  (a `Dog` held in an `Animal` property uses the `Animal` map). With several `Include`s, the last one that configures
  a parameter wins; an entry that configures nothing does not hide an included one.
  The winning entry replaces the others for that parameter instead of merging with them, unlike settable members:
  a derived `Condition` (or `NullSubstitute`) on a constructor parameter hides an included `MapFrom` for it.
- `ConvertUsing` and `Using` still replace the whole mapping. `ReverseMap()` plans the reverse direction by the same rules.
- `AssertConfigurationIsValid()` resolves the constructor, treats the members it binds as mapped, and does not require read-only members (which only a constructor can fill) to have a source member.

## Query projection – `ProjectTo`
 
`ProjectTo<TDestination>(mapper)` turns a configured map into a `Select(s => new Dto { ... })` over an `IQueryable`,
so a provider such as EF Core reads only the columns the destination needs and never materializes the entities.
 
```csharp
var cards = db.Orders
    .Where(o => o.Total > 100)
    .ProjectTo<OrderCard>(mapper)      // translated to SQL, selecting only the mapped columns
    .ToList();
```
 
The expression follows the same rules as `Map`: same-named members, flattening (`CustomerName` from `Customer.Name`),
nested object maps, collections of mapped items (`List<T>`, `T[]`, `IList<T>`, `ICollection<T>`, `IEnumerable<T>`,
`IReadOnlyList<T>`, `IReadOnlyCollection<T>`), `Ignore`, `Include`d base maps, `ReverseMap`, and constructor-built
destinations (records). The expression for a pair is built once and cached; `ProjectTo` composes with `Where`,
`OrderBy`, `Skip`/`Take` before or after it.
 
Only what a query can translate is accepted. Anything that exists only as a delegate is **refused with an error naming
the map and the member**, never silently skipped:
 
| Not projectable | Use instead |
| --- | --- |
| `MapFrom(Func)` | `MapFromExpression(s => ...)` |
| `Condition`, `NullSubstitute` | express it in `MapFromExpression` (`s.Name ?? "n/a"`) or `Ignore` the member |
| `ConvertUsing`, `Using`, `ConstructUsing`, `BeforeMap`/`AfterMap` | not available in a projection |
| maps that reach themselves (`Category -> Parent -> Category`) | `Ignore` the member that closes the loop |
| `HashSet<T>`, `Dictionary<,>` and other collections a provider cannot build | `List<T>` / array / `IEnumerable<T>` |
 
```csharp
cfg.CreateMap<Order, OrderTotal>()
   .ForMember(d => d.Total, o => o.MapFromExpression(s => s.Lines.Sum(l => l.Cents * l.Quantity)));
```
 
`MapFromExpression` is a separate method (not an overload of `MapFrom`) so existing `MapFrom(s => s?.X)` lambdas keep
compiling. It also works for normal `Map` calls (it is compiled once).
 
Differences from `Map` to be aware of:
 
- **Null handling.** A nested *object* map is guarded (`s.Customer == null ? null : new CustomerCard { ... }`), like
  `Map` leaving the member null. Member chains and flattening are not guarded: the provider turns `s.Customer.Name`
  into a left join and yields `null`, but running the same projection on an in-memory `IEnumerable` throws a
  `NullReferenceException` when `Customer` is null.
- **Null collections and elements.** A collection of *mapped* items is not null-checked: testing a navigation for null
  would make the provider load whole entities instead of the mapped columns, and providers return an empty collection
  anyway. Over an in-memory sequence a null collection (or a null element) of mapped items throws. Pass-through
  collections (`byte[]`, `List<string>`, ...) are copied as the same column, so a NULL stays null.
- **Flattening into a non-nullable value** (`CustomerAge` from `Customer.Age` into an `int`) yields the default (`0`)
  when the parent is missing, as `Map` does (the value is read as a nullable and coalesced).
- A nested object that is null in the source becomes null in the destination, replacing any initializer of that member
  (`Map` keeps the initializer). An ignored member on a destination created with `new T()` is reset to its CLR default; on
  a constructor-built destination its initializer is kept, as in `Map`.
- `SetIgnoreNullValues` and hooks have no meaning for a projection (there is no destination instance).
- Same-named members must have the same type (or `T` to `T?`); there are no implicit conversions in a query.
  Add a `CreateMap` or use `MapFromExpression`.
 
To inspect or reuse the expression, `IProjectionMapper.GetProjection<TSource, TDestination>()` returns the
`Expression<Func<TSource, TDestination>>` (`TransitioMapper` implements it). `ProjectTo` throws
`NotSupportedException` for an `IMapper` that does not, for example a hand-written decorator that does not forward it.