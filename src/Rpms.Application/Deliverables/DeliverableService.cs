using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Application.History;
using Rpms.Application.Milestones;
using Rpms.Contracts.Common;
using Rpms.Contracts.Deliverables;
using Rpms.Domain.Deliverables;
using Rpms.Domain.Enums;

namespace Rpms.Application.Deliverables;

/// <summary>
/// Deliverables of a project (SRS 2.2, 4.4, BR-10). The file goes to <see cref="IFileStorage"/> before the database
/// transaction, so the project lock is not held during an upload; a file whose row is not saved is deleted again.
/// </summary>
public sealed class DeliverableService(
    IRpmsDbContext db,
    ICurrentUser user,
    IRecordAccessService access,
    IStatusHistoryService history,
    IFileStorage storage,
    TimeProvider clock) : IDeliverableService
{
    public const long MaxFileBytes = 20 * 1024 * 1024;

    public static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(10);

    /// <summary>SRS 4.2: PDF, DOCX, ZIP, CSV. The content type follows the extension, not the client.</summary>
    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".zip"] = "application/zip",
        [".csv"] = "text/csv",
    };

    public async Task<PagedResult<DeliverableResponse>> ListAsync(
        int projectId, DeliverableListQuery query, CancellationToken ct)
    {
        await db.EnsureCanViewProjectAsync(access, user, projectId, ct);
        var deliverables = db.Deliverables.AsNoTracking().Where(d => d.ProjectId == projectId);

        if (EnumText.TryParse<DeliverableStatus>(query.Status, out var status))
        {
            deliverables = deliverables.Where(d => d.Status == status);
        }

        if (EnumText.TryParse<DeliverableType>(query.Type, out var type))
        {
            deliverables = deliverables.Where(d => d.Type == type);
        }

        if (query.MilestoneId is { } milestoneId)
        {
            deliverables = deliverables.Where(d => d.MilestoneId == milestoneId);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            deliverables = deliverables.Where(d => d.Title.Contains(term) || d.OriginalFileName.Contains(term));
        }

        var ordered = (query.SortBy?.ToLowerInvariant(), query.Descending) switch
        {
            ("title", false) => deliverables.OrderBy(d => d.Title),
            ("title", true) => deliverables.OrderByDescending(d => d.Title),
            ("status", false) => deliverables.OrderBy(d => d.Status),
            ("status", true) => deliverables.OrderByDescending(d => d.Status),
            ("type", false) => deliverables.OrderBy(d => d.Type),
            ("type", true) => deliverables.OrderByDescending(d => d.Type),
            (_, true) => deliverables.OrderByDescending(d => d.SubmittedAt),
            _ => deliverables.OrderBy(d => d.SubmittedAt),
        };

        var page = await Project(ordered.ThenBy(d => d.DeliverableId)).ToPagedResultAsync(query, ct);
        return PagedResult<DeliverableResponse>.Create(
            page.Items.Select(ToResponse).ToList(), page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<DeliverableResponse> CreateAsync(
        int projectId, CreateDeliverableForm form, DeliverableFile? file, CancellationToken ct)
    {
        if (!await db.Projects.AnyAsync(p => p.ProjectId == projectId, ct))
        {
            throw new NotFoundException("Project", projectId);
        }

        await access.EnsureProjectMemberAsync(projectId, ct);
        var (fileName, contentType) = CheckFile(file);

        // Checked before the upload to fail fast, and again under the lock.
        await EnsureCanSubmitAsync(projectId, form.MilestoneId, ct);

        var deliverable = new Deliverable
        {
            ProjectId = projectId,
            MilestoneId = form.MilestoneId,
            Title = form.Title!.Trim(),
            Type = ParseType(form.Type),
            IsRequired = form.IsRequired!.Value,
            BlobName = NewBlobName(projectId, fileName),
            OriginalFileName = fileName,
            Status = DeliverableStatus.Submitted,
            SubmittedBy = user.UserId,
            SubmittedAt = Now(),
        };

        await StoreThenSaveAsync(deliverable.BlobName, file!, contentType, async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await LockProjectAsync(projectId, ct);
            await EnsureCanSubmitAsync(projectId, form.MilestoneId, ct);

            db.Deliverables.Add(deliverable);
            await db.SaveChangesAsync(ct); // the history needs the id
            history.Record<DeliverableStatus>(
                WorkflowEntityType.Deliverable, deliverable.DeliverableId, null, DeliverableStatus.Submitted);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }, ct);

        return await ReadAsync(deliverable.DeliverableId, ct);
    }

    public async Task<DeliverableResponse> ResubmitAsync(
        int deliverableId, DeliverableForm form, DeliverableFile? file, CancellationToken ct)
    {
        var current = await FindAsync(deliverableId, ct);
        var projectId = current.ProjectId;
        await access.EnsureProjectMemberAsync(projectId, ct);
        var (fileName, contentType) = CheckFile(file);
        await EnsureCanSubmitAsync(projectId, form.MilestoneId, ct);
        EnsureStatus(current, DeliverableStatus.Rejected, "resubmitted");

        var blobName = NewBlobName(projectId, fileName);
        var replaced = string.Empty;
        await StoreThenSaveAsync(blobName, file!, contentType, async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await LockProjectAsync(projectId, ct);
            await EnsureCanSubmitAsync(projectId, form.MilestoneId, ct);
            var deliverable = await db.Deliverables.SingleAsync(d => d.DeliverableId == deliverableId, ct);
            EnsureStatus(deliverable, DeliverableStatus.Rejected, "resubmitted");

            replaced = deliverable.BlobName;
            deliverable.Title = form.Title!.Trim();
            deliverable.Type = ParseType(form.Type);
            deliverable.MilestoneId = form.MilestoneId;
            deliverable.BlobName = blobName;
            deliverable.OriginalFileName = fileName;
            deliverable.SubmittedBy = user.UserId;
            deliverable.SubmittedAt = Now();
            deliverable.RejectReason = null;
            deliverable.VerifiedBy = null;
            deliverable.VerifiedAt = null;
            Move(deliverable, DeliverableStatus.Submitted);

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }, ct);

        await DeleteQuietlyAsync(replaced);
        return await ReadAsync(deliverableId, ct);
    }

    public async Task<DeliverableFileResponse> GetFileLinkAsync(int deliverableId, CancellationToken ct)
    {
        var deliverable = await FindAsync(deliverableId, ct);
        await db.EnsureCanViewProjectAsync(access, user, deliverable.ProjectId, ct);

        var expiresAt = clock.GetUtcNow() + LinkLifetime;
        var link = storage.CreateReadLink(deliverable.BlobName, deliverable.OriginalFileName, expiresAt);
        return new DeliverableFileResponse(link.ToString(), deliverable.OriginalFileName, expiresAt.UtcDateTime);
    }

    public async Task<DeliverableResponse> VerifyAsync(
        int deliverableId, VerifyDeliverableRequest request, CancellationToken ct)
    {
        var projectId = (await FindAsync(deliverableId, ct)).ProjectId;
        if (await access.IsProjectMemberAsync(projectId, ct)) // separation of duties, SRS 4.4
        {
            throw new ForbiddenException($"You are a member of project {projectId} and cannot verify its deliverables.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockProjectAsync(projectId, ct);
        await db.EnsureProjectActiveAsync(projectId, ct);
        var deliverable = await db.Deliverables.SingleAsync(d => d.DeliverableId == deliverableId, ct);
        EnsureStatus(deliverable, DeliverableStatus.Submitted, "verified or rejected");

        EnumText.TryParse<DeliverableStatus>(request.Status, out var outcome);
        var reason = outcome == DeliverableStatus.Rejected ? request.Reason!.Trim() : null;
        Move(deliverable, outcome, reason);
        deliverable.RejectReason = reason;
        deliverable.VerifiedBy = user.UserId;
        deliverable.VerifiedAt = Now();

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await ReadAsync(deliverableId, ct);
    }

    private async Task<Deliverable> FindAsync(int deliverableId, CancellationToken ct) =>
        await db.Deliverables.AsNoTracking().SingleOrDefaultAsync(d => d.DeliverableId == deliverableId, ct)
        ?? throw new NotFoundException("Deliverable", deliverableId);

    /// <summary>BR-10 (3): ACTIVE project; the milestone, when given, belongs to it.</summary>
    private async Task EnsureCanSubmitAsync(int projectId, int? milestoneId, CancellationToken ct)
    {
        await db.EnsureProjectActiveAsync(projectId, ct);
        if (milestoneId is { } id
            && !await db.Milestones.AnyAsync(m => m.MilestoneId == id && m.ProjectId == projectId, ct))
        {
            throw Invalid("MilestoneId", "The milestone is not part of this project.");
        }
    }

    /// <summary>Write lock on the project row until commit: the same lock as the final evaluation (BR-09).</summary>
    private Task LockProjectAsync(int projectId, CancellationToken ct) =>
        db.Projects.Where(p => p.ProjectId == projectId)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.Status, p => p.Status), ct);

    private static (string FileName, string ContentType) CheckFile(DeliverableFile? file)
    {
        if (file is null || file.Length == 0)
        {
            throw Invalid("File", "Send one non-empty file.");
        }

        if (file.Length > MaxFileBytes)
        {
            throw Invalid("File", "The file must not be larger than 20 MB.");
        }

        // A browser or client may send a path; only the name is kept.
        var name = file.FileName[(file.FileName.LastIndexOfAny(['/', '\\']) + 1)..];
        if (name.Length > 260 || !ContentTypes.TryGetValue(Path.GetExtension(name), out var contentType))
        {
            throw Invalid("File", "Send a .pdf, .docx, .zip or .csv file with a name of at most 260 characters.");
        }

        return (name, contentType);
    }

    private static ValidationException Invalid(string field, string message) =>
        new([new ValidationFailure(field, message)]);

    private static DeliverableType ParseType(string? text)
    {
        EnumText.TryParse<DeliverableType>(text, out var type);
        return type;
    }

    /// <summary>Server-generated, so the client's file name never becomes a path.</summary>
    private static string NewBlobName(int projectId, string fileName) =>
        $"projects/{projectId}/{Guid.NewGuid():N}{Path.GetExtension(fileName).ToLowerInvariant()}";

    private async Task StoreThenSaveAsync(
        string blobName, DeliverableFile file, string contentType, Func<Task> save, CancellationToken ct)
    {
        await storage.UploadAsync(blobName, file.Content, contentType, ct);
        try
        {
            await save();
        }
        catch
        {
            await DeleteQuietlyAsync(blobName);
            throw;
        }
    }

    /// <summary>
    /// Cleanup of a file no row points to. A failure leaves an unused file behind, which must not hide the outcome
    /// of the request.
    /// </summary>
    private async Task DeleteQuietlyAsync(string blobName)
    {
        try
        {
            await storage.DeleteAsync(blobName, CancellationToken.None);
        }
#pragma warning disable CA1031 // any storage error is irrelevant to the result of the request
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }

    private static void EnsureStatus(Deliverable deliverable, DeliverableStatus required, string action)
    {
        if (deliverable.Status != required)
        {
            throw new StateTransitionException(
                $"Deliverable {deliverable.DeliverableId} is {EnumText.ToApi(deliverable.Status)}; "
                + $"only a {EnumText.ToApi(required)} deliverable can be {action}.");
        }
    }

    private void Move(Deliverable deliverable, DeliverableStatus to, string? note = null)
    {
        history.Record<DeliverableStatus>(
            WorkflowEntityType.Deliverable, deliverable.DeliverableId, deliverable.Status, to, note);
        deliverable.Status = to;
    }

    private async Task<DeliverableResponse> ReadAsync(int deliverableId, CancellationToken ct) =>
        ToResponse(await Project(db.Deliverables.AsNoTracking().Where(d => d.DeliverableId == deliverableId))
            .SingleAsync(ct));

    private IQueryable<Row> Project(IQueryable<Deliverable> deliverables) => deliverables.Select(d => new Row(
        d,
        d.Milestone!.Code,
        db.Researchers.Where(r => r.UserId == d.SubmittedBy).Select(r => r.FullName).FirstOrDefault()));

    private static DeliverableResponse ToResponse(Row row) => new(
        row.Deliverable.DeliverableId, row.Deliverable.ProjectId, row.Deliverable.MilestoneId, row.MilestoneCode,
        row.Deliverable.Title, EnumText.ToApi(row.Deliverable.Type), row.Deliverable.IsRequired,
        row.Deliverable.OriginalFileName, EnumText.ToApi(row.Deliverable.Status), row.Deliverable.RejectReason,
        row.Deliverable.SubmittedBy, row.SubmittedByName, row.Deliverable.SubmittedAt, row.Deliverable.VerifiedBy,
        row.Deliverable.VerifiedAt);

    private DateTime Now() => clock.GetUtcNow().UtcDateTime;

    private sealed record Row(Deliverable Deliverable, string? MilestoneCode, string? SubmittedByName);
}
