using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.EventBus.RabbitMq;
using Volo.Abp.Modularity;

namespace IczpNet.AbpCommons.RabbitMq;

[DependsOn(typeof(AbpEventBusRabbitMqModule))]
public class ReliableRabbitMqEventBusModule : AbpModule
{
    public override void PostConfigureServices(ServiceConfigurationContext context)
    {
        var services = context.Services;
        services.RemoveAll<IDistributedEventBus>();
        services.RemoveAll<IRabbitMqDistributedEventBus>();
        services.RemoveAll<RabbitMqDistributedEventBus>();

        services.AddSingleton<ReliableRabbitMqDistributedEventBus>();
        services.AddSingleton<RabbitMqNodeEventConsumer>();
        services.AddSingleton<IDistributedEventBus>(provider => provider.GetRequiredService<ReliableRabbitMqDistributedEventBus>());
        services.AddSingleton<IRabbitMqDistributedEventBus>(provider => provider.GetRequiredService<ReliableRabbitMqDistributedEventBus>());
        services.AddSingleton<RabbitMqDistributedEventBus>(provider => provider.GetRequiredService<ReliableRabbitMqDistributedEventBus>());
    }
}
