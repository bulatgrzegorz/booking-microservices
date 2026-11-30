using System.Net;
using Griffin.Core.EventBus.Messages;
using test_id_generator;

namespace Functional.Test;

// Identity issues the token, Passenger and Flight hold the passenger and the seat, and Booking books it: it calls both
// over gRPC, reserves the seat in Flight and keeps the booking in EventStoreDB.
public class BookingTests
{
    [ClassDataSource<ApiFixture>(Shared = SharedType.PerTestSession)]
    public required ApiFixture App { get; init; }

    [Test]
    public async Task Should_ReserveSeat_When_PassengerBooksFlight()
    {
        var token = await App.IdentityClient().GetAdminToken();
        var passengerId = await ArrangePassengerAsync(token);
        var flightId = await ArrangeFlightAsync(token, "1A");

        using var response = await App.ApiClient(token).CreateBooking(passengerId, flightId, IdGenerator.GetStringId());

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        // The flight's only seat: Flight answers 400 AllSeatsFull once none is free.
        await Poll.UntilAsync(
            () => App.FlightClient(token).GetAvailableSeats(flightId),
            (status, body) => status == HttpStatusCode.BadRequest && body.Contains("AllSeatsFullException", StringComparison.Ordinal),
            $"seat 1A of flight {flightId} reserved in Flight's read model");
    }

    [Test]
    public async Task Should_PublishBookingCreated_When_PassengerBooksFlight()
    {
        var token = await App.IdentityClient().GetAdminToken();
        var passengerId = await ArrangePassengerAsync(token);
        var flightId = await ArrangeFlightAsync(token, "1A");
        await using var rabbitMq = await App.RabbitMqClientAsync();
        await rabbitMq.SubscribeAsync<BookingCreated>();

        using var response = await App.ApiClient(token).CreateBooking(passengerId, flightId, IdGenerator.GetStringId());

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var message = await rabbitMq.ConsumeForCurrentTraceAsync<BookingCreated>(TimeSpan.FromSeconds(10));
        await Assert.That(message).IsNotNull();
        await Assert.That(message!.Id).IsNotEqualTo(Guid.Empty);
    }

    // Identity announces every new user (UserCreated) and Passenger turns it into a passenger. Identity's register-user
    // answers 401 to every token (UserRegistrationTests), so the test plays Identity's part on the broker.
    private async Task<Guid> ArrangePassengerAsync(string token)
    {
        var passengerId = Guid.NewGuid();
        await using (var rabbitMq = await App.RabbitMqClientAsync())
        {
            await rabbitMq.PublishAsync(new UserCreated(passengerId, "Test Passenger", TestData.ShortKey()));
        }

        await Poll.UntilAsync(
            () => App.PassengerClient(token).GetPassenger(passengerId),
            (status, _) => status == HttpStatusCode.OK,
            $"passenger {passengerId} in Passenger");
        return passengerId;
    }

    // A flight of the test's own, with one seat, created through Flight's API and waited for in its read model, which
    // Booking reads over gRPC.
    private async Task<Guid> ArrangeFlightAsync(string token, string seatNumber)
    {
        var flight = App.FlightClient(token);
        var aircraftId = await TestData.IdOf(flight.CreateAircraft(TestData.ShortKey()));
        var departureId = await TestData.IdOf(flight.CreateAirport(TestData.ShortKey()));
        var arrivalId = await TestData.IdOf(flight.CreateAirport(TestData.ShortKey()));
        var flightId = await TestData.IdOf(flight.CreateFlight("FT100", aircraftId, departureId, arrivalId));
        await TestData.IdOf(flight.CreateSeat(flightId, seatNumber));

        await Poll.UntilAsync(() => flight.GetFlight(flightId), (status, _) => status == HttpStatusCode.OK, $"flight {flightId} in Flight's read model");
        await Poll.UntilAsync(
            () => flight.GetAvailableSeats(flightId),
            (status, body) => status == HttpStatusCode.OK && body.Contains($"\"{seatNumber}\"", StringComparison.Ordinal),
            $"seat {seatNumber} of flight {flightId} in Flight's read model");
        return flightId;
    }
}