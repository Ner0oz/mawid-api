using Mawid.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Api.Common;

public static class DatabaseStartup
{
    /// <summary>
    /// Off unless configured. docker-compose.yml turns both on, so one command gives a working system.
    /// The live API gets its migrations from the deploy workflow instead.
    /// </summary>
    public static async Task PrepareDatabaseAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();

        if (app.Configuration.GetValue<bool>("Database:MigrateOnStart"))
        {
            await scope.ServiceProvider.GetRequiredService<MawidDbContext>().Database.MigrateAsync();
        }

        if (app.Configuration.GetValue<bool>("Demo:Seed"))
        {
            await scope.ServiceProvider.GetRequiredService<DemoData>().SeedAsync(app.Configuration["Demo:Password"], CancellationToken.None);
        }
    }
}
