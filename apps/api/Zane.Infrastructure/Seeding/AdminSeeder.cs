using Microsoft.EntityFrameworkCore;
using Zane.Domain.Users;
using Zane.Infrastructure.Auth;
using Zane.Infrastructure.Persistence;

namespace Zane.Infrastructure.Seeding;

public sealed class AdminSeeder
{
    private readonly AppDbContext _db;
    private readonly PasswordHashingService _passwordHashing;

    public AdminSeeder(AppDbContext db, PasswordHashingService passwordHashing)
    {
        _db = db;
        _passwordHashing = passwordHashing;
    }

    public async Task SeedAsync(AdminSeedOptions options, CancellationToken cancellationToken = default)
    {
        if (await _db.Users.AnyAsync(user => user.Role == UserRole.Admin, cancellationToken))
        {
            return;
        }

        var admin = new User
        {
            Email = options.Email,
            Nickname = options.Nickname,
            PasswordHash = _passwordHashing.Hash(options.Password),
            Role = UserRole.Admin,
            Status = UserStatus.Active
        };

        _db.Users.Add(admin);
        await _db.SaveChangesAsync(cancellationToken);
    }
}
