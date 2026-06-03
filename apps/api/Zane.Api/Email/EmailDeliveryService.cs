using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zane.Domain.Notifications;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Email;

public sealed class EmailDeliveryService(IServiceScopeFactory scopeFactory, IEmailSender sender)
{
    public async Task SendAsync(Guid taskId, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var task = await db.EmailDeliveryTasks
            .FirstOrDefaultAsync(item => item.Id == taskId, cancellationToken);

        if (task is null || task.Status is EmailDeliveryStatus.Succeeded or EmailDeliveryStatus.Skipped)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        task.Status = EmailDeliveryStatus.Sending;
        task.AttemptCount += 1;
        task.UpdatedAt = now;
        task.LastError = null;
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            await sender.SendAsync(
                new EmailMessage(task.RecipientEmail, task.Subject, task.HtmlBody, task.TextBody),
                cancellationToken);

            task.Status = EmailDeliveryStatus.Succeeded;
            task.SentAt = DateTimeOffset.UtcNow;
            task.UpdatedAt = task.SentAt.Value;
            task.LastError = null;
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            task.Status = EmailDeliveryStatus.Failed;
            task.LastError = TruncateError(ex.Message);
            task.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static string TruncateError(string message)
    {
        return message.Length <= 1000 ? message : message[..1000];
    }
}
