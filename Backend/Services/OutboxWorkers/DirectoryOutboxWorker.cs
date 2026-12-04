using Backend.Database;
using Backend.Interfaces;
using Backend.Models.Domain;
using Backend.Services.DirectoryServices;
using Backend.Utils.DateTime;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services.OutboxWorkers;

/// <summary>
/// Background worker that processes queued external directory synchronization tasks.
/// </summary>
public class DirectoryOutboxWorker(
    IServiceProvider serviceProvider,
    ILogger<DirectoryOutboxWorker> logger) : BackgroundService
{
    /// <summary>
    /// Hangfire recurring job identifier for reconciling committee directory groups at the start of a committee year.
    /// </summary>
    public const string CommitteeYearSyncJobId = "annual-committee-directory-sync";

    /// <summary>
    /// Builds the cron expression for the annual committee directory sync job from the configurable
    /// "CommitteeCreationDate" (MM-DD) setting, falling back to 1 August at 00:05 if unset or malformed.
    /// Runs at 00:05 in the association timezone so the committee year has cleanly rolled over.
    /// </summary>
    public static string BuildCommitteeYearSyncCronExpression(string? dateSetting)
    {
        var parts = dateSetting?.Split('-') ?? [];

        if (parts.Length == 2 &&
            int.TryParse(parts[0], out var month) &&
            int.TryParse(parts[1], out var day) &&
            month is >= 1 and <= 12 &&
            day is >= 1 &&
            day <= System.DateTime.DaysInMonth(2024, month))
        {
            return $"5 0 {day} {month} *";
        }

        return "5 0 1 8 *"; // 1 August at 00:05
    }

    /// <summary>
    /// Checks whether directory synchronization is currently enabled in the database settings.
    /// </summary>
    public static bool IsDirectoryEnabled(PostgresDbContext db)
    {
        var enabledValue = db.Settings.FirstOrDefault(s => s.Name == "DirectoryEnabled")?.Value;
        return bool.TryParse(enabledValue, out var enabled) && enabled;
    }

    /// <summary>
    /// Enqueues a task to add a member to an external directory group when directory sync is enabled.
    /// </summary>
    public virtual void EnqueueAddMemberTask(string groupEmail, string memberEmail, PostgresDbContext db)
    {
        if (!IsDirectoryEnabled(db))
        {
            logger.LogDebug("Directory sync is disabled; skipping enqueue of AddMember for {MemberEmail} in {GroupEmail}.", memberEmail, groupEmail);
            return;
        }

        var task = new DirectoryOutboxTask
        {
            TaskType = DirectoryOutboxTaskType.AddMember,
            GroupEmail = groupEmail,
            MemberEmail = memberEmail,
            CreatedAt = DateTimeOffset.UtcNow,
            NextAttemptAt = DateTimeOffset.UtcNow,
            RetryCount = 0
        };

        db.DirectoryOutboxTasks.Add(task);
        db.SaveChanges();
        logger.LogInformation("Enqueued directory AddMember task for {MemberEmail} in {GroupEmail}.", memberEmail, groupEmail);
    }

    /// <summary>
    /// Enqueues a task to remove a member from an external directory group when directory sync is enabled.
    /// </summary>
    public virtual void EnqueueRemoveMemberTask(string groupEmail, string memberEmail, PostgresDbContext db)
    {
        if (!IsDirectoryEnabled(db))
        {
            logger.LogDebug("Directory sync is disabled; skipping enqueue of RemoveMember for {MemberEmail} in {GroupEmail}.", memberEmail, groupEmail);
            return;
        }

        var task = new DirectoryOutboxTask
        {
            TaskType = DirectoryOutboxTaskType.RemoveMember,
            GroupEmail = groupEmail,
            MemberEmail = memberEmail,
            CreatedAt = DateTimeOffset.UtcNow,
            NextAttemptAt = DateTimeOffset.UtcNow,
            RetryCount = 0
        };

        db.DirectoryOutboxTasks.Add(task);
        db.SaveChanges();
        logger.LogInformation("Enqueued directory RemoveMember task for {MemberEmail} in {GroupEmail}.", memberEmail, groupEmail);
    }

    /// <summary>
    /// Enqueues tasks to remove a member from all active groups that have a linked directory group email.
    /// </summary>
    public virtual void EnqueueRemoveMemberFromActiveGroupsTask(Guid memberId, string memberEmail, PostgresDbContext db)
    {
        if (string.IsNullOrWhiteSpace(memberEmail) || !IsDirectoryEnabled(db))
            return;

        foreach (var groupEmail in GetActiveDirectoryGroupEmails(memberId, db))
        {
            EnqueueRemoveMemberTask(groupEmail, memberEmail, db);
        }
    }

    /// <summary>
    /// Enqueues a task to migrate a member's email in an external directory group when directory sync is enabled.
    /// </summary>
    public virtual void EnqueueMigrateMemberEmailTask(string groupEmail, string oldEmail, string newEmail, PostgresDbContext db)
    {
        if (!IsDirectoryEnabled(db))
        {
            logger.LogDebug("Directory sync is disabled; skipping enqueue of MigrateEmail for {GroupEmail}.", groupEmail);
            return;
        }

        var task = new DirectoryOutboxTask
        {
            TaskType = DirectoryOutboxTaskType.MigrateEmail,
            GroupEmail = groupEmail,
            MemberEmail = newEmail,
            OldMemberEmail = oldEmail,
            CreatedAt = DateTimeOffset.UtcNow,
            NextAttemptAt = DateTimeOffset.UtcNow,
            RetryCount = 0
        };

        db.DirectoryOutboxTasks.Add(task);
        db.SaveChanges();
        logger.LogInformation("Enqueued directory MigrateEmail task from {OldEmail} to {NewEmail} in {GroupEmail}.", oldEmail, newEmail, groupEmail);
    }

    /// <summary>
    /// Enqueues tasks to migrate a member's email across all active groups that have a linked directory group email.
    /// </summary>
    public virtual void EnqueueMigrateMemberEmailForActiveGroupsTask(Guid memberId, string oldEmail, string newEmail, PostgresDbContext db)
    {
        if (string.Equals(oldEmail, newEmail, StringComparison.OrdinalIgnoreCase) || !IsDirectoryEnabled(db))
            return;

        foreach (var groupEmail in GetActiveDirectoryGroupEmails(memberId, db))
        {
            EnqueueMigrateMemberEmailTask(groupEmail, oldEmail, newEmail, db);
        }
    }

    /// <summary>
    /// Enqueues a task to reconcile an external directory group against current Tavern members when directory sync is enabled.
    /// </summary>
    public virtual void EnqueueReconcileGroupTask(string groupEmail, PostgresDbContext db)
    {
        if (!IsDirectoryEnabled(db))
        {
            logger.LogDebug("Directory sync is disabled; skipping enqueue of ReconcileGroup for {GroupEmail}.", groupEmail);
            return;
        }

        var task = new DirectoryOutboxTask
        {
            TaskType = DirectoryOutboxTaskType.ReconcileGroup,
            GroupEmail = groupEmail,
            CreatedAt = DateTimeOffset.UtcNow,
            NextAttemptAt = DateTimeOffset.UtcNow,
            RetryCount = 0
        };

        db.DirectoryOutboxTasks.Add(task);
        db.SaveChanges();
        logger.LogInformation("Enqueued directory ReconcileGroup task for {GroupEmail}.", groupEmail);
    }

    /// <summary>
    /// Enqueues reconciliation tasks for all committee groups (all groups other than board and candidate board groups)
    /// that have a linked directory group email. Scheduled via Hangfire at the start of each committee year.
    /// </summary>
    public async Task ReconcileCommitteeGroupsAsync()
    {
        using var scope = serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PostgresDbContext>();

        if (!IsDirectoryEnabled(db))
        {
            logger.LogInformation("Directory sync is disabled; skipping annual committee directory reconciliation.");
            return;
        }

        var boardYearGroupIds = YearUtils.GetBoardYearGroupIds(db);

        var committeeGroupEmails = await db.Groups
            .Where(g => g.DirectoryGroupEmail != null && !boardYearGroupIds.Contains(g.Id))
            .Select(g => g.DirectoryGroupEmail!)
            .ToListAsync();

        var distinctEmails = committeeGroupEmails
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .Select(e => e.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (distinctEmails.Count == 0)
        {
            logger.LogInformation("No linked committee groups found for annual committee directory reconciliation.");
            return;
        }

        foreach (var groupEmail in distinctEmails)
        {
            EnqueueReconcileGroupTask(groupEmail, db);
        }

        logger.LogInformation("Enqueued annual committee directory reconciliation for {GroupCount} committee groups.", distinctEmails.Count);
    }

    private static List<string> GetActiveDirectoryGroupEmails(Guid memberId, PostgresDbContext db)
    {
        uint committeeYear = YearUtils.GetCommitteeYear();
        uint boardYear = YearUtils.GetBoardYear(db);
        var boardYearGroupIds = YearUtils.GetBoardYearGroupIds(db);

        return db.GroupMemberships
            .Where(gm => gm.MemberId == memberId && gm.Group.DirectoryGroupEmail != null)
            .Where(gm => (boardYearGroupIds.Contains(gm.GroupId) && gm.MembershipYear == boardYear) ||
                         (!boardYearGroupIds.Contains(gm.GroupId) && gm.MembershipYear == committeeYear))
            .Select(gm => gm.Group.DirectoryGroupEmail!)
            .Distinct()
            .ToList();
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Directory outbox worker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            using (var scope = serviceProvider.CreateScope())
            {
                var options = scope.ServiceProvider.GetRequiredService<IDirectoryOptionsProvider>().GetOptions();

                if (!options.Enabled)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                    continue;
                }
            }

            bool processed = await TryProcessNextTaskAsync(stoppingToken);

            if (!processed)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            }
        }

        logger.LogInformation("Directory outbox worker stopped.");
    }

    /// <summary>
    /// Attempts to process the next eligible directory outbox task.
    /// </summary>
    public async Task<bool> TryProcessNextTaskAsync(CancellationToken ct)
    {
        using var scope = serviceProvider.CreateScope();
        var options = scope.ServiceProvider.GetRequiredService<IDirectoryOptionsProvider>().GetOptions();

        if (!options.Enabled)
        {
            return false;
        }

        var db = scope.ServiceProvider.GetRequiredService<PostgresDbContext>();
        var now = DateTimeOffset.UtcNow;

        var task = await db.DirectoryOutboxTasks
            .Where(t => t.NextAttemptAt <= now)
            .OrderBy(t => t.CreatedAt)
            .ThenBy(t => t.Id)
            .FirstOrDefaultAsync(ct);

        if (task == null) return false;

        logger.LogInformation("Processing directory outbox task {TaskType} for {GroupEmail}. Retry {RetryCount}.",
            task.TaskType, task.GroupEmail, task.RetryCount);

        var syncService = scope.ServiceProvider.GetRequiredService<IDirectoryGroupSyncService>();

        try
        {
            await HandleTaskAsync(db, syncService, task, ct);
            db.DirectoryOutboxTasks.Remove(task);
            logger.LogInformation("Completed directory outbox task {TaskType} for {GroupEmail}.", task.TaskType, task.GroupEmail);
        }
        catch (NonRetriableDirectoryException ex)
        {
            logger.LogWarning(ex, "Discarding non-retriable directory outbox task {TaskType} for {GroupEmail}.",
                task.TaskType, task.GroupEmail);
            db.DirectoryOutboxTasks.Remove(task);
        }
        catch (Exception ex)
        {
            HandleFailure(task, ex);
        }

        await db.SaveChangesAsync(ct);
        return true;
    }

    private static async Task HandleTaskAsync(PostgresDbContext db, IDirectoryGroupSyncService syncService, DirectoryOutboxTask task, CancellationToken ct)
    {
        switch (task.TaskType)
        {
            case DirectoryOutboxTaskType.AddMember:
                if (!string.IsNullOrWhiteSpace(task.MemberEmail))
                {
                    await syncService.AddMemberAsync(task.GroupEmail, task.MemberEmail, ct);
                }
                break;

            case DirectoryOutboxTaskType.RemoveMember:
                if (!string.IsNullOrWhiteSpace(task.MemberEmail))
                {
                    await syncService.RemoveMemberAsync(task.GroupEmail, task.MemberEmail, ct);
                }
                break;

            case DirectoryOutboxTaskType.MigrateEmail:
                if (!string.IsNullOrWhiteSpace(task.OldMemberEmail))
                {
                    await syncService.RemoveMemberAsync(task.GroupEmail, task.OldMemberEmail, ct);
                }
                if (!string.IsNullOrWhiteSpace(task.MemberEmail))
                {
                    await syncService.AddMemberAsync(task.GroupEmail, task.MemberEmail, ct);
                }
                break;

            case DirectoryOutboxTaskType.ReconcileGroup:
                var normalizedGroupEmail = task.GroupEmail.Trim().ToLowerInvariant();
                var group = await db.Groups
                    .Include(g => g.GroupMemberships)
                    .ThenInclude(gm => gm.Member)
                    .FirstOrDefaultAsync(g => g.DirectoryGroupEmail != null && g.DirectoryGroupEmail.ToLower() == normalizedGroupEmail, ct);

                if (group != null)
                {
                    uint currentYear = YearUtils.GetCurrentYearForGroup(db, group.Id);
                    var activeEmails = group.GroupMemberships
                        .Where(gm => gm.MembershipYear == currentYear && !gm.Member.IsDeleted)
                        .Select(gm => gm.Member.GetDirectoryEmail())
                        .Where(email => !string.IsNullOrWhiteSpace(email))
                        .Distinct()
                        .ToList();

                    await syncService.ReconcileGroupAsync(task.GroupEmail, activeEmails, ct);
                }
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(task.TaskType), $"Unknown directory outbox task type {task.TaskType}.");
        }
    }

    private void HandleFailure(DirectoryOutboxTask task, Exception ex)
    {
        logger.LogError(ex, "Directory sync failed for {GroupEmail} (Task: {TaskType}). Retry count: {Count}",
            task.GroupEmail, task.TaskType, task.RetryCount);

        task.RetryCount++;

        // Exponential backoff in seconds, capped at 1 hour; keep retrying transient failures
        // so outages or expired credentials recover automatically and stay visible to monitoring.
        double extraSeconds = Math.Min(Math.Pow(2, Math.Min(task.RetryCount, 30)), 3600);
        task.NextAttemptAt = DateTimeOffset.UtcNow.AddSeconds(extraSeconds);
        logger.LogWarning("Rescheduled directory task {TaskType} for {GroupEmail} at {NextRunUtc}.",
            task.TaskType, task.GroupEmail, task.NextAttemptAt);
    }
}
