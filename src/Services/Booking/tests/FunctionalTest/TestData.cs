using System.Text.Json;

namespace Functional.Test;

public static class TestData
{
    // A key of the test's own for the peers' unique, short columns: Passenger skips a user whose passport it already has
    // (10 characters), Flight rejects a second aircraft model or airport code.
    public static string ShortKey() => Guid.NewGuid().ToString("N")[..10];

    // The id a create endpoint returns, or the failure with what the service answered.
    public static async Task<Guid> IdOf(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"{response.RequestMessage?.RequestUri} answered {(int)response.StatusCode}: {body}");
        }

        return JsonDocument.Parse(body).RootElement.GetProperty("id").GetGuid();
    }
}