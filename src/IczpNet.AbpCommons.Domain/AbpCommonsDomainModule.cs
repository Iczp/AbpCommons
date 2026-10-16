using Volo.Abp.Domain;
using Volo.Abp.Modularity;
using Volo.Abp.Imaging;
using IczpNet.AbpCommons.Imaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace IczpNet.AbpCommons;

[DependsOn(
    typeof(AbpDddDomainModule),
    typeof(AbpCommonsDomainSharedModule),
    typeof(AbpImagingAbstractionsModule)
)]
public class AbpCommonsDomainModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<MagickImageOptions>(context.Services.GetConfiguration().GetSection("Imaging:Magick"));
        context.Services.Replace(ServiceDescriptor.Transient<IImageResizer, MagickImageResizer>());
        context.Services.Replace(ServiceDescriptor.Transient<IImageCompressor, MagickImageCompressor>());
    }
    //public override async Task OnApplicationInitializationAsync(ApplicationInitializationContext context)
    //{
    //    //var app = context.ServiceProvider.GetRequiredService<IObjectAccessor<IApplicationBuilder>>().Value;

    //    //app.UseStaticJsonSerializer();

    //    //app.UseStaticObjectMapper();

    //    await base.OnApplicationInitializationAsync(context);
    //}
}
