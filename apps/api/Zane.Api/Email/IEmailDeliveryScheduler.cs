namespace Zane.Api.Email;

public interface IEmailDeliveryScheduler
{
    void Enqueue(Guid taskId);
}
