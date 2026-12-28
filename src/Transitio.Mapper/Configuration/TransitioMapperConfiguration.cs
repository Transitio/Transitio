#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
 
namespace Transitio.Mapper;
 
public class TransitioMapperConfiguration
{
    private readonly List<IMappingDefinition> _mappings = new();
    private readonly Dictionary<(Type, Type), TypeMap> _typeMaps = new(); // ✅ NEW: TypeMaps  
    private readonly bool _ignoreNullValues;
 
    public TransitioMapperConfiguration(Action<TransitioConfigBuilder> config)
    {
        var builder = new TransitioConfigBuilder(_mappings, _typeMaps);
        config(builder);
        _ignoreNullValues = builder.IgnoreNullValues;
 
        // Fail fast at build time when the caller opted in via VAlidateConfiguration().
        // Runs after the whole config delegate (including any assembly scanning) has
        // populated every map.
        if (builder.ShouldValidateConfiguration)
            AssertConfigurationIsValid();
    }
 
    public IMapper BuildMapper()
    {
        return BuildMapper(null);
    }
 
    /// <summary>
    /// Builds the mapper, optionally supplying a factory used to instantiate type-based
    /// converters. (e.g. backed by a DI container so converters can have constructor dependencies).
    /// </summary>  
    public IMapper BuildMapper(Func<Type, object>? converterFactory)
    {
        return new TransitioMapper(_mappings, _typeMaps, _ignoreNullValues, converterFactory);
    }
 
    public void AssertConfigurationIsValid()
    {
        var errors = new List<string>();
 
        foreach (var mapping in _mappings)
        {
            ValidateMapping(mapping, errors);
        }
 
        if (errors.Any())
        {
            throw new InvalidOperationException(
                "Mapping validation failed:\n" + string.Join("\n", errors)
            );
        }
    }
    private void ValidateMapping(IMappingDefinition mapping, List<string> errors)
    {
        var type = mapping.GetType();
 
        if (!type.IsGenericType)
            return;
 
        var genericArgs = type.GetGenericArguments();
 
        var sourceType = genericArgs[0];
        var destType = genericArgs[1];
 
        // A full type converter (ConvertUsing) replaces property-by-property mapping,
        // so the source/destination property shapes don't need to line up.
        _typeMaps.TryGetValue((sourceType, destType), out var typeMap);
        if (typeMap != null &&
        (typeMap.ConverterInstance != null || typeMap.ConverterType != null || typeMap.ConverterDelegate != null))
        {
            return;
        }
 
        // A destination built through a constructor: resolve the constructor now (problems become validation
        // errors) and don't expect the members it binds - or read-only members, which only constructors can
        // fill - to have a same-named source property.
        var constructed = mapping is IConstructingMapping constructing && constructing.UsesConstructor;
        var bound = constructed ? ((IConstructingMapping)mapping).Validate(errors) : null;
 
        var sourceProps = sourceType.GetProperties();
        var destProps = destType.GetProperties();
 
        foreach (var destProp in destProps)
        {
            if (constructed && (bound!.Contains(destProp.Name) || !destProp.CanWrite))
                continue;
 
            // Skip properties explicitly handled via ForMember (MapFrom) or Ignore -
            // these don't require a matching source property.
            if (typeMap != null &&
               typeMap.PropertyMaps.TryGetValue(destProp.Name, out var propertyMap) &&
               (propertyMap.Ignore || propertyMap.CustomMapping != null || propertyMap.CustomMappingWithContext != null))
            {
                continue;
            }
 
            var sourceProp = sourceProps.FirstOrDefault(p => p.Name == destProp.Name);
 
            // ✅ Missing source property (unless the flattening convention resolves it, e.g. CustomerName <- Customer.Name)
            if (sourceProp == null && Flattening.Resolve(sourceType, destProp.Name, destProp.PropertyType) != null)
                continue;
 
            if (sourceProp == null)
            {
                errors.Add($"Missing source property: {sourceType.Name}.{destProp.Name} for {destType.Name}");
                continue;
            }
 
            // ✅ Type mismatch (basic check)
            if (!AreTypesCompatible(sourceProp.PropertyType, destProp.PropertyType))
            {
                errors.Add($"Type mismatch: {sourceType.Name}.{destProp.Name} → {destType.Name}.{destProp.Name}");
            }
        }
    }
    private bool AreTypesCompatible(Type sourceType, Type destType)
    {
        if (sourceType == destType)
            return true;
 
        if (destType.IsAssignableFrom(sourceType))
            return true;
 
        // ✅ Allow nested mapping if mapping exists
        return _mappings.Any(m =>
            m.CanHandle(sourceType, destType));
    }
}