using System;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Core.Infrastructure;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Volo.Abp.AspNetCore.Mvc.AntiForgery;
using Volo.Abp.Http;

namespace IczpNet.AbpCommons.Extensions;

public static class UnifiedAbpAntiforgery
{
    public static IServiceCollection AddUnifiedAbpAntiforgery(this IServiceCollection services, string serviceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);
        services.AddAntiforgery(options =>
        {
            options.Cookie.Name = $"{serviceName}.Antiforgery";
            options.Cookie.Path = "/";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.HeaderName = "RequestVerificationToken";
        });
        services.PostConfigure<AbpAntiForgeryOptions>(options =>
        {
            options.AutoValidate = true;
            options.TokenCookie.Name = $"{serviceName}.XSRF-TOKEN";
            options.TokenCookie.Path = "/";
            options.TokenCookie.HttpOnly = false;
            options.TokenCookie.SameSite = SameSiteMode.Strict;
            options.TokenCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        });
        services.Configure<MvcOptions>(options => options.Filters.Add<AbpAntiforgeryErrorResultFilter>());
        return services;
    }
}

// Always-run filters also execute when authorization rejects before the action runs.
public sealed class AbpAntiforgeryErrorResultFilter(IOptions<AntiforgeryOptions> options) : IAlwaysRunResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is not IAntiforgeryValidationFailedResult) return;
        var request = context.HttpContext.Request;
        var settings = options.Value;
        var details = "防伪令牌无效或已过期，请重新初始化当前服务的防伪令牌后再提交。";
        if (!string.IsNullOrEmpty(settings.Cookie.Name) && !request.Cookies.ContainsKey(settings.Cookie.Name))
        {
            details = "缺少当前服务的防伪 Cookie，请先加载当前服务的应用配置，并确保请求携带 Cookie。";
        }
        else if (!request.HasFormContentType && !string.IsNullOrEmpty(settings.HeaderName)
            && string.IsNullOrEmpty(request.Headers[settings.HeaderName]))
        {
            details = "缺少请求防伪令牌，请在 RequestVerificationToken 请求头中提交与当前服务 Cookie 配对的令牌。";
        }
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        context.Result = new ObjectResult(new RemoteServiceErrorResponse(new RemoteServiceErrorInfo
        {
            Code = "Abp:AntiforgeryValidationFailed",
            Message = "防伪校验失败，请刷新页面后重试。",
            Details = details
        })) { StatusCode = StatusCodes.Status400BadRequest };
    }

    public void OnResultExecuted(ResultExecutedContext context) { }
}
