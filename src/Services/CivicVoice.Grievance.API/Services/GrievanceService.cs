using System.Text.Json;
using Microsoft.Data.SqlClient;
using CivicVoice.Grievance.API.Data;
using CivicVoice.Grievance.API.Entities;
using CivicVoice.Grievance.API.Models;
using CivicVoice.Shared.Contracts;
using Microsoft.EntityFrameworkCore;

namespace CivicVoice.Grievance.API.Services;

public sealed class GrievanceService(
    GrievanceDbContext db,
    IDepartmentApiClient departmentClient,
    IBlobAttachmentStorage blobStorage,
    TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions EventJsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<GrievanceResponse> CreateAsync(
        CreateGrievanceRequest request, string citizenId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(citizenId) || citizenId.Length > 450)
        {
            throw new CivicVoiceApiException(401, "Authentication required", "A valid citizen identity is required.");
        }

        var description = request.Description.Trim();
        if (description.Length is < 10 or > 2000)
        {
            throw new CivicVoiceApiException(422, "Invalid grievance",
                "Description must be between 10 and 2000 characters.");
        }

        if (request.Photograph is not null)
        {
            ValidatePhotograph(request.Photograph);
            if (!await blobStorage.IsOwnedAsync(request.Photograph, citizenId, ct))
            {
                throw new CivicVoiceApiException(422, "Invalid photograph",
                    "The uploaded photograph is missing or does not belong to the authenticated citizen.");
            }
        }

        var route = await departmentClient.RouteAsync(request.CategoryId, request.WardId, ct);
        if (route.SlaHours is < 1 or > 720)
        {
            throw new CivicVoiceApiException(503, "Invalid routing policy",
                "The Department Service returned an invalid SLA policy.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var entity = new GrievanceRecord
        {
            CitizenId = citizenId,
            WardId = route.WardId,
            CategoryId = route.CategoryId,
            DepartmentId = route.DepartmentId,
            Description = description,
            IsAnonymous = request.IsAnonymous,
            Status = GrievanceStatusCode.Submitted,
            CreatedAtUtc = now,
            DueAtUtc = now.AddHours(route.SlaHours)
        };

        if (request.Photograph is { } photo)
        {
            entity.Attachments.Add(new GrievanceAttachmentRecord
            {
                FileName = Path.GetFileName(photo.FileName.Trim()),
                ContentType = photo.ContentType,
                SizeBytes = photo.SizeBytes,
                StorageKey = photo.StorageKey.Trim(),
                CreatedAtUtc = now
            });
        }

        var initialStatus = new GrievanceStatusChanged(
            Guid.NewGuid(), 0, route.DepartmentId, route.CategoryId, null,
            GrievanceStatusCode.Submitted, now, now, citizenId, entity.DueAtUtc);
        var assignment = new GrievanceAssignmentRequested(
            Guid.NewGuid(), 0, route.DepartmentId, null, now);

        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct)
            : null;
        db.Grievances.Add(entity);
        await db.SaveChangesAsync(ct);

        initialStatus = initialStatus with { GrievanceId = entity.Id };
        assignment = assignment with { GrievanceId = entity.Id };
        db.Outbox.AddRange(
            CreateOutbox("GrievanceStatusChanged", initialStatus, now),
            CreateOutbox("GrievanceAssignmentRequested", assignment, now));
        await db.SaveChangesAsync(ct);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }

        return ToResponse(entity);
    }

    public async Task<GrievanceResponse?> GetAsync(int id, CancellationToken ct)
    {
        var entity = await db.Grievances.AsNoTracking().Include(x => x.Attachments)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        return entity is null ? null : ToResponse(entity);
    }

    public async Task<PagedResponse<GrievanceResponse>> SearchAsync(
        GrievanceListQuery queryParameters, string? enforcedCitizenId, CancellationToken ct)
    {
        if (queryParameters.Page < 1 || queryParameters.PageSize is < 1 or > 100)
        {
            throw new CivicVoiceApiException(422, "Invalid pagination",
                "Page must be positive and page size must be between 1 and 100.");
        }

        if (queryParameters.Status is { } status && !Enum.IsDefined(status))
        {
            throw new CivicVoiceApiException(422, "Invalid status", "The requested grievance status is not valid.");
        }

        if (queryParameters.FromUtc.HasValue && queryParameters.ToUtc.HasValue &&
            queryParameters.FromUtc.Value > queryParameters.ToUtc.Value)
        {
            throw new CivicVoiceApiException(422, "Invalid date range",
                "The start date must be on or before the end date.");
        }

        if (queryParameters.SlaStatus is not null &&
            queryParameters.SlaStatus is not ("breached" or "on-track"))
        {
            throw new CivicVoiceApiException(422, "Invalid SLA filter",
                "SLA status must be either breached or on-track.");
        }

        IQueryable<GrievanceRecord> query = db.Grievances.AsNoTracking().Include(x => x.Attachments);
        if (!string.IsNullOrWhiteSpace(enforcedCitizenId))
        {
            query = query.Where(x => x.CitizenId == enforcedCitizenId);
        }

        if (!string.IsNullOrWhiteSpace(queryParameters.CitizenId))
        {
            query = query.Where(x => x.CitizenId == queryParameters.CitizenId.Trim());
        }

        if (queryParameters.DepartmentId.HasValue)
        {
            query = query.Where(x => x.DepartmentId == queryParameters.DepartmentId.Value);
        }

        if (queryParameters.CategoryId.HasValue)
        {
            query = query.Where(x => x.CategoryId == queryParameters.CategoryId.Value);
        }

        if (queryParameters.WardId.HasValue)
        {
            query = query.Where(x => x.WardId == queryParameters.WardId.Value);
        }

        if (queryParameters.Status.HasValue)
        {
            query = query.Where(x => x.Status == queryParameters.Status.Value);
        }

        if (queryParameters.FromUtc.HasValue)
        {
            query = query.Where(x =>
                x.CreatedAtUtc >= queryParameters.FromUtc.Value.ToUniversalTime());
        }

        if (queryParameters.ToUtc.HasValue)
        {
            query = query.Where(x =>
                x.CreatedAtUtc <= queryParameters.ToUtc.Value.ToUniversalTime());
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (queryParameters.OverdueOnly || queryParameters.SlaStatus == "breached")
        {
            query = query.Where(x =>
                x.Status != GrievanceStatusCode.Resolved &&
                x.Status != GrievanceStatusCode.Rejected &&
                x.DueAtUtc < now);
        }
        else if (queryParameters.SlaStatus == "on-track")
        {
            query = query.Where(x =>
                x.Status != GrievanceStatusCode.Resolved &&
                x.Status != GrievanceStatusCode.Rejected &&
                x.DueAtUtc >= now);
        }

        if (!string.IsNullOrWhiteSpace(queryParameters.Search))
        {
            var term = queryParameters.Search.Trim();
            query = query.Where(x => x.Description.Contains(term));
        }

        var totalCount = await query.CountAsync(ct);
        var ordered = queryParameters.SortBy?.ToLowerInvariant() switch
        {
            "deadline" => queryParameters.SortDescending
                ? query.OrderByDescending(x => x.DueAtUtc)
                : query.OrderBy(x => x.DueAtUtc),
            "oldest" => queryParameters.SortDescending
                ? query.OrderByDescending(x => x.CreatedAtUtc)
                : query.OrderBy(x => x.CreatedAtUtc),
            _ => queryParameters.SortDescending
                ? query.OrderByDescending(x => x.CreatedAtUtc)
                : query.OrderBy(x => x.CreatedAtUtc)
        };
        var records = await ordered.ThenByDescending(x => x.Id)
            .Skip((queryParameters.Page - 1) * queryParameters.PageSize)
            .Take(queryParameters.PageSize)
            .ToListAsync(ct);
        var items = records.Select(ToResponse).ToList();

        return new PagedResponse<GrievanceResponse>(
            items, queryParameters.Page, queryParameters.PageSize, totalCount,
            (int)Math.Ceiling(totalCount / (double)queryParameters.PageSize));
    }

    public async Task<GrievanceResponse> UpdateStatusAsync(
        int id,
        GrievanceStatusCode newStatus,
        string changedBy,
        string? assignedOfficerId,
        byte[] expectedVersion,
        CancellationToken ct)
    {
        if (expectedVersion.Length == 0)
        {
            throw new CivicVoiceApiException(428, "Precondition required", "Supply the current ETag in the If-Match header.");
        }

        if (!Enum.IsDefined(newStatus))
        {
            throw new CivicVoiceApiException(422, "Invalid status", "The requested grievance status is not valid.");
        }

        var grievance = await db.Grievances.Include(x => x.Attachments)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (grievance is null)
        {
            throw new CivicVoiceApiException(404, "Grievance not found", "The requested grievance does not exist.");
        }

        if (!IsValidTransition(grievance.Status, newStatus))
        {
            throw new CivicVoiceApiException(409, "Invalid status transition",
                $"Cannot transition from {grievance.Status} to {newStatus}.");
        }

        if (!grievance.RowVersion.AsSpan().SequenceEqual(expectedVersion))
        {
            throw new CivicVoiceApiException(412, "Stale grievance version",
                "The grievance was updated by another request. Reload it and retry.");
        }

        var oldStatus = grievance.Status;
        grievance.Status = newStatus;
        db.Entry(grievance).Property(x => x.RowVersion).OriginalValue = expectedVersion;
        var now = timeProvider.GetUtcNow().UtcDateTime;
        db.Outbox.Add(CreateOutbox("GrievanceStatusChanged",
            new GrievanceStatusChanged(
                Guid.NewGuid(), grievance.Id, grievance.DepartmentId, grievance.CategoryId,
                oldStatus, newStatus, grievance.CreatedAtUtc, now, changedBy, grievance.DueAtUtc),
            now));

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new CivicVoiceApiException(412, "Stale grievance version",
                "The grievance was updated by another request. Reload it and retry.");
        }

        return ToResponse(grievance);
    }

    public async Task<FeedbackResponse> SubmitFeedbackAsync(
        int grievanceId, string citizenId, int rating, string? comments, CancellationToken ct)
    {
        if (rating is < 1 or > 5)
        {
            throw new CivicVoiceApiException(422, "Invalid feedback", "Rating must be between 1 and 5.");
        }

        if (comments?.Length > 1000)
        {
            throw new CivicVoiceApiException(422, "Invalid feedback", "Comments cannot exceed 1000 characters.");
        }

        var grievance = await db.Grievances.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == grievanceId, ct);
        if (grievance is null)
        {
            throw new CivicVoiceApiException(404, "Grievance not found", "The requested grievance does not exist.");
        }

        if (grievance.CitizenId != citizenId)
        {
            throw new CivicVoiceApiException(403, "Feedback not allowed",
                "You can only provide feedback for your own grievances.");
        }

        if (grievance.Status != GrievanceStatusCode.Resolved)
        {
            throw new CivicVoiceApiException(409, "Feedback not allowed",
                "Feedback can only be submitted for resolved grievances.");
        }

        if (await db.Feedback.AnyAsync(x => x.GrievanceId == grievanceId && x.CitizenId == citizenId, ct))
        {
            throw new CivicVoiceApiException(409, "Duplicate feedback",
                "You have already submitted feedback for this grievance.");
        }

        var entity = new FeedbackRecord
        {
            GrievanceId = grievanceId,
            CitizenId = citizenId,
            Rating = rating,
            Comments = comments?.Trim(),
            CreatedAtUtc = timeProvider.GetUtcNow().UtcDateTime
        };
        db.Feedback.Add(entity);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
        {
            throw new CivicVoiceApiException(409, "Duplicate feedback",
                "You have already submitted feedback for this grievance.");
        }

        return ToResponse(entity);
    }

    public async Task<IReadOnlyList<FeedbackResponse>> GetFeedbackAsync(int grievanceId, CancellationToken ct)
    {
        if (!await db.Grievances.AnyAsync(x => x.Id == grievanceId, ct))
        {
            throw new CivicVoiceApiException(404, "Grievance not found", "The requested grievance does not exist.");
        }

        return await db.Feedback.AsNoTracking().Where(x => x.GrievanceId == grievanceId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Select(x => new FeedbackResponse(x.Id, x.GrievanceId, x.CitizenId, x.Rating, x.Comments, x.CreatedAtUtc))
            .ToListAsync(ct);
    }

    public async Task<bool> IsOwnerAsync(int grievanceId, string citizenId, CancellationToken ct) =>
        await db.Grievances.AnyAsync(x => x.Id == grievanceId && x.CitizenId == citizenId, ct);

    public async Task<bool> IsAssignedOfficerAsync(
        int grievanceId, int departmentId, string officerId, CancellationToken ct)
    {
        var grievance = await db.Grievances.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == grievanceId, ct);
        if (grievance is null || grievance.DepartmentId != departmentId)
        {
            return false;
        }

        var assignments = await departmentClient.GetAssignmentsAsync(grievanceId, ct);
        return assignments.Any(x => x.IsActive &&
            x.DepartmentId == departmentId && x.OfficerId == officerId);
    }

    public Task<bool> IsOfficerInDepartmentAsync(string officerId, int departmentId, CancellationToken ct) =>
        departmentClient.IsOfficerInDepartmentAsync(officerId, departmentId, ct);

    public static bool IsValidTransition(GrievanceStatusCode from, GrievanceStatusCode to) =>
        from switch
        {
            GrievanceStatusCode.Submitted => to is GrievanceStatusCode.Assigned or GrievanceStatusCode.Rejected,
            GrievanceStatusCode.Assigned => to is GrievanceStatusCode.InProgress or GrievanceStatusCode.Rejected,
            GrievanceStatusCode.InProgress => to is GrievanceStatusCode.Resolved or GrievanceStatusCode.Rejected,
            _ => false
        };

    private static OutboxMessage CreateOutbox<T>(string eventType, T payload, DateTime now) =>
        new()
        {
            Id = Guid.NewGuid(),
            EventType = eventType,
            Payload = JsonSerializer.Serialize(payload, EventJsonOptions),
            CreatedAtUtc = now
        };

    private static void ValidatePhotograph(PhotographMetadataRequest photo)
    {
        var supportedTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "image/jpeg", "image/png", "image/webp"
        };
        if (!supportedTypes.Contains(photo.ContentType) ||
            photo.SizeBytes is < 1 or > 5 * 1024 * 1024 ||
            string.IsNullOrWhiteSpace(photo.FileName) ||
            Path.GetFileName(photo.FileName) != photo.FileName ||
            string.IsNullOrWhiteSpace(photo.StorageKey) ||
            photo.StorageKey.Contains("..", StringComparison.Ordinal))
        {
            throw new CivicVoiceApiException(422, "Invalid photograph metadata",
                "Use a JPEG, PNG or WebP photograph up to 5 MB with a safe file name and storage key.");
        }
    }

    private static GrievanceResponse ToResponse(GrievanceRecord entity) =>
        new(entity.Id, entity.CitizenId, entity.WardId, entity.CategoryId, entity.DepartmentId,
            entity.Description, entity.IsAnonymous, entity.Status, entity.CreatedAtUtc, entity.DueAtUtc,
            Convert.ToBase64String(entity.RowVersion),
            entity.Attachments.OrderBy(x => x.CreatedAtUtc)
                .Select(x => new AttachmentResponse(x.Id, x.FileName, x.ContentType,
                    x.SizeBytes, x.StorageKey, x.CreatedAtUtc)).ToList());

    private static FeedbackResponse ToResponse(FeedbackRecord entity) =>
        new(entity.Id, entity.GrievanceId, entity.CitizenId, entity.Rating, entity.Comments, entity.CreatedAtUtc);

    private static bool IsUniqueConstraintViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 };
}
