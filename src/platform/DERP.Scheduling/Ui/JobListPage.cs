namespace DERP.Scheduling;

public sealed record JobListPagination(int Limit, int Offset, bool HasNext, string? JobKey, Guid? ScheduleId);

public sealed record JobListPage<T>(IReadOnlyList<T> Rows, JobListPagination Pagination)
{
    public static async Task<JobListPage<T>> Load(
        Func<int, CancellationToken, Task<JobPage<T>>> read, int offset, CancellationToken ct,
        string? jobKey = null, Guid? scheduleId = null)
    {
        var page = await read(offset, ct);
        var nextOffset = page.Offset + page.Limit;
        // Use the same authorized query and filters: a hidden row isn't a reason to offer a next page.
        var hasNext = page.Rows.Count > 0 && nextOffset <= JobOperations.MaxListOffset
            && (await read(nextOffset, ct)).Rows.Count > 0;
        return new(page.Rows, new(page.Limit, page.Offset, hasNext, jobKey, scheduleId));
    }
}
