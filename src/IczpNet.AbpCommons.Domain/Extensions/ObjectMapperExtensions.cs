#nullable enable
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using Volo.Abp.ObjectMapping;

namespace IczpNet.AbpCommons.Extensions;

/// <summary>
/// Provides the legacy static mapping entry point for entities that cannot use constructor injection.
/// The actual mappings are supplied by the application's ABP object-mapping provider.
/// </summary>
public static class ObjectMapperExtensions
{
    private static readonly ConcurrentDictionary<(Type Source, Type Destination), Func<IObjectMapper, object, object>> MapMethods = new();
    private static IObjectMapper? _mapper;

    public static void UseStaticObjectMapper(this IServiceProvider serviceProvider)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);
        Volatile.Write(ref _mapper, serviceProvider.GetRequiredService<IObjectMapper>());
    }

    public static TDestination MapTo<TSource, TDestination>(this TSource source, TDestination destination)
    {
        return GetMapper().Map(source, destination);
    }

    public static TDestination MapTo<TDestination>(this object source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return (TDestination)MapTo(source, source.GetType(), typeof(TDestination));
    }

    public static object MapTo(this object source, Type sourceType, Type destinationType)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(sourceType);
        ArgumentNullException.ThrowIfNull(destinationType);

        var map = MapMethods.GetOrAdd((sourceType, destinationType), static types =>
        {
            var method = typeof(IObjectMapper).GetMethods()
                .Single(x => x.Name == nameof(IObjectMapper.Map)
                    && x.IsGenericMethodDefinition
                    && x.GetParameters().Length == 1)
                .MakeGenericMethod(types.Source, types.Destination);
            var mapper = Expression.Parameter(typeof(IObjectMapper), "mapper");
            var value = Expression.Parameter(typeof(object), "value");
            var call = Expression.Call(mapper, method, Expression.Convert(value, types.Source));
            return Expression.Lambda<Func<IObjectMapper, object, object>>(
                Expression.Convert(call, typeof(object)), mapper, value).Compile();
        });

        return map(GetMapper(), source);
    }

    private static IObjectMapper GetMapper()
    {
        return Volatile.Read(ref _mapper)
            ?? throw new InvalidOperationException("UseStaticObjectMapper must be called before mapping an entity without DI.");
    }
}
