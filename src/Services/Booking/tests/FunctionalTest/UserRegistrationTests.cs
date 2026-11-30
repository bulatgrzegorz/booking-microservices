using System.Net;
using test_id_generator;

namespace Functional.Test;

public class UserRegistrationTests
{
    [ClassDataSource<ApiFixture>(Shared = SharedType.PerTestSession)]
    public required ApiFixture App { get; init; }

    // Identity -> RabbitMQ (UserCreated) -> Passenger -> its Mongo read model.
    [Test]
    public async Task Should_CreatePassenger_When_AdminRegistersUser()
    {
        var token = await App.IdentityClient().GetAdminToken();
        var passportNumber = TestData.ShortKey();

        var userId = await TestData.IdOf(App.IdentityClient(token).RegisterUser(IdGenerator.GetStringId(), passportNumber));

        await Poll.UntilAsync(
            () => App.PassengerClient(token).GetPassenger(userId),
            (status, body) => status == HttpStatusCode.OK && body.Contains(passportNumber, StringComparison.Ordinal),
            $"passenger {userId} in Passenger");
    }
}