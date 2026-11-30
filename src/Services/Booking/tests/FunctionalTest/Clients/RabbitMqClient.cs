using System.Diagnostics;
using System.Text;
using System.Text.Json;
using RabbitMQ.Client;

namespace Functional.Test.Clients;

// RabbitMQ the way the services use it, through Wolverine's conventional routing: each message type goes to a durable
// fanout exchange named after its full type name, with the trace context in the parent-id header.
public sealed class RabbitMqClient : IAsyncDisposable
{
    private readonly IConnection _connection;
    private readonly IChannel _channel;
    private readonly Dictionary<Type, string> _queues = [];

    private RabbitMqClient(IConnection connection, IChannel channel)
    {
        _connection = connection;
        _channel = channel;
    }

    public static async Task<RabbitMqClient> ConnectAsync(string connectionString)
    {
        var connection = await new ConnectionFactory { Uri = new Uri(connectionString) }.CreateConnectionAsync();
        return new RabbitMqClient(connection, await connection.CreateChannelAsync());
    }

    // Before the test acts: a queue of the test's own, bound to the message's exchange, so nothing goes by unseen.
    public async Task SubscribeAsync<T>()
    {
        var exchange = typeof(T).FullName!;
        await _channel.ExchangeDeclareAsync(exchange, ExchangeType.Fanout, durable: true); // as Wolverine declares it
        var queue = await _channel.QueueDeclareAsync(string.Empty, durable: false, exclusive: true, autoDelete: true);
        await _channel.QueueBindAsync(queue.QueueName, exchange, string.Empty);
        _queues[typeof(T)] = queue.QueueName;
    }

    // The first message of the current trace, or null when none comes in time.
    public async Task<T?> ConsumeForCurrentTraceAsync<T>(TimeSpan timeout)
    {
        var traceId = Activity.Current?.TraceId.ToString() ?? throw new InvalidOperationException("No current activity to match messages by.");
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var result = await _channel.BasicGetAsync(_queues[typeof(T)], autoAck: true);
            if (result is null)
            {
                await Task.Delay(200);
                continue;
            }

            if (result.BasicProperties.Headers?.TryGetValue("parent-id", out var parent) == true
                && parent is byte[] bytes && Encoding.UTF8.GetString(bytes).Contains(traceId, StringComparison.Ordinal))
            {
                return JsonSerializer.Deserialize<T>(result.Body.Span, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            }
        }

        return default;
    }

    // As a peer would publish it: Wolverine reads the message type from the AMQP type property and the trace from
    // parent-id, so the consumer's spans join the test's trace.
    public async Task PublishAsync<T>(T message)
    {
        var exchange = typeof(T).FullName!;
        await _channel.ExchangeDeclareAsync(exchange, ExchangeType.Fanout, durable: true);
        var properties = new BasicProperties
        {
            MessageId = Guid.NewGuid().ToString(),
            Type = exchange,
            ContentType = "application/json",
            Headers = new Dictionary<string, object?> { ["parent-id"] = Activity.Current?.Id },
        };
        await _channel.BasicPublishAsync(exchange, string.Empty, mandatory: false, properties, JsonSerializer.SerializeToUtf8Bytes(message));
    }

    public async ValueTask DisposeAsync()
    {
        await _channel.DisposeAsync();
        await _connection.DisposeAsync();
    }
}