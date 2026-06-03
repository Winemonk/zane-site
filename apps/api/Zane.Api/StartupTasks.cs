using Microsoft.EntityFrameworkCore;
using Zane.Infrastructure.Persistence;
using Zane.Infrastructure.Seeding;

namespace Zane.Api;

public static class StartupTasks
{
    public static async Task ApplyMigrationsAndSeedAsync(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetService<AppDbContext>();
        if (db is null)
        {
            return;
        }

        if (db.Database.IsRelational())
        {
            await db.Database.MigrateAsync();
        }

        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var adminEmail = configuration["Admin:Email"];
        var adminNickname = configuration["Admin:Nickname"];
        var adminPassword = configuration["Admin:InitialPassword"];

        if (string.IsNullOrWhiteSpace(adminEmail)
            || string.IsNullOrWhiteSpace(adminNickname)
            || string.IsNullOrWhiteSpace(adminPassword))
        {
            return;
        }

        var seeder = scope.ServiceProvider.GetRequiredService<AdminSeeder>();
        await seeder.SeedAsync(new AdminSeedOptions(adminEmail, adminNickname, adminPassword));
    }
}
