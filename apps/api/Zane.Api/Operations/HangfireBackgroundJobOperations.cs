using Hangfire;
using Hangfire.Storage;

namespace Zane.Api.Operations;

public sealed class HangfireBackgroundJobOperations(IConfiguration configuration) : IBackgroundJobOperations
{
    public BackgroundJobSummary GetSummary()
    {
        if (!IsConfigured())
        {
            return EmptySummary(false);
        }

        try
        {
            var monitor = JobStorage.Current.GetMonitoringApi();
            var statistics = monitor.GetStatistics();
            var recurringJobs = JobStorage.Current
                .GetConnection()
                .GetRecurringJobs()
                .Where(job => !job.Removed)
                .Select(job => job.Id)
                .Order(StringComparer.Ordinal)
                .ToList();

            return new BackgroundJobSummary(
                true,
                recurringJobs,
                statistics.Failed,
                statistics.Enqueued,
                statistics.Processing,
                statistics.Succeeded);
        }
        catch
        {
            return EmptySummary(false);
        }
    }

    public BackgroundJobListResult GetFailedJobs(int page, int pageSize)
    {
        if (!IsConfigured())
        {
            return new BackgroundJobListResult([], false);
        }

        try
        {
            var from = Math.Max(page - 1, 0) * pageSize;
            var jobs = JobStorage.Current.GetMonitoringApi().FailedJobs(from, pageSize + 1);
            var items = jobs
                .Take(pageSize)
                .Select(item => new BackgroundJobListItem(
                    item.Key,
                    FormatJobName(item.Value.Job?.Type?.Name, item.Value.Job?.Method?.Name),
                    "Failed",
                    item.Value.Reason,
                    item.Value.ExceptionMessage,
                    null,
                    item.Value.FailedAt.HasValue ? new DateTimeOffset(item.Value.FailedAt.Value) : null))
                .ToList();

            return new BackgroundJobListResult(items, jobs.Count > pageSize);
        }
        catch
        {
            return new BackgroundJobListResult([], false);
        }
    }

    public bool Retry(string jobId)
    {
        if (!IsConfigured() || string.IsNullOrWhiteSpace(jobId))
        {
            return false;
        }

        try
        {
            return BackgroundJob.Requeue(jobId);
        }
        catch
        {
            return false;
        }
    }

    private bool IsConfigured()
    {
        return !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Hangfire")) ||
            !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Postgres"));
    }

    private static BackgroundJobSummary EmptySummary(bool configured)
    {
        return new BackgroundJobSummary(configured, [], 0, 0, 0, 0);
    }

    private static string FormatJobName(string? typeName, string? methodName)
    {
        if (string.IsNullOrWhiteSpace(typeName) && string.IsNullOrWhiteSpace(methodName))
        {
            return "Unknown job";
        }

        if (string.IsNullOrWhiteSpace(typeName))
        {
            return methodName!;
        }

        if (string.IsNullOrWhiteSpace(methodName))
        {
            return typeName;
        }

        return $"{typeName}.{methodName}";
    }
}
