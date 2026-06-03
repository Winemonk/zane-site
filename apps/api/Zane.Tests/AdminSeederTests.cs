using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Zane.Domain.Users;
using Zane.Infrastructure.Auth;
using Zane.Infrastructure.Persistence;
using Zane.Infrastructure.Seeding;

namespace Zane.Tests;

public sealed class AdminSeederTests
{
    [Fact]
    public async Task SeedAsync_CreatesSingleAdminAndDoesNotOverwriteExistingAdmin()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        await using var db = new AppDbContext(options);
        var seeder = new AdminSeeder(db, new PasswordHashingService());
        var seed = new AdminSeedOptions("admin@example.com", "admin", "StrongPassword123!");

        await seeder.SeedAsync(seed);
        await seeder.SeedAsync(seed with { Email = "changed@example.com", Nickname = "changed" });

        var admins = await db.Users.Where(user => user.Role == UserRole.Admin).ToListAsync();
        admins.Should().ContainSingle();
        admins[0].Email.Should().Be("admin@example.com");
        admins[0].Nickname.Should().Be("admin");
        admins[0].PasswordHash.Should().NotBe("StrongPassword123!");
        admins[0].PasswordHash.Should().NotBeNullOrWhiteSpace();
    }
}
