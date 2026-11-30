using System.Net.Http.Json;

namespace Functional.Test.Clients;

// Flight: aircraft, airports, flights and seats (writes to PostgreSQL; reads from its Mongo read model).
public class FlightClient(HttpClient client)
{
    public Task<HttpResponseMessage> CreateAircraft(string model) =>
        client.PostAsJsonAsync("/api/v1/flight/aircraft", new { Name = "Test aircraft", Model = model, ManufacturingYear = 2015 });

    public Task<HttpResponseMessage> CreateAirport(string code) =>
        client.PostAsJsonAsync("/api/v1/flight/airport", new { Name = "Test airport", Address = "Test", Code = code });

    public Task<HttpResponseMessage> CreateFlight(string flightNumber, Guid aircraftId, Guid departureAirportId, Guid arriveAirportId)
    {
        var date = DateTime.UtcNow.Date.AddDays(30);
        return client.PostAsJsonAsync("/api/v1/flight", new
        {
            FlightNumber = flightNumber,
            AircraftId = aircraftId,
            DepartureAirportId = departureAirportId,
            DepartureDate = date,
            ArriveDate = date.AddHours(2),
            ArriveAirportId = arriveAirportId,
            DurationMinutes = 120,
            FlightDate = date,
            Status = 1, // FlightStatus.Flying
            Price = 100,
        });
    }

    public Task<HttpResponseMessage> CreateSeat(Guid flightId, string seatNumber) =>
        client.PostAsJsonAsync("/api/v1/flight/seat", new
        {
            SeatNumber = seatNumber,
            Type = 1, // SeatType.Window
            Class = 3, // SeatClass.Economy
            FlightId = flightId,
        });

    public Task<HttpResponseMessage> GetFlight(Guid flightId) => client.GetAsync($"/api/v1/flight/{flightId}");

    public Task<HttpResponseMessage> GetAvailableSeats(Guid flightId) => client.GetAsync($"/api/v1/flight/get-available-seats/{flightId}");
}