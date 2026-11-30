using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.EventBus.Local;
using Volo.Abp.EventBus.RabbitMq;
using Volo.Abp.Guids;
using Volo.Abp.MultiTenancy;
using Volo.Abp.RabbitMQ;
using Volo.Abp.Timing;
using Volo.Abp.Tracing;
using Volo.Abp.Uow;

namespace IczpNet.AbpCommons.RabbitMq;

[DisableConventionalRegistration]
internal class ReliableRabbitMqDistributedEventBus(
    IOptions<AbpRabbitMqEventBusOptions> options,
    IConnectionPool connectionPool,
    IRabbitMqSerializer serializer,
    IServiceScopeFactory serviceScopeFactory,
    IOptions<AbpDistributedEventBusOptions> distributedEventBusOptions,
    IRabbitMqMessageConsumerFactory messageConsumerFactory,
    ICurrentTenant currentTenant,
    IUnitOfWorkManager unitOfWorkManager,
    IGuidGenerator guidGenerator,
    IClock clock,
    IEventHandlerInvoker eventHandlerInvoker,
    ILocalEventBus localEventBus,
    ICorrelationIdProvider correlationIdProvider)
    : RabbitMqDistributedEventBus(options, connectionPool, serializer, serviceScopeFactory, distributedEventBusOptions,
        messageConsumerFactory, currentTenant, unitOfWorkManager, guidGenerator, clock, eventHandlerInvoker,
        localEventBus, correlationIdProvider)
{
    private static readonly Meter Meter = new("IczpNet.AbpCommons.RabbitMq");
    private static readonly Histogram<double> ConfirmationDuration = Meter.CreateHistogram<double>(
        "rctea.rabbitmq.outbox.confirm_duration", "ms");

    public override Task PublishFromOutboxAsync(OutgoingEventInfo outgoingEvent, OutboxConfig outboxConfig)
        => PublishManyFromOutboxAsync([outgoingEvent], outboxConfig);

    public override async Task PublishManyFromOutboxAsync(IEnumerable<OutgoingEventInfo> outgoingEvents, OutboxConfig outboxConfig)
    {
        var connection = await ConnectionPool.GetAsync(AbpRabbitMqEventBusOptions.ConnectionName);
        await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(
            publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true));
        await EnsureExchangeExistsAsync(channel);

        foreach (var outgoingEvent in outgoingEvents)
        {
            var correlationId = outgoingEvent.GetCorrelationId();
            var properties = new BasicProperties
            {
                DeliveryMode = DeliveryModes.Persistent,
                MessageId = outgoingEvent.Id.ToString("N"),
                CorrelationId = correlationId
            };

            var started = Stopwatch.GetTimestamp();
            try
            {
                await channel.BasicPublishAsync(AbpRabbitMqEventBusOptions.ExchangeName, outgoingEvent.EventName,
                    mandatory: true, basicProperties: properties, body: outgoingEvent.EventData);
            }
            catch
            {
                ConfirmationDuration.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    new KeyValuePair<string, object>("outcome", "failed"));
                throw;
            }
            ConfirmationDuration.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                new KeyValuePair<string, object>("outcome", "confirmed"));

            using (CorrelationIdProvider.Change(correlationId))
            {
                await TriggerDistributedEventSentAsync(new DistributedEventSent
                {
                    Source = DistributedEventSource.Outbox,
                    EventName = outgoingEvent.EventName,
                    EventData = outgoingEvent.EventData
                });
            }
        }
    }
}
