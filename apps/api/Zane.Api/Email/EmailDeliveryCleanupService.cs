using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Email;

public sealed class EmailDeliveryCleanupService(IServiceScopeFactory scopeFactory)
{
    private static readonly TimeSpan Retention = TimeSpan.FromDays(90);

    public Task<EmailDeliveryCleanupResult> CleanupAsync()
    {
        return CleanupAsync(DateTimeOffset.UtcNow, CancellationToken.None);
    }

    public async Task<EmailDeliveryCleanupResult> CleanupAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var cutoff = now - Retention;

        var oldTasks = await db.EmailDeliveryTasks
            .Where(task => task.CreatedAt < cutoff)
            .ToListAsync(cancellationToken);

        db.EmailDeliveryTasks.RemoveRange(oldTasks);
        await db.SaveChangesAsync(cancellationToken);

        return new EmailDeliveryCleanupResult(oldTasks.Count, cutoff);
    }
}

public sealed record EmailDeliveryCleanupResult(int Deleted, DateTimeOffset Cutoff);
