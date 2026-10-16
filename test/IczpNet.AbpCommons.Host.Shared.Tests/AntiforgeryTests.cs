using System.Net;
using System.Text.Json;
using IczpNet.AbpCommons.Extensions;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Volo.Abp.AspNetCore.Mvc.AntiForgery;
using Xunit;

public class AntiforgeryTests
{
    [Fact]
    public async Task Authorization_failures_have_json_and_never_execute_the_action()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddControllersWithViews().AddApplicationPart(typeof(AntiforgeryProbeController).Assembly);
        builder.Services.AddSingleton<ProbeCounter>();
        builder.Services.AddUnifiedAbpAntiforgery("Probe");
        await using var app = builder.Build();
        app.MapControllers();
        await app.StartAsync();
        using var handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
        using var client = new HttpClient(handler) { BaseAddress = new Uri(app.Urls.Single()) };
        var counter = app.Services.GetRequiredService<ProbeCounter>();

        using var missingCookie = await client.PostAsync("probe", new StringContent("{}"));
        Assert.Equal(HttpStatusCode.BadRequest, missingCookie.StatusCode);
        var error = JsonDocument.Parse(await missingCookie.Content.ReadAsStringAsync()).RootElement.GetProperty("error");
        Assert.Equal("Abp:AntiforgeryValidationFailed", error.GetProperty("code").GetString());
        Assert.Contains("缺少当前服务的防伪 Cookie", error.GetProperty("details").GetString());
        Assert.Equal(0, counter.Executions);

        var token = JsonDocument.Parse(await client.GetStringAsync("probe/token")).RootElement.GetProperty("requestToken").GetString();
        using var missingHeader = await client.PostAsync("probe", new StringContent("{}"));
        Assert.Contains("缺少请求防伪令牌", JsonDocument.Parse(await missingHeader.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetProperty("details").GetString());
        Assert.Equal(0, counter.Executions);

        client.DefaultRequestHeaders.Add("RequestVerificationToken", "invalid-token");
        using var invalid = await client.PostAsync("probe", new StringContent("{}"));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Contains("防伪令牌无效或已过期", JsonDocument.Parse(await invalid.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetProperty("details").GetString());
        Assert.Equal(0, counter.Executions);

        client.DefaultRequestHeaders.Remove("RequestVerificationToken");
        client.DefaultRequestHeaders.Add("RequestVerificationToken", token);
        using var valid = await client.PostAsync("probe", new StringContent("{}"));
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.Equal(1, counter.Executions);
        using var business = await client.PostAsync("probe/business", new StringContent("{}"));
        Assert.Equal(HttpStatusCode.BadRequest, business.StatusCode);
        Assert.Contains("BusinessError", await business.Content.ReadAsStringAsync());
        Assert.DoesNotContain("AntiforgeryValidationFailed", await business.Content.ReadAsStringAsync());
        await app.StopAsync();
    }

    [Theory]
    [InlineData("IM")]
    [InlineData("Chat")]
    [InlineData("Cms")]
    [InlineData("AppStatistic")]
    public void Each_service_uses_its_own_cookie_and_validation_stays_enabled(string name)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddUnifiedAbpAntiforgery(name);
        using var provider = services.BuildServiceProvider();
        var antiforgery = provider.GetRequiredService<IOptions<AntiforgeryOptions>>().Value;
        var abp = provider.GetRequiredService<IOptions<AbpAntiForgeryOptions>>().Value;
        Assert.Equal($"{name}.Antiforgery", antiforgery.Cookie.Name);
        Assert.Equal($"{name}.XSRF-TOKEN", abp.TokenCookie.Name);
        Assert.True(antiforgery.Cookie.HttpOnly);
        Assert.False(abp.TokenCookie.HttpOnly);
        Assert.True(abp.AutoValidate);
    }
}

public sealed class ProbeCounter { public int Executions; }

[Route("probe")]
[AutoValidateAntiforgeryToken]
public sealed class AntiforgeryProbeController(IAntiforgery antiforgery, ProbeCounter counter) : ControllerBase
{
    [HttpGet("token")]
    public object Token() => new { requestToken = antiforgery.GetAndStoreTokens(HttpContext).RequestToken };

    [HttpPost]
    public IActionResult Post() { counter.Executions++; return Ok(); }

    [HttpPost("business")]
    public IActionResult Business() => BadRequest(new { error = new { code = "BusinessError", message = "Business validation failed" } });
}
