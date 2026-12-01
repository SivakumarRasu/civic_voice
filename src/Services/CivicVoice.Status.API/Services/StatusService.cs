using CivicVoice.Shared.Contracts;
using CivicVoice.Status.API.Data;
using CivicVoice.Status.API.Entities;
using CivicVoice.Status.API.Models;
using Microsoft.EntityFrameworkCore;

namespace CivicVoice.Status.API.Services;

public sealed class StatusService(StatusDbContext db)
{
    public async Task RecordAsync(RecordStatusRequest request, CancellationToken ct)
    {
        ValidateStatusRequest(request);
        var existing = await db.StatusHistory.AnyAsync(x => x.EventId == request.EventId, ct);
        if (existing)
        {
            return;
        }

        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct)
            : null;

        db.StatusHistory.Add(new StatusHistoryRecord
        {
            EventId = request.EventId,
            GrievanceId = request.GrievanceId,
            DepartmentId = request.DepartmentId,
            CategoryId = request.CategoryId,
            OldStatus = request.OldStatus,
            NewStatus = request.NewStatus,
            ChangedBy = request.ChangedBy.Trim(),
            ChangedAtUtc = request.ChangedAtUtc.ToUniversalTime()
        });

        var tracking = await db.SlaTracking.SingleOrDefaultAsync(x => x.GrievanceId == request.GrievanceId, ct);
        if (tracking is null)
        {
            tracking = new SlaTrackingRecord
            {
                GrievanceId = request.GrievanceId,
                DepartmentId = request.DepartmentId,
                CategoryId = request.CategoryId,
                CreatedAtUtc = request.CreatedAtUtc.ToUniversalTime(),
                DeadlineUtc = request.DueAtUtc.ToUniversalTime(),
                CurrentStatus = request.NewStatus,
                LastUpdatedAtUtc = request.ChangedAtUtc.ToUniversalTime()
            };
            db.SlaTracking.Add(tracking);
        }
        else if (request.ChangedAtUtc.ToUniversalTime() >= tracking.LastUpdatedAtUtc)
        {
            tracking.DepartmentId = request.DepartmentId;
            tracking.CategoryId = request.CategoryId;
            tracking.DeadlineUtc = request.DueAtUtc.ToUniversalTime();
            tracking.CurrentStatus = request.NewStatus;
            tracking.LastUpdatedAtUtc = request.ChangedAtUtc.ToUniversalTime();
        }

