using System;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace IczpNet.AbpCommons;

public static class SignalRRedisBackplaneServiceCollectionExtensions
{
    public static IServiceCollection AddConfiguredSignalRRedisBackplane(this IServiceCollection services,
        IConfiguration configuration, string hubScope)
    {
        var section = configuration.GetSection("SignalR:RedisBackplane");
        if (!section.GetValue<bool>("Enabled"))
            return services;

        var connection = section["Configuration"] ?? configuration["Redis:Configuration"];
        var environmentPrefix = section["ChannelPrefix"];
        if (string.IsNullOrWhiteSpace(connection) || string.IsNullOrWhiteSpace(environmentPrefix))
            throw new InvalidOperationException("An enabled SignalR Redis backplane requires a Redis connection and an environment-specific channel prefix.");

        services.AddSignalR().AddStackExchangeRedis(connection, options =>
            options.Configuration.ChannelPrefix = RedisChannel.Literal($"{environmentPrefix}:{hubScope}"));
        return services;
    }
}
