using Backend.Database;
using Backend.Interfaces;
using Backend.Models.Domain;
using Backend.Services.ConnectorServices;
using Backend.Utils.DateTime;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services.OutboxWorkers;

/// <summary>
/// Background worker that processes queued external connector synchronization and user provisioning tasks.
/// Supports multiple concurrent connectors with independent enabled/dry-run states and capability interfaces.
/// </summary>
public class ConnectorOutboxWorker(
    IServiceProvider serviceProvider,
    ILogger<ConnectorOutboxWorker> logger) : BackgroundService
{
    /// <summary>
    /// Hangfire recurring job identifier for reconciling committee connector group connections at the start of a committee year.
    /// </summary>
    public const string CommitteeYearSyncJobId = "annual-committee-connector-sync";

    /// <summary>
    /// Legacy Hangfire recurring job identifier cleaned up during startup.
    /// </summary>
    public const string LegacyCommitteeYearSyncJobId = "annual-committee-directory-sync";

    /// <summary>
    /// Builds the cron expression for the annual committee connector sync job from the configurable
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
    /// Resolves a member's effective external identifier for a specific connector:
    /// uses <see cref="MemberConnectorConnection.ExternalIdentifier"/> when set, otherwise falls back to <see cref="Member.Email"/>.
    /// </summary>
    public static string GetEffectiveMemberIdentifier(Member member, uint connectorId, PostgresDbContext db)
    {
        var overrideIdentifier = db.MemberConnectorConnections
            .Where(mc => mc.MemberId == member.Id && mc.ConnectorId == connectorId)
            .Select(mc => mc.ExternalIdentifier)
            .FirstOrDefault();

        return !string.IsNullOrWhiteSpace(overrideIdentifier) ? overrideIdentifier : member.Email;
    }

    /// <summary>
    /// Enqueues group-add and/or user-provisioning tasks across all enabled connectors linked to <paramref name="groupId"/>.
    /// </summary>
    public virtual void EnqueueMemberAddedToGroupTasks(uint groupId, Member member, PostgresDbContext db)
    {
        var connections = db.GroupConnectorConnections
            .Include(gc => gc.Connector)
            .Where(gc => gc.GroupId == groupId && gc.Connector.Enabled)
            .ToList();

        if (connections.Count == 0)
        {
            return;
        }

        using var scope = serviceProvider.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IConnectorProviderRegistry>();

        bool addedAny = false;
        foreach (var connectorGroup in connections.GroupBy(c => c.ConnectorId))
        {
            var connector = connectorGroup.First().Connector;
            var effectiveIdentifier = GetEffectiveMemberIdentifier(member, connector.Id, db);
            if (string.IsNullOrWhiteSpace(effectiveIdentifier))
            {
                continue;
            }

            if (registry.TryGetUserProvisioningProvider(connector.Type, out _))
            {
                db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
                {
                    ConnectorId = connector.Id,
                    TaskType = ConnectorOutboxTaskType.ProvisionUser,
                    MemberId = member.Id,
                    ExternalMemberIdentifier = effectiveIdentifier,
                    CreatedAt = DateTimeOffset.UtcNow,
                    NextAttemptAt = DateTimeOffset.UtcNow,
                    RetryCount = 0
                });
                addedAny = true;
            }

            if (registry.TryGetGroupSyncProvider(connector.Type, out _))
            {
                foreach (var connection in connectorGroup)
                {
                    db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
                    {
                        ConnectorId = connector.Id,
                        TaskType = ConnectorOutboxTaskType.AddGroupMember,
                        GroupId = groupId,
                        GroupConnectionId = connection.Id,
                        MemberId = member.Id,
                        ExternalGroupIdentifier = connection.ExternalIdentifier,
                        ExternalMemberIdentifier = effectiveIdentifier,
                        CreatedAt = DateTimeOffset.UtcNow,
                        NextAttemptAt = DateTimeOffset.UtcNow,
                        RetryCount = 0
                    });
                    addedAny = true;
                }
            }
        }

        if (addedAny)
        {
            db.SaveChanges();
            logger.LogInformation("Enqueued connector add/provision tasks for member {MemberId} in group {GroupId}.", member.Id, groupId);
        }
    }

    /// <summary>
    /// Enqueues group-removal and (when no other active connected groups remain on a connector) user-deprovisioning tasks
    /// across all enabled connectors linked to <paramref name="groupId"/>.
    /// </summary>
    public virtual void EnqueueMemberRemovedFromGroupTasks(uint groupId, Member member, uint? excludingMembershipId, PostgresDbContext db)
    {
        var connections = db.GroupConnectorConnections
            .Include(gc => gc.Connector)
            .Where(gc => gc.GroupId == groupId && gc.Connector.Enabled)
            .ToList();

        if (connections.Count == 0)
        {
            return;
        }

        using var scope = serviceProvider.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IConnectorProviderRegistry>();

        bool addedAny = false;
        foreach (var connectorGroup in connections.GroupBy(c => c.ConnectorId))
        {
            var connector = connectorGroup.First().Connector;
            var effectiveIdentifier = GetEffectiveMemberIdentifier(member, connector.Id, db);
            if (string.IsNullOrWhiteSpace(effectiveIdentifier))
            {
                continue;
            }

            if (registry.TryGetGroupSyncProvider(connector.Type, out _))
            {
                foreach (var connection in connectorGroup)
                {
                    db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
                    {
                        ConnectorId = connector.Id,
                        TaskType = ConnectorOutboxTaskType.RemoveGroupMember,
                        GroupId = groupId,
                        GroupConnectionId = connection.Id,
                        MemberId = member.Id,
                        ExternalGroupIdentifier = connection.ExternalIdentifier,
                        ExternalMemberIdentifier = effectiveIdentifier,
                        CreatedAt = DateTimeOffset.UtcNow,
                        NextAttemptAt = DateTimeOffset.UtcNow,
                        RetryCount = 0
                    });
                    addedAny = true;
                }
            }

            if (registry.TryGetUserProvisioningProvider(connector.Type, out _) &&
                !HasOtherActiveConnectedGroup(member.Id, connector.Id, excludingMembershipId, db))
            {
                db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
                {
                    ConnectorId = connector.Id,
                    TaskType = ConnectorOutboxTaskType.DeprovisionUser,
                    MemberId = member.Id,
                    ExternalMemberIdentifier = effectiveIdentifier,
                    CreatedAt = DateTimeOffset.UtcNow,
                    NextAttemptAt = DateTimeOffset.UtcNow,
                    RetryCount = 0
                });
                addedAny = true;
            }
        }

        if (addedAny)
        {
            db.SaveChanges();
            logger.LogInformation("Enqueued connector remove/deprovision tasks for member {MemberId} from group {GroupId}.", member.Id, groupId);
        }
    }

    /// <summary>
    /// Enqueues migration and user-sync tasks when a member's primary email address changes,
    /// skipping any connector for which the member has an explicit <see cref="MemberConnectorConnection.ExternalIdentifier"/> override.
    /// </summary>
    public virtual void EnqueueMemberPrimaryEmailChangedTasks(Guid memberId, string oldEmail, string newEmail, PostgresDbContext db)
    {
        if (string.Equals(oldEmail, newEmail, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var memberOverrides = db.MemberConnectorConnections
            .Where(mc => mc.MemberId == memberId)
            .ToDictionary(mc => mc.ConnectorId);

        var activeConnections = GetActiveGroupConnectionsForMember(memberId, db);

        var enabledConnectorsWithProvisionedAccount = db.MemberConnectorConnections
            .Include(mc => mc.Connector)
            .Where(mc => mc.MemberId == memberId && mc.ExternalAccountId != null && mc.Connector.Enabled)
            .Select(mc => mc.Connector)
            .ToList();

        var affectedConnectorIds = activeConnections
            .Select(c => c.ConnectorId)
            .Concat(enabledConnectorsWithProvisionedAccount.Select(c => c.Id))
            .Distinct()
            .ToList();

        if (affectedConnectorIds.Count == 0)
        {
            return;
        }

        using var scope = serviceProvider.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IConnectorProviderRegistry>();

        bool addedAny = false;
        foreach (var connectorId in affectedConnectorIds)
        {
            // Explicit per-connector override insulates this connector from primary email changes.
            if (memberOverrides.TryGetValue(connectorId, out var existingOverride) &&
                !string.IsNullOrWhiteSpace(existingOverride.ExternalIdentifier))
            {
                continue;
            }

            var connectorGroup = activeConnections.Where(c => c.ConnectorId == connectorId).ToList();
            var connector = connectorGroup.FirstOrDefault()?.Connector
                            ?? enabledConnectorsWithProvisionedAccount.First(c => c.Id == connectorId);

            if (registry.TryGetGroupSyncProvider(connector.Type, out _))
            {
                foreach (var connection in connectorGroup)
                {
                    db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
                    {
                        ConnectorId = connector.Id,
                        TaskType = ConnectorOutboxTaskType.MigrateGroupMember,
                        GroupId = connection.GroupId,
                        GroupConnectionId = connection.Id,
                        MemberId = memberId,
                        ExternalGroupIdentifier = connection.ExternalIdentifier,
                        ExternalMemberIdentifier = newEmail,
                        OldExternalMemberIdentifier = oldEmail,
                        CreatedAt = DateTimeOffset.UtcNow,
                        NextAttemptAt = DateTimeOffset.UtcNow,
                        RetryCount = 0
                    });
                    addedAny = true;
                }
            }

            if (registry.TryGetUserProvisioningProvider(connector.Type, out _))
            {
                db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
                {
                    ConnectorId = connector.Id,
                    TaskType = ConnectorOutboxTaskType.SyncUser,
                    MemberId = memberId,
                    ExternalMemberIdentifier = newEmail,
                    OldExternalMemberIdentifier = oldEmail,
                    CreatedAt = DateTimeOffset.UtcNow,
                    NextAttemptAt = DateTimeOffset.UtcNow,
                    RetryCount = 0
                });
                addedAny = true;
            }
        }

        if (addedAny)
        {
            db.SaveChanges();
            logger.LogInformation("Enqueued primary email migration tasks for member {MemberId} from {OldEmail} to {NewEmail}.",
                memberId, oldEmail, newEmail);
        }
    }

    /// <summary>
    /// Enqueues migration and/or user-sync tasks for a single connector when a member's effective external identifier changes
    /// (for example, when a per-connector override is added, updated, or cleared).
    /// </summary>
    public virtual void EnqueueMemberIdentifierChangedTasks(
        Guid memberId,
        Connector connector,
        string oldEffectiveIdentifier,
        string newEffectiveIdentifier,
        PostgresDbContext db)
    {
        if (!connector.Enabled || string.Equals(oldEffectiveIdentifier, newEffectiveIdentifier, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var activeConnections = GetActiveGroupConnectionsForMember(memberId, db)
            .Where(c => c.ConnectorId == connector.Id)
            .ToList();

        bool hasProvisionedAccount = db.MemberConnectorConnections
            .Any(mc => mc.MemberId == memberId && mc.ConnectorId == connector.Id && mc.ExternalAccountId != null);

        if (activeConnections.Count == 0 && !hasProvisionedAccount)
        {
            return;
        }

        using var scope = serviceProvider.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IConnectorProviderRegistry>();

        bool addedAny = false;
        if (registry.TryGetGroupSyncProvider(connector.Type, out _))
        {
            foreach (var connection in activeConnections)
            {
                db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
                {
                    ConnectorId = connector.Id,
                    TaskType = ConnectorOutboxTaskType.MigrateGroupMember,
                    GroupId = connection.GroupId,
                    GroupConnectionId = connection.Id,
                    MemberId = memberId,
                    ExternalGroupIdentifier = connection.ExternalIdentifier,
                    ExternalMemberIdentifier = newEffectiveIdentifier,
                    OldExternalMemberIdentifier = oldEffectiveIdentifier,
                    CreatedAt = DateTimeOffset.UtcNow,
                    NextAttemptAt = DateTimeOffset.UtcNow,
                    RetryCount = 0
                });
                addedAny = true;
            }
        }

        if (registry.TryGetUserProvisioningProvider(connector.Type, out _))
        {
            db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
            {
                ConnectorId = connector.Id,
                TaskType = ConnectorOutboxTaskType.SyncUser,
                MemberId = memberId,
                ExternalMemberIdentifier = newEffectiveIdentifier,
                OldExternalMemberIdentifier = oldEffectiveIdentifier,
                CreatedAt = DateTimeOffset.UtcNow,
                NextAttemptAt = DateTimeOffset.UtcNow,
                RetryCount = 0
            });
            addedAny = true;
        }

        if (addedAny)
        {
            db.SaveChanges();
            logger.LogInformation("Enqueued identifier migration tasks for member {MemberId} on connector {ConnectorId}.", memberId, connector.Id);
        }
    }

    /// <summary>
    /// Enqueues removal and user-deprovisioning tasks across all enabled connectors before a member is soft-deleted and anonymized.
    /// Must be invoked before clearing <see cref="Member.Email"/> or deleting <see cref="MemberConnectorConnection"/> rows.
    /// </summary>
    public virtual void EnqueueMemberDeletedTasks(Member member, PostgresDbContext db)
    {
        var activeConnections = GetActiveGroupConnectionsForMember(member.Id, db);

        var memberConnections = db.MemberConnectorConnections
            .Include(mc => mc.Connector)
            .Where(mc => mc.MemberId == member.Id)
            .ToDictionary(mc => mc.ConnectorId);

        var affectedConnectorIds = activeConnections
            .Select(c => c.ConnectorId)
            .Concat(memberConnections.Values
                .Where(mc => mc.Connector.Enabled && !string.IsNullOrWhiteSpace(mc.ExternalAccountId))
                .Select(mc => mc.ConnectorId))
            .Distinct()
            .ToList();

        if (affectedConnectorIds.Count == 0)
        {
            return;
        }

        using var scope = serviceProvider.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IConnectorProviderRegistry>();

        bool addedAny = false;
        foreach (var connectorId in affectedConnectorIds)
        {
            var connectorGroup = activeConnections.Where(c => c.ConnectorId == connectorId).ToList();
            var connector = connectorGroup.FirstOrDefault()?.Connector
                            ?? memberConnections[connectorId].Connector;

            var effectiveIdentifier = memberConnections.TryGetValue(connectorId, out var mc) &&
                                      !string.IsNullOrWhiteSpace(mc.ExternalIdentifier)
                ? mc.ExternalIdentifier
                : member.Email;

            if (string.IsNullOrWhiteSpace(effectiveIdentifier))
            {
                continue;
            }

            if (registry.TryGetGroupSyncProvider(connector.Type, out _))
            {
                foreach (var connection in connectorGroup)
                {
                    db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
                    {
                        ConnectorId = connector.Id,
                        TaskType = ConnectorOutboxTaskType.RemoveGroupMember,
                        GroupId = connection.GroupId,
                        GroupConnectionId = connection.Id,
                        MemberId = member.Id,
                        ExternalGroupIdentifier = connection.ExternalIdentifier,
                        ExternalMemberIdentifier = effectiveIdentifier,
                        CreatedAt = DateTimeOffset.UtcNow,
                        NextAttemptAt = DateTimeOffset.UtcNow,
                        RetryCount = 0
                    });
                    addedAny = true;
                }
            }

            if (registry.TryGetUserProvisioningProvider(connector.Type, out _))
            {
                db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
                {
                    ConnectorId = connector.Id,
                    TaskType = ConnectorOutboxTaskType.DeprovisionUser,
                    MemberId = member.Id,
                    ExternalMemberIdentifier = effectiveIdentifier,
                    CreatedAt = DateTimeOffset.UtcNow,
                    NextAttemptAt = DateTimeOffset.UtcNow,
                    RetryCount = 0
                });
                addedAny = true;
            }
        }

        if (addedAny)
        {
            db.SaveChanges();
            logger.LogInformation("Enqueued connector deletion cleanup tasks for member {MemberId}.", member.Id);
        }
    }

    /// <summary>
    /// Enqueues a reconciliation task for a single <see cref="GroupConnectorConnection"/> when its connector is enabled.
    /// </summary>
    public virtual void EnqueueReconcileGroupTask(GroupConnectorConnection connection, Connector connector, PostgresDbContext db)
    {
        if (!connector.Enabled)
        {
            logger.LogDebug("Connector {ConnectorName} ({ConnectorId}) is disabled; skipping enqueue of ReconcileGroup for {ExternalIdentifier}.",
                connector.Name, connector.Id, connection.ExternalIdentifier);
            return;
        }

        db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
        {
            ConnectorId = connector.Id,
            TaskType = ConnectorOutboxTaskType.ReconcileGroup,
            GroupId = connection.GroupId,
            GroupConnectionId = connection.Id,
            ExternalGroupIdentifier = connection.ExternalIdentifier,
            CreatedAt = DateTimeOffset.UtcNow,
            NextAttemptAt = DateTimeOffset.UtcNow,
            RetryCount = 0
        });

        db.SaveChanges();
        logger.LogInformation("Enqueued ReconcileGroup task for connector {ConnectorName} ({ConnectorId}) group {GroupId} ({ExternalIdentifier}).",
            connector.Name, connector.Id, connection.GroupId, connection.ExternalIdentifier);
    }

    /// <summary>
    /// Enqueues reconciliation tasks for all enabled group connections attached to <paramref name="groupId"/>.
    /// </summary>
    public virtual async Task EnqueueReconcileAllGroupConnectionsForGroupAsync(uint groupId, PostgresDbContext db, CancellationToken ct = default)
    {
        var connections = await db.GroupConnectorConnections
            .Include(gc => gc.Connector)
            .Where(gc => gc.GroupId == groupId && gc.Connector.Enabled)
            .ToListAsync(ct);

        if (connections.Count == 0)
        {
            return;
        }

        foreach (var connection in connections)
        {
            db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
            {
                ConnectorId = connection.ConnectorId,
                TaskType = ConnectorOutboxTaskType.ReconcileGroup,
                GroupId = connection.GroupId,
                GroupConnectionId = connection.Id,
                ExternalGroupIdentifier = connection.ExternalIdentifier,
                CreatedAt = DateTimeOffset.UtcNow,
                NextAttemptAt = DateTimeOffset.UtcNow,
                RetryCount = 0
            });
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Enqueued ReconcileGroup tasks for {Count} enabled connector connections on group {GroupId}.",
            connections.Count, groupId);
    }

    /// <summary>
    /// Enqueues reconciliation tasks for all enabled committee group connections (all groups other than board and candidate board groups).
    /// Scheduled via Hangfire at the start of each committee year.
    /// </summary>
    public async Task ReconcileCommitteeGroupsAsync()
    {
        using var scope = serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PostgresDbContext>();

        var boardYearGroupIds = YearUtils.GetBoardYearGroupIds(db);

        var committeeConnections = await db.GroupConnectorConnections
            .Include(gc => gc.Connector)
            .Where(gc => gc.Connector.Enabled && !boardYearGroupIds.Contains(gc.GroupId))
            .ToListAsync();

        if (committeeConnections.Count == 0)
        {
            logger.LogInformation("No enabled committee group connections found for annual committee connector reconciliation.");
            return;
        }

        foreach (var connection in committeeConnections)
        {
            db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
            {
                ConnectorId = connection.ConnectorId,
                TaskType = ConnectorOutboxTaskType.ReconcileGroup,
                GroupId = connection.GroupId,
                GroupConnectionId = connection.Id,
                ExternalGroupIdentifier = connection.ExternalIdentifier,
                CreatedAt = DateTimeOffset.UtcNow,
                NextAttemptAt = DateTimeOffset.UtcNow,
                RetryCount = 0
            });
        }

        await db.SaveChangesAsync();
        logger.LogInformation("Enqueued annual committee connector reconciliation for {ConnectionCount} group connections.", committeeConnections.Count);
    }

    private static List<GroupConnectorConnection> GetActiveGroupConnectionsForMember(Guid memberId, PostgresDbContext db)
    {
        uint committeeYear = YearUtils.GetCommitteeYear();
        uint boardYear = YearUtils.GetBoardYear(db);
        var boardYearGroupIds = YearUtils.GetBoardYearGroupIds(db);

        var activeGroupIds = db.GroupMemberships
            .Where(gm => gm.MemberId == memberId)
            .Where(gm => (boardYearGroupIds.Contains(gm.GroupId) && gm.MembershipYear == boardYear) ||
                         (!boardYearGroupIds.Contains(gm.GroupId) && gm.MembershipYear == committeeYear))
            .Select(gm => gm.GroupId)
            .Distinct()
            .ToList();

        if (activeGroupIds.Count == 0)
        {
            return [];
        }

        return db.GroupConnectorConnections
            .Include(gc => gc.Connector)
            .Where(gc => activeGroupIds.Contains(gc.GroupId) && gc.Connector.Enabled)
            .ToList();
    }

    private static bool HasOtherActiveConnectedGroup(Guid memberId, uint connectorId, uint? excludingMembershipId, PostgresDbContext db)
    {
        uint committeeYear = YearUtils.GetCommitteeYear();
        uint boardYear = YearUtils.GetBoardYear(db);
        var boardYearGroupIds = YearUtils.GetBoardYearGroupIds(db);

        var connectedGroupIds = db.GroupConnectorConnections
            .Where(gc => gc.ConnectorId == connectorId)
            .Select(gc => gc.GroupId)
            .Distinct()
            .ToList();

        if (connectedGroupIds.Count == 0)
        {
            return false;
        }

        return db.GroupMemberships
            .Where(gm => gm.MemberId == memberId && connectedGroupIds.Contains(gm.GroupId))
            .Where(gm => excludingMembershipId == null || gm.Id != excludingMembershipId.Value)
            .Any(gm => (boardYearGroupIds.Contains(gm.GroupId) && gm.MembershipYear == boardYear) ||
                       (!boardYearGroupIds.Contains(gm.GroupId) && gm.MembershipYear == committeeYear));
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Connector outbox worker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            using (var scope = serviceProvider.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PostgresDbContext>();
                bool anyEnabled = await db.Connectors.AnyAsync(c => c.Enabled, stoppingToken);

                if (!anyEnabled)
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

        logger.LogInformation("Connector outbox worker stopped.");
    }

    /// <summary>
    /// Attempts to process the next eligible connector outbox task whose connector is enabled.
    /// </summary>
    public async Task<bool> TryProcessNextTaskAsync(CancellationToken ct)
    {
        using var scope = serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PostgresDbContext>();
        var registry = scope.ServiceProvider.GetRequiredService<IConnectorProviderRegistry>();
        var now = DateTimeOffset.UtcNow;

        var task = await db.ConnectorOutboxTasks
            .Include(t => t.Connector)
            .Where(t => t.NextAttemptAt <= now && t.Connector.Enabled)
            .OrderBy(t => t.CreatedAt)
            .ThenBy(t => t.Id)
            .FirstOrDefaultAsync(ct);

        if (task == null)
        {
            return false;
        }

        logger.LogInformation("Processing connector outbox task {TaskType} for connector {ConnectorName} ({ConnectorId}). Retry {RetryCount}.",
            task.TaskType, task.Connector.Name, task.ConnectorId, task.RetryCount);

        try
        {
            await HandleTaskAsync(db, registry, task, ct);
            db.ConnectorOutboxTasks.Remove(task);
            logger.LogInformation("Completed connector outbox task {TaskType} for connector {ConnectorName} ({ConnectorId}).",
                task.TaskType, task.Connector.Name, task.ConnectorId);
        }
        catch (NonRetriableConnectorException ex)
        {
            logger.LogWarning(ex, "Discarding non-retriable connector outbox task {TaskType} for connector {ConnectorName} ({ConnectorId}).",
                task.TaskType, task.Connector.Name, task.ConnectorId);
            db.ConnectorOutboxTasks.Remove(task);
        }
        catch (Exception ex)
        {
            HandleFailure(task, ex);
        }

        await db.SaveChangesAsync(ct);
        return true;
    }

    private static async Task HandleTaskAsync(
        PostgresDbContext db,
        IConnectorProviderRegistry registry,
        ConnectorOutboxTask task,
        CancellationToken ct)
    {
        var connector = task.Connector;

        switch (task.TaskType)
        {
            case ConnectorOutboxTaskType.AddGroupMember:
                if (registry.TryGetGroupSyncProvider(connector.Type, out var addProvider) &&
                    !string.IsNullOrWhiteSpace(task.ExternalGroupIdentifier) &&
                    !string.IsNullOrWhiteSpace(task.ExternalMemberIdentifier))
                {
                    await addProvider!.AddGroupMemberAsync(connector, task.ExternalGroupIdentifier, task.ExternalMemberIdentifier, ct);
                }
                break;

            case ConnectorOutboxTaskType.RemoveGroupMember:
                if (registry.TryGetGroupSyncProvider(connector.Type, out var removeProvider) &&
                    !string.IsNullOrWhiteSpace(task.ExternalGroupIdentifier) &&
                    !string.IsNullOrWhiteSpace(task.ExternalMemberIdentifier))
                {
                    await removeProvider!.RemoveGroupMemberAsync(connector, task.ExternalGroupIdentifier, task.ExternalMemberIdentifier, ct);
                }
                break;

            case ConnectorOutboxTaskType.MigrateGroupMember:
                if (registry.TryGetGroupSyncProvider(connector.Type, out var migrateProvider) &&
                    !string.IsNullOrWhiteSpace(task.ExternalGroupIdentifier))
                {
                    if (!string.IsNullOrWhiteSpace(task.OldExternalMemberIdentifier))
                    {
                        await migrateProvider!.RemoveGroupMemberAsync(connector, task.ExternalGroupIdentifier, task.OldExternalMemberIdentifier, ct);
                    }
                    if (!string.IsNullOrWhiteSpace(task.ExternalMemberIdentifier))
                    {
                        await migrateProvider!.AddGroupMemberAsync(connector, task.ExternalGroupIdentifier, task.ExternalMemberIdentifier, ct);
                    }
                }
                break;

            case ConnectorOutboxTaskType.ReconcileGroup:
                if (registry.TryGetGroupSyncProvider(connector.Type, out var reconcileProvider) &&
                    task.GroupId.HasValue &&
                    !string.IsNullOrWhiteSpace(task.ExternalGroupIdentifier))
                {
                    var group = await db.Groups
                        .Include(g => g.GroupMemberships)
                        .ThenInclude(gm => gm.Member)
                        .FirstOrDefaultAsync(g => g.Id == task.GroupId.Value, ct);

                    if (group != null)
                    {
                        uint currentYear = YearUtils.GetCurrentYearForGroup(db, group.Id);
                        var activeMembers = group.GroupMemberships
                            .Where(gm => gm.MembershipYear == currentYear && !gm.Member.IsDeleted)
                            .Select(gm => gm.Member)
                            .DistinctBy(m => m.Id)
                            .ToList();

                        var activeMemberIds = activeMembers.Select(m => m.Id).ToList();
                        var overrides = await db.MemberConnectorConnections
                            .Where(mc => mc.ConnectorId == connector.Id && activeMemberIds.Contains(mc.MemberId))
                            .ToDictionaryAsync(mc => mc.MemberId, mc => mc.ExternalIdentifier, ct);

                        var expectedIdentifiers = activeMembers
                            .Select(m => overrides.TryGetValue(m.Id, out var ov) && !string.IsNullOrWhiteSpace(ov) ? ov : m.Email)
                            .Where(id => !string.IsNullOrWhiteSpace(id))
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .ToList();

                        await reconcileProvider!.ReconcileGroupAsync(connector, task.ExternalGroupIdentifier, expectedIdentifiers, ct);
                    }
                }
                break;

            case ConnectorOutboxTaskType.ProvisionUser:
                if (registry.TryGetUserProvisioningProvider(connector.Type, out var provisionProvider) &&
                    task.MemberId.HasValue)
                {
                    var descriptor = await BuildUserDescriptorAsync(db, connector.Id, task.MemberId.Value, task.ExternalMemberIdentifier, ct);
                    if (descriptor != null)
                    {
                        var externalAccountId = await provisionProvider!.ProvisionUserAsync(connector, descriptor, ct);
                        if (!string.IsNullOrWhiteSpace(externalAccountId))
                        {
                            await UpsertExternalAccountIdAsync(db, task.MemberId.Value, connector.Id, externalAccountId, ct);
                        }
                    }
                }
                break;

            case ConnectorOutboxTaskType.SyncUser:
                if (registry.TryGetUserProvisioningProvider(connector.Type, out var syncUserProvider) &&
                    task.MemberId.HasValue)
                {
                    var descriptor = await BuildUserDescriptorAsync(db, connector.Id, task.MemberId.Value, task.ExternalMemberIdentifier, ct);
                    if (descriptor != null)
                    {
                        await syncUserProvider!.SyncUserAsync(connector, descriptor, task.OldExternalMemberIdentifier, ct);
                    }
                }
                break;

            case ConnectorOutboxTaskType.DeprovisionUser:
                if (registry.TryGetUserProvisioningProvider(connector.Type, out var deprovisionProvider) &&
                    task.MemberId.HasValue)
                {
                    var descriptor = await BuildUserDescriptorAsync(db, connector.Id, task.MemberId.Value, task.ExternalMemberIdentifier, ct, includeDeleted: true);
                    if (descriptor != null)
                    {
                        await deprovisionProvider!.DeprovisionUserAsync(connector, descriptor, ct);

                        var memberConn = await db.MemberConnectorConnections
                            .FirstOrDefaultAsync(mc => mc.MemberId == task.MemberId.Value && mc.ConnectorId == connector.Id, ct);
                        if (memberConn != null)
                        {
                            memberConn.ExternalAccountId = null;
                            memberConn.UpdatedAt = DateTimeOffset.UtcNow;
                        }
                    }
                }
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(task.TaskType), $"Unknown connector outbox task type {task.TaskType}.");
        }
    }

    private static async Task<ConnectorUserDescriptor?> BuildUserDescriptorAsync(
        PostgresDbContext db,
        uint connectorId,
        Guid memberId,
        string? taskIdentifierOverride,
        CancellationToken ct,
        bool includeDeleted = false)
    {
        var query = includeDeleted ? db.Members.IgnoreQueryFilters() : db.Members;
        var member = await query.FirstOrDefaultAsync(m => m.Id == memberId, ct);
        if (member == null)
        {
            return null;
        }

        var memberConnection = await db.MemberConnectorConnections
            .FirstOrDefaultAsync(mc => mc.MemberId == memberId && mc.ConnectorId == connectorId, ct);

        var effectiveIdentifier = !string.IsNullOrWhiteSpace(taskIdentifierOverride)
            ? taskIdentifierOverride
            : (!string.IsNullOrWhiteSpace(memberConnection?.ExternalIdentifier) ? memberConnection.ExternalIdentifier : member.Email);

        if (string.IsNullOrWhiteSpace(effectiveIdentifier))
        {
            return null;
        }

        var activeGroupIdentifiers = GetActiveGroupConnectionsForMember(memberId, db)
            .Where(c => c.ConnectorId == connectorId)
            .Select(c => c.ExternalIdentifier)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new ConnectorUserDescriptor(
            member.Id,
            effectiveIdentifier,
            memberConnection?.ExternalAccountId,
            member.FirstName,
            member.LastName,
            member.Email,
            activeGroupIdentifiers
        );
    }

    private static async Task UpsertExternalAccountIdAsync(
        PostgresDbContext db,
        Guid memberId,
        uint connectorId,
        string externalAccountId,
        CancellationToken ct)
    {
        var existing = await db.MemberConnectorConnections
            .FirstOrDefaultAsync(mc => mc.MemberId == memberId && mc.ConnectorId == connectorId, ct);

        if (existing != null)
        {
            existing.ExternalAccountId = externalAccountId;
            existing.UpdatedAt = DateTimeOffset.UtcNow;
        }
        else
        {
            db.MemberConnectorConnections.Add(new MemberConnectorConnection
            {
                MemberId = memberId,
                ConnectorId = connectorId,
                ExternalAccountId = externalAccountId,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            });
        }
    }

    private void HandleFailure(ConnectorOutboxTask task, Exception ex)
    {
        logger.LogError(ex, "Connector sync failed for connector {ConnectorId} (Task: {TaskType}, Group: {GroupIdentifier}). Retry count: {Count}",
            task.ConnectorId, task.TaskType, task.ExternalGroupIdentifier, task.RetryCount);

        task.RetryCount++;

        // Exponential backoff in seconds, capped at 1 hour; keep retrying transient failures
        // so outages or expired credentials recover automatically and stay visible to monitoring.
        double extraSeconds = Math.Min(Math.Pow(2, Math.Min(task.RetryCount, 30)), 3600);
        task.NextAttemptAt = DateTimeOffset.UtcNow.AddSeconds(extraSeconds);
        logger.LogWarning("Rescheduled connector task {TaskType} for connector {ConnectorId} at {NextRunUtc}.",
            task.TaskType, task.ConnectorId, task.NextAttemptAt);
    }
}
