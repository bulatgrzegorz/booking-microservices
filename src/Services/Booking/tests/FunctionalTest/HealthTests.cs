using System.Net;

namespace Functional.Test;

public class HealthTests
{
    [ClassDataSource<ApiFixture>(Shared = SharedType.PerTestSession)]
    public required ApiFixture App { get; init; }

    [Test]
    public async Task Should_ReportHealthy_When_BookingServiceIsUp()
    {
        using var response = await App.ApiClient().GetHealth();

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(await response.Content.ReadAsStringAsync()).IsEqualTo("Healthy");
    }
}