using Hangfire;

namespace Zane.Api.Email;

public sealed class HangfireEmailDeliveryScheduler : IEmailDeliveryScheduler
{
    public void Enqueue(Guid taskId)
    {
        BackgroundJob.Enqueue<EmailDeliveryService>(service => service.SendAsync(taskId, CancellationToken.None));
    }
}

public sealed class NoopEmailDeliveryScheduler : IEmailDeliveryScheduler
{
    public void Enqueue(Guid taskId)
    {
    }
}
