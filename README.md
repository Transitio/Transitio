# Transitio
 
[![NuGet](https://img.shields.io/nuget/v/Transitio.Mapper)](https://www.nuget.org/packages/Transitio.Mapper)
[![NuGet](https://img.shields.io/nuget/v/Transitio.Dependency)](https://www.nuget.org/packages/Transitio.Dependency)
[![NuGet](https://img.shields.io/nuget/v/Transitio.Validation)](https://www.nuget.org/packages/Transitio.Validation)
[![NuGet](https://img.shields.io/nuget/v/Transitio.Mediator)](https://www.nuget.org/packages/Transitio.Mediator)
[![NuGet](https://img.shields.io/nuget/v/Transitio.Assertions)](https://www.nuget.org/packages/Transitio.Assertions)
[![NuGet](https://img.shields.io/nuget/v/Transitio.Logging)](https://www.nuget.org/packages/Transitio.Logging)
[![NuGet](https://img.shields.io/nuget/v/Transitio.Office)](https://www.nuget.org/packages/Transitio.Office)
[![NuGet](https://img.shields.io/nuget/v/Transitio.Resilience)](https://www.nuget.org/packages/Transitio.Resilience)
 
Lightweight, high-performance .NET libraries for object mapping, dependency injection, validation, an in-process mediator, structured logging context, resilience policies, and dependency-free PDF/Word/Excel generation. Targets .NET 10 & .NET 11.
 
## Install
 
```bash
dotnet add package Transitio.Mapper       # object mapping
dotnet add package Transitio.Dependency   # DI integration
dotnet add package Transitio.Validation   # object validation
dotnet add package Transitio.Mediator     # in-process mediator
dotnet add package Transitio.Assertions   # fluent test assertions
dotnet add package Transitio.Logging      # structured, correlation-aware logging context
dotnet add package Transitio.Office       # PDF, Word, and Excel generation
dotnet add package Transitio.Resilience   # retry, timeout, fallback, circuit breaker
```
 
## Quick start
 
```csharp
using Transitio.Mapper;
 
var config = new TransitioMapperConfiguration(cfg => cfg.CreateMap<User, UserDto>());
IMapper mapper = config.BuildMapper();
 
var dto = mapper.Map<UserDto>(user);
```
 
Using DI? Register with `services.AddTransitio(...)` and inject `IMapper`.

## Upgrading from 1.x
 
2.0.0 targets **.NET 10 and .NET 11**; `net8.0` is no longer targeted. No code changes are needed: the public APIs are
identical to 1.6.x. To upgrade, move your project to `net10.0` or later and update the package versions. Applications that must stay on .NET 8 should remain on the 1.6.x packages. See the [changelog](CHANGELOG.md) for details.

## Documentation
 
Full docs live in the **[project wiki](https://github.com/Transitio/Transitio/wiki)**:
 
- [Getting Started](https://github.com/Transitio/Transitio/wiki/Getting-Started)
- [Transitio.Mapper](https://github.com/Transitio/Transitio/wiki/Transitio.Mapper)
- [Transitio.Dependency](Transitio.Dependency)
- [Transitio.Validation](Transitio.Validation)
- [Transitio.Mediator](https://github.com/Transitio/Transitio/wiki/Transitio.Mediator)
- [Transitio.Assertions](Transitio.Assertions)
- [Transitio.Logging](https://github.com/Transitio/Transitio/wiki/Transitio.Logging)
- [Transitio.Office](https://github.com/Transitio/Transitio/wiki/Transitio.Office)
- [Transitio.Resilience](https://github.com/Transitio/Transitio/wiki/Transitio.Resilience)
- [FAQ](https://github.com/Transitio/Transitio/wiki/FAQ)
- [Roadmap](https://github.com/Transitio/Transitio/wiki/Roadmap)
- [Contributing](https://github.com/Transitio/Transitio/wiki/Contributing)
 
Runnable demo: [`samples/BasicSample`](Transitio/samples/BasicSample at main · Transitio/Transitio).
See the [Changelog](Transitio/CHANGELOG.md at main · Transitio/Transitio) for release history.
 
## 👤 Maintainers
 
Maintained by the **Transitio**
 
- GitHub: https://github.com/Transitio/Transitio
 
## 📄 License
 
This project is licensed under the [MIT License](https://github.com/Transitio/Transitio/blob/main/LICENSE.txt)