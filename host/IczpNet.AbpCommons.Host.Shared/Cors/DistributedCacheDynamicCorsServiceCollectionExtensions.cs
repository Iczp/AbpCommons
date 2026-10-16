using System;
using IczpNet.AbpCommons.Cors;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

public static class DistributedCacheDynamicCorsServiceCollectionExtensions
{
    /// <summary>
    /// 注册基于分布式缓存的动态跨域策略提供者。
    /// 使得下游微服务无需维护独立的 CORS 白名单或数据库，自动共享鉴权中心同步至 Redis 的白名单。
    /// </summary>
    /// <param name="services">服务集合</param>
    /// <param name="configureOptions">可选配置委托</param>
    /// <returns></returns>
    public static IServiceCollection AddDistributedCacheDynamicCors(
        this IServiceCollection services,
        Action<DistributedCacheDynamicCorsOptions> configureOptions = null)
    {
        if (configureOptions != null)
        {
            services.Configure(configureOptions);
        }

        services.Replace(ServiceDescriptor.Transient<ICorsPolicyProvider, DistributedCacheDynamicCorsPolicyProvider>());
        return services;
    }
}
