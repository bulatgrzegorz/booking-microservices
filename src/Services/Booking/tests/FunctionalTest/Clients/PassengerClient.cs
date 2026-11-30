namespace Functional.Test.Clients;

// Passenger: creates a passenger for every user Identity announces (UserCreated); reads from its Mongo read model.
public class PassengerClient(HttpClient client)
{
    public Task<HttpResponseMessage> GetPassenger(Guid passengerId) => client.GetAsync($"/api/v1/passenger/{passengerId}");
}