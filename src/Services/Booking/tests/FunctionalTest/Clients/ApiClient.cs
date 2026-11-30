using System.Net.Http.Json;
using Booking.Booking.Features.CreatingBook.V1;

namespace Functional.Test.Clients;

public class ApiClient(HttpClient client)
{
    public Task<HttpResponseMessage> GetHealth() => client.GetAsync("/health");

    public Task<HttpResponseMessage> CreateBooking(Guid passengerId, Guid flightId, string description) =>
        client.PostAsJsonAsync("/api/v1/booking", new CreateBookingRequestDto(passengerId, flightId, description));
}