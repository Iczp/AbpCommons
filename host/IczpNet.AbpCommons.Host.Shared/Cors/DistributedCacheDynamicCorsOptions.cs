using System;
using System.Collections.Generic;

namespace IczpNet.AbpCommons.Cors;

public class DistributedCacheDynamicCorsOptions
{
    /// <summary>
    /// Redis/分布式缓存中保存动态允许跨域 Origin 列表的键名。默认 "OpenIddict:DynamicCorsOrigins"
    /// </summary>
    public string CacheKey { get; set; } = "OpenIddict:DynamicCorsOrigins";

    /// <summary>
    /// 本地内存二级缓存（L1 Cache）过期时间，防止每一个高频 HTTP / OPTIONS 请求都穿透到 Redis。
    /// 默认 30 秒。
    /// </summary>
    public TimeSpan LocalCacheDuration { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 静态配置项键名。默认 "App:CorsOrigins"
    /// </summary>
    public string ConfigurationKey { get; set; } = "App:CorsOrigins";

    /// <summary>
    /// 默认策略名称，若未指定则使用系统默认策略。
    /// </summary>
    public string DefaultPolicyName { get; set; }

    /// <summary>
    /// 额外附加暴露的 HTTP 响应头。
    /// 默认包括 ABP 的 "_AbpErrorFormat", "_AbpValidationErrors"
    /// </summary>
    public List<string> ExposedHeaders { get; set; } = new()
    {
        "_AbpErrorFormat",
        "_AbpValidationErrors"
    };
}
