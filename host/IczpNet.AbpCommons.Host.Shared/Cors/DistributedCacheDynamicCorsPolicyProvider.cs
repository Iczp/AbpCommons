using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Volo.Abp.Caching;

namespace IczpNet.AbpCommons.Cors;

/// <summary>
/// 基于分布式缓存（Redis）及本地内存二级缓存（L1）的通用动态跨域策略提供者。
/// 适用于微服务集群架构：各微服务通过共享分布式缓存中的 Origin 白名单实现无缝动态跨域，无需直连鉴权中心数据库。
/// </summary>
public class DistributedCacheDynamicCorsPolicyProvider : ICorsPolicyProvider
{
    private readonly IConfiguration _configuration;
    private readonly IDistributedCache<List<string>> _distributedCache;
    private readonly CorsOptions _corsOptions;
    private readonly DistributedCacheDynamicCorsOptions _dynamicCorsOptions;
    private readonly ILogger<DistributedCacheDynamicCorsPolicyProvider> _logger;

    // 本地 L1 缓存，减轻高并发预检请求对 Redis 的冲击
    private static volatile HashSet<string> _localCachedOrigins = new(StringComparer.OrdinalIgnoreCase);
    private static DateTime _localCacheExpiresAt = DateTime.MinValue;
    private static readonly SemaphoreSlim _cacheLock = new(1, 1);

    public DistributedCacheDynamicCorsPolicyProvider(
        IConfiguration configuration,
        IDistributedCache<List<string>> distributedCache,
        IOptions<CorsOptions> corsOptions,
        IOptions<DistributedCacheDynamicCorsOptions> dynamicCorsOptions,
        ILogger<DistributedCacheDynamicCorsPolicyProvider> logger = null)
    {
        _configuration = configuration;
        _distributedCache = distributedCache;
        _corsOptions = corsOptions.Value;
        _dynamicCorsOptions = dynamicCorsOptions.Value;
        _logger = logger ?? NullLogger<DistributedCacheDynamicCorsPolicyProvider>.Instance;
    }

    public virtual async Task<CorsPolicy> GetPolicyAsync(HttpContext context, string policyName)
    {
        var origin = context.Request.Headers.Origin.ToString();
        if (string.IsNullOrEmpty(origin))
        {
            return _corsOptions.GetPolicy(policyName ?? _dynamicCorsOptions.DefaultPolicyName ?? _corsOptions.DefaultPolicyName);
        }

        // 1. 检查 appsettings.json 中的静态配置
        var staticOrigins = GetStaticOrigins();
        if (staticOrigins.Contains(origin))
        {
            return BuildPolicy(origin);
        }

        // 2. 检查本地 L1 缓存及分布式缓存中的动态 Origin 白名单
        var dynamicOrigins = await GetDynamicOriginsAsync();
        if (dynamicOrigins != null && dynamicOrigins.Contains(origin))
        {
            return BuildPolicy(origin);
        }

        // 3. 回退到标准预设策略
        return _corsOptions.GetPolicy(policyName ?? _dynamicCorsOptions.DefaultPolicyName ?? _corsOptions.DefaultPolicyName);
    }

    protected virtual HashSet<string> GetStaticOrigins()
    {
        var configVal = _configuration[_dynamicCorsOptions.ConfigurationKey];
        if (string.IsNullOrWhiteSpace(configVal))
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        var origins = configVal
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(o => o.TrimEnd('/'));

        return new HashSet<string>(origins, StringComparer.OrdinalIgnoreCase);
    }

    protected virtual async Task<HashSet<string>> GetDynamicOriginsAsync()
    {
        // 快速路径：未过期直接返回本地缓存
        if (DateTime.UtcNow < _localCacheExpiresAt)
        {
            return _localCachedOrigins;
        }

        await _cacheLock.WaitAsync();
        try
        {
            if (DateTime.UtcNow < _localCacheExpiresAt)
            {
                return _localCachedOrigins;
            }

            var remoteList = await _distributedCache.GetAsync(_dynamicCorsOptions.CacheKey);
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (remoteList != null)
            {
                foreach (var item in remoteList)
                {
                    if (!string.IsNullOrWhiteSpace(item))
                    {
                        set.Add(item.TrimEnd('/'));
                    }
                }
            }

            _localCachedOrigins = set;
            _localCacheExpiresAt = DateTime.UtcNow.Add(_dynamicCorsOptions.LocalCacheDuration);
            return _localCachedOrigins;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load dynamic CORS origins from distributed cache key '{CacheKey}'. Falling back to existing local cache.", _dynamicCorsOptions.CacheKey);
            return _localCachedOrigins;
        }
        finally
        {
            _cacheLock.Release();
        }
    }

    protected virtual CorsPolicy BuildPolicy(string origin)
    {
        var builder = new CorsPolicyBuilder()
            .WithOrigins(origin)
            .SetIsOriginAllowedToAllowWildcardSubdomains()
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();

        if (_dynamicCorsOptions.ExposedHeaders != null && _dynamicCorsOptions.ExposedHeaders.Count > 0)
        {
            builder.WithExposedHeaders(_dynamicCorsOptions.ExposedHeaders.ToArray());
        }

        return builder.Build();
    }
}
