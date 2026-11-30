using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Identity.Data.Seed;

// Seeds once Wolverine has started: the seeder publishes UserCreated for each seed user, and Wolverine throws on any
// publish before its host starts. Griffin's UseMigration seeds before app.Run(), so on an empty database Identity crashed
// right after saving the users, and they never reached Passenger.
public class IdentitySeedService(IServiceScopeFactory scopeFactory, IWebHostEnvironment env) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // The repo's integration tests seed their own users (ITestDataSeeder), as Griffin's SeedManager does.
        if (env.IsEnvironment("test"))
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IdentityDataSeeder>().SeedAllAsync();
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
