using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace Functional.Test.Clients;

// Identity (Duende IdentityServer): tokens for the other services, and user registration.
public class IdentityClient(HttpClient client)
{
    // The admin Identity seeds on its first start (Identity/Data/Seed/IdentityDataSeeder.cs), through the password grant
    // its only client allows (Identity/Configurations/Config.cs), with the scope of every API the tests call.
    public async Task<string> GetAdminToken()
    {
        using var response = await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["client_id"] = "client",
            ["client_secret"] = "secret",
            ["username"] = "samh",
            ["password"] = "Admin@123456",
            ["scope"] = "flight-api passenger-api booking-api identity-api role",
        }));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
    }

    public Task<HttpResponseMessage> RegisterUser(string username, string passportNumber) =>
        client.PostAsJsonAsync("/api/v1/identity/register-user", new
        {
            FirstName = "Test",
            LastName = username,
            Username = username,
            Email = $"{username}@test.com",
            Password = "User@123456",
            ConfirmPassword = "User@123456",
            PassportNumber = passportNumber,
        });

    private sealed record TokenResponse([property: JsonPropertyName("access_token")] string AccessToken);
}