        await db.SaveChangesAsync(ct);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }
    }

    public async Task<IReadOnlyList<StatusHistoryResponse>> GetHistoryAsync(int grievanceId, CancellationToken ct) =>
        await db.StatusHistory.AsNoTracking().Where(x => x.GrievanceId == grievanceId)
            .OrderBy(x => x.ChangedAtUtc).ThenBy(x => x.Id)
            .Select(x => new StatusHistoryResponse(x.EventId, x.GrievanceId, x.DepartmentId,
                x.CategoryId, x.OldStatus, x.NewStatus, x.ChangedBy, x.ChangedAtUtc))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<SlaBreachResponse>> GetBreachesAsync(
        int? departmentId, DateTime nowUtc, CancellationToken ct)
    {
        var query = db.SlaTracking.AsNoTracking().Where(x =>
            x.DeadlineUtc < nowUtc &&
            x.CurrentStatus != GrievanceStatusCode.Resolved &&
            x.CurrentStatus != GrievanceStatusCode.Rejected);
        if (departmentId.HasValue)
        {
            query = query.Where(x => x.DepartmentId == departmentId.Value);
        }

        return await query.OrderBy(x => x.DeadlineUtc)
            .Select(x => new SlaBreachResponse(
                x.GrievanceId, x.DepartmentId, x.CategoryId, x.DeadlineUtc,
                x.CurrentStatus, (int)Math.Floor((nowUtc - x.DeadlineUtc).TotalHours)))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<SlaReportItem>> GetReportAsync(DateTime nowUtc, CancellationToken ct)
    {
        var aggregates = await db.SlaTracking.AsNoTracking()
            .GroupBy(x => x.DepartmentId)
            .Select(group => new
            {
                DepartmentId = group.Key,
                Total = group.Count(),
                Open = group.Count(x =>
                x.CurrentStatus != GrievanceStatusCode.Resolved &&
                x.CurrentStatus != GrievanceStatusCode.Rejected),
                Breached = group.Count(x => x.DeadlineUtc < nowUtc &&
                x.CurrentStatus != GrievanceStatusCode.Resolved &&
                x.CurrentStatus != GrievanceStatusCode.Rejected),
                Resolved = group.Count(x => x.CurrentStatus == GrievanceStatusCode.Resolved)
            })
            .OrderBy(x => x.DepartmentId)
            .ToListAsync(ct);

        return aggregates.Select(x =>
            new SlaReportItem(x.DepartmentId, x.Total, x.Open, x.Breached, x.Resolved)).ToList();
    }

    public async Task<SlaAnalyticsResponse> GetAnalyticsAsync(
        DateTime? fromUtc,
        DateTime? toUtc,
        int? departmentId,
        int? categoryId,
        GrievanceStatusCode? status,
        DateTime nowUtc,
        CancellationToken ct)
    {
        if (fromUtc.HasValue && toUtc.HasValue && fromUtc.Value > toUtc.Value ||
            departmentId is <= 0 ||
            categoryId is <= 0 ||
            status.HasValue && !Enum.IsDefined(status.Value))
        {
            throw new CivicVoiceApiException(422, "Invalid analytics filters",
                "Date ranges, department, category, or status filters are invalid.");
        }

        var tracking = db.SlaTracking.AsNoTracking().AsQueryable();
        if (fromUtc.HasValue)
        {
            tracking = tracking.Where(item => item.CreatedAtUtc >= fromUtc.Value.ToUniversalTime());
        }

        if (toUtc.HasValue)
        {
            tracking = tracking.Where(item => item.CreatedAtUtc <= toUtc.Value.ToUniversalTime());
        }

        if (departmentId.HasValue)
        {
            tracking = tracking.Where(item => item.DepartmentId == departmentId.Value);
        }

        if (categoryId.HasValue)
        {
            tracking = tracking.Where(item => item.CategoryId == categoryId.Value);
        }

        if (status.HasValue)
        {
            tracking = tracking.Where(item => item.CurrentStatus == status.Value);
        }

        var activeStatuses = new[]
        {
            GrievanceStatusCode.Submitted,
            GrievanceStatusCode.Assigned,
            GrievanceStatusCode.InProgress
        };
        var totalTracked = await tracking.CountAsync(ct);
        var activeCases = await tracking.CountAsync(item => activeStatuses.Contains(item.CurrentStatus), ct);
        var approachingDeadline = await tracking.CountAsync(item =>
            activeStatuses.Contains(item.CurrentStatus) &&
            item.DeadlineUtc >= nowUtc &&
            item.DeadlineUtc <= nowUtc.AddHours(24), ct);
        var breachedCases = await tracking.CountAsync(item =>
            activeStatuses.Contains(item.CurrentStatus) && item.DeadlineUtc < nowUtc, ct);
        var resolvedCases = await tracking.CountAsync(
            item => item.CurrentStatus == GrievanceStatusCode.Resolved, ct);
        var resolvedOnTime = await tracking.CountAsync(
            item => item.CurrentStatus == GrievanceStatusCode.Resolved &&
                    item.LastUpdatedAtUtc <= item.DeadlineUtc, ct);
        double? averageResolutionSeconds = resolvedCases == 0
            ? null
            : await tracking
                .Where(item => item.CurrentStatus == GrievanceStatusCode.Resolved)
                .AverageAsync(item => (double)EF.Functions.DateDiffSecond(
                    item.CreatedAtUtc, item.LastUpdatedAtUtc), ct);

        var departments = await tracking.GroupBy(item => item.DepartmentId)
            .Select(group => new SlaDepartmentMetric(
                group.Key,
                group.Count(),
                group.Count(item => activeStatuses.Contains(item.CurrentStatus)),
                group.Count(item => item.CurrentStatus == GrievanceStatusCode.Resolved),
                group.Count(item => activeStatuses.Contains(item.CurrentStatus) && item.DeadlineUtc < nowUtc)))
            .OrderBy(item => item.DepartmentId)
            .ToListAsync(ct);

        var createdByMonth = await tracking
            .GroupBy(item => new { item.CreatedAtUtc.Year, item.CreatedAtUtc.Month })
            .Select(group => new { group.Key.Year, group.Key.Month, Count = group.Count() })
            .ToListAsync(ct);
        var resolvedHistory = db.StatusHistory.AsNoTracking()
            .Where(item => item.NewStatus == GrievanceStatusCode.Resolved &&
                           tracking.Any(tracked => tracked.GrievanceId == item.GrievanceId));
        if (fromUtc.HasValue)
        {
            resolvedHistory = resolvedHistory.Where(item => item.ChangedAtUtc >= fromUtc.Value.ToUniversalTime());
        }

        if (toUtc.HasValue)
        {
            resolvedHistory = resolvedHistory.Where(item => item.ChangedAtUtc <= toUtc.Value.ToUniversalTime());
        }

        var resolvedByMonth = await resolvedHistory
            .GroupBy(item => new { item.ChangedAtUtc.Year, item.ChangedAtUtc.Month })
            .Select(group => new { group.Key.Year, group.Key.Month, Count = group.Count() })
            .ToListAsync(ct);
        var resolvedCounts = resolvedByMonth.ToDictionary(
            item => (item.Year, item.Month), item => item.Count);
        var trends = createdByMonth.Select(item => new SlaTrendPoint(
                item.Year,
                item.Month,
                item.Count,
                resolvedCounts.GetValueOrDefault((item.Year, item.Month))))
            .Concat(resolvedByMonth
                .Where(item => createdByMonth.All(created =>
                    created.Year != item.Year || created.Month != item.Month))
                .Select(item => new SlaTrendPoint(item.Year, item.Month, 0, item.Count)))
            .OrderBy(item => item.Year)
            .ThenBy(item => item.Month)
            .ToList();

        var trackedIds = tracking.Select(item => item.GrievanceId);
        var escalations = await db.EscalationHistory.AsNoTracking()
            .Where(item => trackedIds.Contains(item.GrievanceId))
            .OrderByDescending(item => item.EscalatedAtUtc)
            .Take(10)
            .Select(item => new EscalationResponse(
                item.EventId, item.GrievanceId, item.DepartmentId, item.Level,
                item.Reason, item.EscalatedBy, item.EscalatedAtUtc))
            .ToListAsync(ct);
        if (fromUtc.HasValue)
        {
            escalations = escalations
                .Where(item => item.EscalatedAtUtc >= fromUtc.Value.ToUniversalTime()).ToList();
        }

        if (toUtc.HasValue)
        {
            escalations = escalations
                .Where(item => item.EscalatedAtUtc <= toUtc.Value.ToUniversalTime()).ToList();
        }

        var breaches = await tracking
            .Where(item => activeStatuses.Contains(item.CurrentStatus) && item.DeadlineUtc < nowUtc)
            .OrderBy(item => item.DeadlineUtc)
            .Take(50)
            .Select(item => new SlaBreachResponse(
                item.GrievanceId, item.DepartmentId, item.CategoryId, item.DeadlineUtc,
                item.CurrentStatus, (int)Math.Floor((nowUtc - item.DeadlineUtc).TotalHours)))
            .ToListAsync(ct);

        return new SlaAnalyticsResponse(
            totalTracked,
            activeCases,
            approachingDeadline,
            breachedCases,
            resolvedCases,
            resolvedOnTime,
            resolvedCases == 0 ? null : resolvedOnTime * 100d / resolvedCases,
            averageResolutionSeconds / 3600d,
            departments,
            trends,
            escalations,
            breaches);
    }

    public async Task<EscalationResponse> EscalateAsync(
        Guid eventId, int grievanceId, string reason, string escalatedBy, DateTime nowUtc, CancellationToken ct)
    {
        if (eventId == Guid.Empty)
        {
            throw new CivicVoiceApiException(422, "Invalid escalation", "An event ID is required.");
        }

        var duplicate = await db.EscalationHistory.AsNoTracking()
            .SingleOrDefaultAsync(x => x.EventId == eventId, ct);
        if (duplicate is not null)
        {
            return ToResponse(duplicate);
        }

        var tracking = await db.SlaTracking.SingleOrDefaultAsync(x => x.GrievanceId == grievanceId, ct);
        if (tracking is null)
        {
            throw new CivicVoiceApiException(404, "SLA record not found", "No SLA tracking record exists for this grievance.");
        }

        if (tracking.DeadlineUtc >= nowUtc ||
            tracking.CurrentStatus is GrievanceStatusCode.Resolved or GrievanceStatusCode.Rejected)
        {
            throw new CivicVoiceApiException(409, "SLA is not breached",
                "Only an overdue grievance that is still active can be escalated.");
        }

        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length is < 3 or > 1000)
        {
            throw new CivicVoiceApiException(422, "Invalid escalation", "Reason must contain 3 to 1000 characters.");
        }

        var level = await db.EscalationHistory.CountAsync(x => x.GrievanceId == grievanceId, ct) + 1;
        var entity = new EscalationHistoryRecord
        {
            EventId = eventId,
            GrievanceId = grievanceId,
            DepartmentId = tracking.DepartmentId,
            Level = level,
            Reason = reason.Trim(),
            EscalatedBy = escalatedBy,
            EscalatedAtUtc = nowUtc
        };
        db.EscalationHistory.Add(entity);
        await db.SaveChangesAsync(ct);
        return ToResponse(entity);
    }

    private static void ValidateStatusRequest(RecordStatusRequest request)
    {
        if (request.EventId == Guid.Empty || request.GrievanceId <= 0 ||
            request.DepartmentId <= 0 || request.CategoryId <= 0 ||
            !Enum.IsDefined(request.NewStatus) ||
            request.OldStatus is { } oldStatus && !Enum.IsDefined(oldStatus))
        {
            throw new CivicVoiceApiException(422, "Invalid status event", "Status event identifiers and status values are invalid.");
        }

        var created = request.CreatedAtUtc.ToUniversalTime();
        var changed = request.ChangedAtUtc.ToUniversalTime();
        var due = request.DueAtUtc.ToUniversalTime();
        if (request.CreatedAtUtc == default || request.ChangedAtUtc == default ||
            request.DueAtUtc == default || created > changed || due <= created ||
            due - created > TimeSpan.FromHours(720))
        {
            throw new CivicVoiceApiException(422, "Invalid SLA deadline",
                "The deadline must be after creation and no more than 720 hours after creation.");
        }

        if (string.IsNullOrWhiteSpace(request.ChangedBy) || request.ChangedBy.Trim().Length > 450)
        {
            throw new CivicVoiceApiException(422, "Invalid status event", "ChangedBy is required and cannot exceed 450 characters.");
        }
    }

    private static EscalationResponse ToResponse(EscalationHistoryRecord entity) =>
        new(entity.EventId, entity.GrievanceId, entity.DepartmentId, entity.Level,
            entity.Reason, entity.EscalatedBy, entity.EscalatedAtUtc);
}
