namespace Zane.Api.Operations;

public interface IBackgroundJobOperations
{
    BackgroundJobSummary GetSummary();

    BackgroundJobListResult GetFailedJobs(int page, int pageSize);

    bool Retry(string jobId);
}

public sealed record BackgroundJobSummary(
    bool HangfireConfigured,
    IReadOnlyList<string> RecurringJobs,
    long FailedCount,
    long EnqueuedCount,
    long ProcessingCount,
    long SucceededCount);

public sealed record BackgroundJobListResult(
    IReadOnlyList<BackgroundJobListItem> Items,
    bool HasMore);

public sealed record BackgroundJobListItem(
    string Id,
    string Name,
    string State,
    string? Reason,
    string? ExceptionMessage,
    DateTimeOffset? CreatedAt,
    DateTimeOffset? FailedAt);
