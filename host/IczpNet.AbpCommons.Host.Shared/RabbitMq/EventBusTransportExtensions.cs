using System;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;
using Volo.Abp;
using Volo.Abp.EventBus.RabbitMq;
using Volo.Abp.Modularity.PlugIns;

namespace IczpNet.AbpCommons.RabbitMq;

public static class EventBusTransportExtensions
{
    public static bool UsesRabbitMq(this IConfiguration configuration) =>
        string.Equals(configuration["EventBus:Provider"], "RabbitMQ", StringComparison.OrdinalIgnoreCase);

    public static void UseConfiguredEventBus(
        this AbpApplicationCreationOptions options,
        IConfiguration configuration,
        string queueName,
        Type legacyTransportModule = null)
    {
        if (!configuration.UsesRabbitMq())
        {
            var provider = configuration["EventBus:Provider"];
            if (!string.IsNullOrEmpty(provider) && !string.Equals(provider, "Redis", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("EventBus:Provider must be Redis or RabbitMQ.");
            }

            if (legacyTransportModule != null)
            {
                options.PlugInSources.Add(new TypePlugInSource(legacyTransportModule));
            }
            return;
        }

        var connection = configuration.GetSection("RabbitMQ:Connections:Default");
        if (string.IsNullOrWhiteSpace(connection["HostName"]) ||
            string.IsNullOrWhiteSpace(connection["UserName"]) ||
            string.IsNullOrWhiteSpace(connection["Password"]) ||
            string.IsNullOrWhiteSpace(connection["VirtualHost"]) ||
            connection["VirtualHost"] == "/")
        {
            throw new InvalidOperationException("RabbitMQ requires a broker address, a dedicated account and an environment-specific virtual host.");
        }

        options.PlugInSources.Add(new TypePlugInSource(typeof(ReliableRabbitMqEventBusModule)));
        var redis = configuration["Redis:Configuration"];
        if (!string.IsNullOrWhiteSpace(redis))
        {
            options.Services.TryAddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redis));
        }
        options.Services.PostConfigure<Volo.Abp.RabbitMQ.AbpRabbitMqOptions>(rabbit =>
        {
            var concurrency = configuration.GetValue<ushort?>("EventBus:RabbitMQ:ConsumerDispatchConcurrency") ?? 16;
            if (rabbit.Connections.Default != null)
            {
                rabbit.Connections.Default.ConsumerDispatchConcurrency = concurrency;
            }
        });
        options.Services.PostConfigure<AbpRabbitMqEventBusOptions>(eventBus =>
        {
            eventBus.ConnectionName = "Default";
            eventBus.ClientName = queueName;
            eventBus.ExchangeName = "rctea.events";
            eventBus.ExchangeType = "topic";
            eventBus.PrefetchCount ??= configuration.GetValue<ushort?>("EventBus:RabbitMQ:PrefetchCount") ?? 128;
        });
    }
}
