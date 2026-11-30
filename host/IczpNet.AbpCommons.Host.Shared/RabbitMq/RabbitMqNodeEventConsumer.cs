using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.EventBus.RabbitMq;
using Volo.Abp.ExceptionHandling;
using Volo.Abp.RabbitMQ;
using Volo.Abp.Threading;

namespace IczpNet.AbpCommons.RabbitMq;

public sealed record RabbitMqNodeEventRoute(Type EventType, Func<IServiceProvider, object, Task> InvokeAsync)
{
    public static RabbitMqNodeEventRoute For<TEvent, THandler>()
        where TEvent : class
        where THandler : class, IDistributedEventHandler<TEvent> =>
        new(typeof(TEvent), (provider, message) => provider.GetRequiredService<THandler>().HandleEventAsync((TEvent)message));
}

[DisableConventionalRegistration]
public sealed class RabbitMqNodeEventConsumer(
    IConnectionPool connectionPool,
    AbpAsyncTimer timer,
    IExceptionNotifier exceptionNotifier,
    IOptions<AbpRabbitMqEventBusOptions> eventBusOptions,
    IRabbitMqSerializer serializer,
    IServiceScopeFactory scopeFactory) : RabbitMqMessageConsumer(connectionPool, timer, exceptionNotifier)
{
    private IReadOnlyDictionary<string, RabbitMqNodeEventRoute> _routes;

    public void Start(params RabbitMqNodeEventRoute[] routes)
    {
        if (_routes != null)
        {
            throw new InvalidOperationException("The RabbitMQ node consumer is already configured.");
        }

        _routes = routes.ToDictionary(route => EventNameAttribute.GetNameOrDefault(route.EventType), StringComparer.Ordinal);
        var settings = eventBusOptions.Value;
        OnMessageReceived(async (_, delivery) =>
        {
            if (!_routes.TryGetValue(delivery.RoutingKey, out var route))
            {
                return;
            }

            object message;
            try
            {
                message = serializer.Deserialize(delivery.Body.ToArray(), route.EventType);
            }
            catch (JsonException)
            {
                Logger.LogWarning("Invalid RabbitMQ node notice for route {RoutingKey}", delivery.RoutingKey);
                return;
            }

            if (message != null)
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await route.InvokeAsync(scope.ServiceProvider, message);
            }
        });
        Initialize(
            new ExchangeDeclareConfiguration(settings.ExchangeName, settings.GetExchangeTypeOrDefault(),
                durable: true, arguments: settings.ExchangeArguments),
            new QueueDeclareConfiguration($"{settings.ClientName}.node.{Guid.NewGuid():N}",
                durable: false, exclusive: true, autoDelete: true, prefetchCount: settings.PrefetchCount),
            settings.ConnectionName);
    }

    protected override async Task TryCreateChannelAsync()
    {
        await base.TryCreateChannelAsync();
        if (Channel is not { IsOpen: true } channel)
        {
            return;
        }

        try
        {
            // A replacement connection creates a new exclusive queue with no bindings.
            foreach (var routingKey in _routes.Keys)
            {
                await channel.QueueBindAsync(Queue.QueueName, Exchange.ExchangeName, routingKey);
            }
        }
        catch
        {
            await channel.DisposeAsync();
            throw;
        }
    }
}
