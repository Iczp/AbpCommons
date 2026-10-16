using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using IczpNet.AbpCommons.Cors;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using NSubstitute;
using Volo.Abp.Caching;
using Xunit;

public class DistributedCacheDynamicCorsTests
{
    private readonly IConfiguration _configuration;
    private readonly IDistributedCache<List<string>> _cache;
    private readonly IOptions<CorsOptions> _corsOptions;
    private readonly IOptions<DistributedCacheDynamicCorsOptions> _dynamicOptions;

    public DistributedCacheDynamicCorsTests()
    {
        var configBuilder = new ConfigurationBuilder();
        configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:CorsOrigins"] = "https://static.example.com,http://localhost:3000"
        });
        _configuration = configBuilder.Build();

        _cache = Substitute.For<IDistributedCache<List<string>>>();
        _corsOptions = Options.Create(new CorsOptions());
        _dynamicOptions = Options.Create(new DistributedCacheDynamicCorsOptions());
    }

    [Fact]
    public async Task GetPolicyAsync_Should_Match_Static_Origins()
    {
        var provider = new DistributedCacheDynamicCorsPolicyProvider(
            _configuration,
            _cache,
            _corsOptions,
            _dynamicOptions);

        var context = new DefaultHttpContext();
        context.Request.Headers.Origin = "https://static.example.com";

        var policy = await provider.GetPolicyAsync(context, null);

        Assert.NotNull(policy);
        Assert.True(policy.AllowAnyHeader);
        Assert.True(policy.AllowAnyMethod);
        Assert.True(policy.SupportsCredentials);
        Assert.Contains("https://static.example.com", policy.Origins);
        Assert.Contains("_AbpErrorFormat", policy.ExposedHeaders);
    }

    [Fact]
    public async Task GetPolicyAsync_Should_Match_Dynamic_Origins_From_DistributedCache()
    {
        _cache.GetAsync("OpenIddict:DynamicCorsOrigins", Arg.Any<bool?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<List<string>?>(new List<string>
            {
                "https://dynamic-client.app.com",
                "http://localhost:5173"
            }));

        var provider = new DistributedCacheDynamicCorsPolicyProvider(
            _configuration,
            _cache,
            _corsOptions,
            _dynamicOptions);

        var context = new DefaultHttpContext();
        context.Request.Headers.Origin = "https://dynamic-client.app.com";

        var policy = await provider.GetPolicyAsync(context, null);

        Assert.NotNull(policy);
        Assert.Contains("https://dynamic-client.app.com", policy.Origins);
        Assert.True(policy.SupportsCredentials);
    }

    [Fact]
    public async Task GetPolicyAsync_Should_Reject_Unregistered_Origin()
    {
        _cache.GetAsync("OpenIddict:DynamicCorsOrigins", Arg.Any<bool?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<List<string>?>(new List<string>
            {
                "https://allowed.app.com"
            }));

        var provider = new DistributedCacheDynamicCorsPolicyProvider(
            _configuration,
            _cache,
            _corsOptions,
            _dynamicOptions);

        var context = new DefaultHttpContext();
        context.Request.Headers.Origin = "https://malicious.evil.com";

        var policy = await provider.GetPolicyAsync(context, null);

        // 未配置默认策略时返回 null，或返回不包含该 origin 的策略
        if (policy != null)
        {
            Assert.DoesNotContain("https://malicious.evil.com", policy.Origins);
        }
    }
}
