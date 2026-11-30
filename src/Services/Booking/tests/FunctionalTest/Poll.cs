using System.Net;

namespace Functional.Test;

// The peers' reads lag their writes (Mongo read models, consumers of RabbitMQ messages): poll until the state shows, and
// fail with the last answer seen.
public static class Poll
{
    public static async Task<string> UntilAsync(Func<Task<HttpResponseMessage>> call, Func<HttpStatusCode, string, bool> isDone, string what)
    {
        var timeout = TimeSpan.FromSeconds(30);
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            using var response = await call();
            var body = await response.Content.ReadAsStringAsync();
            if (isDone(response.StatusCode, body)) return body;
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"{what}: not seen in {timeout}. Last answer {(int)response.StatusCode}: {body}");
            await Task.Delay(500);
        }
    }
}