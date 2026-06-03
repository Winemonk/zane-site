namespace Zane.Domain.Notifications;

public enum EmailDeliveryStatus
{
    Pending = 0,
    Sending = 1,
    Succeeded = 2,
    Failed = 3,
    Skipped = 4
}
