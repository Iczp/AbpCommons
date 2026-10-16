using System;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Timing;

namespace IczpNet.AbpCommons.Extensions;

public static class UnifiedTimingServiceCollectionExtensions
{
    public static IServiceCollection AddUnifiedAbpTiming(this IServiceCollection services)
    {
        services.Configure<AbpClockOptions>(options => options.Kind = DateTimeKind.Utc);
        return services;
    }
}
