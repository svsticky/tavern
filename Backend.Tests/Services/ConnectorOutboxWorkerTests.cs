using Backend.Database;
using Backend.Interfaces;
using Backend.Models.Domain;
using Backend.Services.ConnectorServices;
using Backend.Services.OutboxWorkers;
using Backend.Utils.DateTime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace Backend.Tests.Services;

public class ConnectorOutboxWorkerTests
{
    private readonly DbContextOptions<PostgresDbContext> _dbOptions;
    private readonly IConnectorGroupSyncProvider _groupSyncProvider;
    private readonly IConnectorUserProvisioningProvider _userProvisioningProvider;
    private readonly IConnectorProviderRegistry _registry;

    public ConnectorOutboxWorkerTests()
    {
        _dbOptions = new DbContextOptionsBuilder<PostgresDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .ConfigureWarnings(x => x.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _groupSyncProvider = Substitute.For<IConnectorGroupSyncProvider>();
        _groupSyncProvider.Type.Returns(ConnectorType.GoogleWorkspace);
        _groupSyncProvider.Capabilities.Returns([ConnectorCapability.GroupSync]);

        _userProvisioningProvider = Substitute.For<IConnectorUserProvisioningProvider>();
        _userProvisioningProvider.Type.Returns(ConnectorType.GoogleWorkspace);
        _userProvisioningProvider.Capabilities.Returns([ConnectorCapability.UserProvisioning]);

        _registry = CreateRegistry(groupSync: true, userProvisioning: false);
    }

    private IConnectorProviderRegistry CreateRegistry(bool groupSync, bool userProvisioning)
    {
        var registry = Substitute.For<IConnectorProviderRegistry>();
        registry.TryGetGroupSyncProvider(ConnectorType.GoogleWorkspace, out Arg.Any<IConnectorGroupSyncProvider?>())
            .Returns(call =>
            {
                call[1] = groupSync ? _groupSyncProvider : null;
                return groupSync;
            });
        registry.TryGetUserProvisioningProvider(ConnectorType.GoogleWorkspace, out Arg.Any<IConnectorUserProvisioningProvider?>())
            .Returns(call =>
            {
                call[1] = userProvisioning ? _userProvisioningProvider : null;
                return userProvisioning;
            });
        return registry;
    }

    private ServiceProvider CreateServiceProvider(PostgresDbContext db, IConnectorProviderRegistry? registry = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddSingleton(registry ?? _registry);
        return services.BuildServiceProvider();
    }

    private static Member CreateMember(string email = "member@example.org") => new()
    {
        Id = Guid.NewGuid(),
        FirstName = "Alice",
        LastName = "Example",
        Email = email,
        StudentNumber = "1234567",
        PhoneNumber = "0612345678",
        Street = "Main",
        HouseNumber = "1",
        PostalCode = "1234AB",
        City = "Utrecht",
        DateOfBirth = DateTimeOffset.UtcNow.AddYears(-20)
    };

    [Fact]
    public async Task EnqueueMemberAddedToGroupTasks_EnqueuesGroupSyncAndProvisionUser_ForEnabledConnectors()
    {
        using var db = new PostgresDbContext(_dbOptions);
        var enabled1 = new Connector { Id = 1, Name = "GWS Primary", Type = ConnectorType.GoogleWorkspace, Enabled = true };
        var enabled2 = new Connector { Id = 2, Name = "GWS Secondary", Type = ConnectorType.GoogleWorkspace, Enabled = true };
        var disabled = new Connector { Id = 3, Name = "GWS Disabled", Type = ConnectorType.GoogleWorkspace, Enabled = false };
        var group = new Group { Id = 10, Name = "Tech", Type = GroupType.Committee };
        var member = CreateMember("primary@example.org");

        db.Connectors.AddRange(enabled1, enabled2, disabled);
        db.Groups.Add(group);
        db.Members.Add(member);
        db.GroupConnectorConnections.AddRange(
            new GroupConnectorConnection { Id = 100, GroupId = 10, ConnectorId = 1, ExternalIdentifier = "tech1@example.org" },
            new GroupConnectorConnection { Id = 101, GroupId = 10, ConnectorId = 2, ExternalIdentifier = "tech2@example.org" },
            new GroupConnectorConnection { Id = 102, GroupId = 10, ConnectorId = 3, ExternalIdentifier = "tech3@example.org" }
        );
        db.MemberConnectorConnections.Add(new MemberConnectorConnection
        {
            MemberId = member.Id,
            ConnectorId = 1,
            ExternalIdentifier = "override1@example.org"
        });
        await db.SaveChangesAsync();

        var worker = new ConnectorOutboxWorker(
            CreateServiceProvider(db, CreateRegistry(groupSync: true, userProvisioning: true)),
            NullLogger<ConnectorOutboxWorker>.Instance);
        worker.EnqueueMemberAddedToGroupTasks(10, member, db);

        var tasks = await db.ConnectorOutboxTasks.OrderBy(t => t.ConnectorId).ThenBy(t => t.TaskType).ToListAsync();
        Assert.Equal(4, tasks.Count);
        Assert.Contains(tasks, t => t.ConnectorId == 1 && t.TaskType == ConnectorOutboxTaskType.AddGroupMember && t.ExternalMemberIdentifier == "override1@example.org");
        Assert.Contains(tasks, t => t.ConnectorId == 1 && t.TaskType == ConnectorOutboxTaskType.ProvisionUser && t.ExternalMemberIdentifier == "override1@example.org");
        Assert.Contains(tasks, t => t.ConnectorId == 2 && t.TaskType == ConnectorOutboxTaskType.AddGroupMember && t.ExternalMemberIdentifier == "primary@example.org");
        Assert.Contains(tasks, t => t.ConnectorId == 2 && t.TaskType == ConnectorOutboxTaskType.ProvisionUser && t.ExternalMemberIdentifier == "primary@example.org");

        // Unconnected group is a no-op
        worker.EnqueueMemberAddedToGroupTasks(999, member, db);
        Assert.Equal(4, await db.ConnectorOutboxTasks.CountAsync());
    }

    [Fact]
    public async Task EnqueueMemberRemovedFromGroupTasks_UserProvisioningConnector_OnlyDeprovisionsWhenNoOtherActiveConnectedGroup()
    {
        using var db = new PostgresDbContext(_dbOptions);
        var currentYear = YearUtils.GetCommitteeYear();

        var connector = new Connector { Id = 1, Name = "Provisioning Connector", Type = ConnectorType.GoogleWorkspace, Enabled = true };
        var group1 = new Group { Id = 10, Name = "Committee A", Type = GroupType.Committee };
        var group2 = new Group { Id = 11, Name = "Committee B", Type = GroupType.Committee };
        var member = CreateMember("member@example.org");

        db.Connectors.Add(connector);
        db.Groups.AddRange(group1, group2);
        db.Members.Add(member);
        db.GroupConnectorConnections.AddRange(
            new GroupConnectorConnection { Id = 100, GroupId = 10, ConnectorId = 1, ExternalIdentifier = "a@example.org" },
            new GroupConnectorConnection { Id = 101, GroupId = 11, ConnectorId = 1, ExternalIdentifier = "b@example.org" }
        );
        var gm1 = new GroupMembership { Id = 1, GroupId = 10, MemberId = member.Id, MembershipYear = currentYear };
        var gm2 = new GroupMembership { Id = 2, GroupId = 11, MemberId = member.Id, MembershipYear = currentYear };
        db.GroupMemberships.AddRange(gm1, gm2);
        await db.SaveChangesAsync();

        var worker = new ConnectorOutboxWorker(
            CreateServiceProvider(db, CreateRegistry(groupSync: true, userProvisioning: true)),
            NullLogger<ConnectorOutboxWorker>.Instance);

        worker.EnqueueMemberRemovedFromGroupTasks(10, member, gm1.Id, db);
        var tasksAfterFirstRemoval = await db.ConnectorOutboxTasks.ToListAsync();
        Assert.Single(tasksAfterFirstRemoval);
        Assert.Equal(ConnectorOutboxTaskType.RemoveGroupMember, tasksAfterFirstRemoval[0].TaskType);

        db.GroupMemberships.Remove(gm1);
        db.ConnectorOutboxTasks.RemoveRange(tasksAfterFirstRemoval);
        await db.SaveChangesAsync();

        worker.EnqueueMemberRemovedFromGroupTasks(11, member, gm2.Id, db);
        var tasksAfterLastRemoval = await db.ConnectorOutboxTasks.ToListAsync();
        Assert.Equal(2, tasksAfterLastRemoval.Count);
        Assert.Contains(tasksAfterLastRemoval, t => t.TaskType == ConnectorOutboxTaskType.RemoveGroupMember);
        Assert.Contains(tasksAfterLastRemoval, t => t.TaskType == ConnectorOutboxTaskType.DeprovisionUser && t.MemberId == member.Id);

        // Unconnected group is a no-op
        worker.EnqueueMemberRemovedFromGroupTasks(999, member, null, db);
        Assert.Equal(2, await db.ConnectorOutboxTasks.CountAsync());
    }

    [Fact]
    public async Task EnqueueMemberIdentifierChangedAndDeletedAndPrimaryEmailChanged_EnqueuesExpectedTasks()
    {
        using var db = new PostgresDbContext(_dbOptions);
        var currentYear = YearUtils.GetCommitteeYear();

        var connector = new Connector { Id = 1, Name = "Hybrid", Type = ConnectorType.GoogleWorkspace, Enabled = true };
        var disabledConnector = new Connector { Id = 2, Name = "Off", Type = ConnectorType.GoogleWorkspace, Enabled = false };
        var group = new Group { Id = 10, Name = "Committee", Type = GroupType.Committee };
        var member = CreateMember("primary@example.org");

        db.Connectors.AddRange(connector, disabledConnector);
        db.Groups.Add(group);
        db.Members.Add(member);
        db.GroupMemberships.Add(new GroupMembership { GroupId = 10, MemberId = member.Id, MembershipYear = currentYear });
        db.GroupConnectorConnections.Add(new GroupConnectorConnection { Id = 100, GroupId = 10, ConnectorId = 1, ExternalIdentifier = "comm@example.org" });
        db.MemberConnectorConnections.Add(new MemberConnectorConnection
        {
            MemberId = member.Id,
            ConnectorId = 1,
            ExternalAccountId = "acct-1"
        });
        await db.SaveChangesAsync();

        var worker = new ConnectorOutboxWorker(
            CreateServiceProvider(db, CreateRegistry(groupSync: true, userProvisioning: true)),
            NullLogger<ConnectorOutboxWorker>.Instance);

        // Identifier changed
        worker.EnqueueMemberIdentifierChangedTasks(member.Id, connector, "primary@example.org", "override@example.org", db);
        worker.EnqueueMemberIdentifierChangedTasks(member.Id, disabledConnector, "primary@example.org", "override@example.org", db);
        worker.EnqueueMemberIdentifierChangedTasks(member.Id, connector, "same@example.org", "SAME@example.org", db);

        var idChangeTasks = await db.ConnectorOutboxTasks.ToListAsync();
        Assert.Equal(2, idChangeTasks.Count);
        Assert.Contains(idChangeTasks, t => t.TaskType == ConnectorOutboxTaskType.MigrateGroupMember && t.ExternalMemberIdentifier == "override@example.org");
        Assert.Contains(idChangeTasks, t => t.TaskType == ConnectorOutboxTaskType.SyncUser && t.OldExternalMemberIdentifier == "primary@example.org");

        // Primary email changed (no override set on connector 1)
        db.ConnectorOutboxTasks.RemoveRange(idChangeTasks);
        await db.SaveChangesAsync();

        worker.EnqueueMemberPrimaryEmailChangedTasks(member.Id, "old@example.org", "new@example.org", db);
        var mailChangeTasks = await db.ConnectorOutboxTasks.ToListAsync();
        Assert.Equal(2, mailChangeTasks.Count);
        Assert.Contains(mailChangeTasks, t => t.TaskType == ConnectorOutboxTaskType.MigrateGroupMember);
        Assert.Contains(mailChangeTasks, t => t.TaskType == ConnectorOutboxTaskType.SyncUser);

        // Member deleted
        db.ConnectorOutboxTasks.RemoveRange(mailChangeTasks);
        await db.SaveChangesAsync();

        worker.EnqueueMemberDeletedTasks(member, db);
        var deleteTasks = await db.ConnectorOutboxTasks.ToListAsync();
        Assert.Equal(2, deleteTasks.Count);
        Assert.Contains(deleteTasks, t => t.TaskType == ConnectorOutboxTaskType.RemoveGroupMember);
        Assert.Contains(deleteTasks, t => t.TaskType == ConnectorOutboxTaskType.DeprovisionUser);
    }

    [Fact]
    public async Task EnqueueReconcileGroupTask_AndAllForGroup_RespectsEnabledFlag()
    {
        using var db = new PostgresDbContext(_dbOptions);
        var enabled = new Connector { Id = 1, Name = "On", Type = ConnectorType.GoogleWorkspace, Enabled = true };
        var disabled = new Connector { Id = 2, Name = "Off", Type = ConnectorType.GoogleWorkspace, Enabled = false };
        var group = new Group { Id = 10, Name = "Board", Type = GroupType.Committee };
        var c1 = new GroupConnectorConnection { Id = 100, GroupId = 10, ConnectorId = 1, ExternalIdentifier = "board1@example.org" };
        var c2 = new GroupConnectorConnection { Id = 101, GroupId = 10, ConnectorId = 2, ExternalIdentifier = "board2@example.org" };
        db.Connectors.AddRange(enabled, disabled);
        db.Groups.Add(group);
        db.GroupConnectorConnections.AddRange(c1, c2);
        await db.SaveChangesAsync();

        var worker = new ConnectorOutboxWorker(CreateServiceProvider(db), NullLogger<ConnectorOutboxWorker>.Instance);
        worker.EnqueueReconcileGroupTask(c1, enabled, db);
        worker.EnqueueReconcileGroupTask(c2, disabled, db);
        Assert.Single(await db.ConnectorOutboxTasks.ToListAsync());

        await worker.EnqueueReconcileAllGroupConnectionsForGroupAsync(10, db);
        Assert.Equal(2, await db.ConnectorOutboxTasks.CountAsync());

        // Group with no connections
        await worker.EnqueueReconcileAllGroupConnectionsForGroupAsync(999, db);
        Assert.Equal(2, await db.ConnectorOutboxTasks.CountAsync());
    }

    [Fact]
    public async Task TryProcessNextTaskAsync_ProcessesRemoveMigrateSyncUserAndReturnsFalseWhenEmpty()
    {
        using var db = new PostgresDbContext(_dbOptions);
        var connector = new Connector { Id = 1, Name = "Hybrid", Type = ConnectorType.GoogleWorkspace, Enabled = true };
        var member = CreateMember("new@example.org");
        db.Connectors.Add(connector);
        db.Members.Add(member);
        db.ConnectorOutboxTasks.AddRange(
            new ConnectorOutboxTask
            {
                ConnectorId = 1,
                TaskType = ConnectorOutboxTaskType.RemoveGroupMember,
                ExternalGroupIdentifier = "g@example.org",
                ExternalMemberIdentifier = "u@example.org"
            },
            new ConnectorOutboxTask
            {
                ConnectorId = 1,
                TaskType = ConnectorOutboxTaskType.MigrateGroupMember,
                ExternalGroupIdentifier = "g@example.org",
                OldExternalMemberIdentifier = "old@example.org",
                ExternalMemberIdentifier = "new@example.org"
            },
            new ConnectorOutboxTask
            {
                ConnectorId = 1,
                TaskType = ConnectorOutboxTaskType.SyncUser,
                MemberId = member.Id,
                OldExternalMemberIdentifier = "old@example.org",
                ExternalMemberIdentifier = "new@example.org"
            }
        );
        await db.SaveChangesAsync();

        var worker = new ConnectorOutboxWorker(
            CreateServiceProvider(db, CreateRegistry(groupSync: true, userProvisioning: true)),
            NullLogger<ConnectorOutboxWorker>.Instance);

        Assert.True(await worker.TryProcessNextTaskAsync(CancellationToken.None));
        Assert.True(await worker.TryProcessNextTaskAsync(CancellationToken.None));
        Assert.True(await worker.TryProcessNextTaskAsync(CancellationToken.None));
        Assert.False(await worker.TryProcessNextTaskAsync(CancellationToken.None));

        await _groupSyncProvider.Received(1).RemoveGroupMemberAsync(Arg.Any<Connector>(), "g@example.org", "u@example.org", Arg.Any<CancellationToken>());
        await _groupSyncProvider.Received(1).RemoveGroupMemberAsync(Arg.Any<Connector>(), "g@example.org", "old@example.org", Arg.Any<CancellationToken>());
        await _groupSyncProvider.Received(1).AddGroupMemberAsync(Arg.Any<Connector>(), "g@example.org", "new@example.org", Arg.Any<CancellationToken>());
        await _userProvisioningProvider.Received(1).SyncUserAsync(
            Arg.Any<Connector>(),
            Arg.Is<ConnectorUserDescriptor>(d => d.MemberId == member.Id && d.ExternalIdentifier == "new@example.org"),
            "old@example.org",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TryProcessNextTaskAsync_SkipsDisabledConnectorTasks_AndProcessesEnabledConnectorTasks()
    {
        using var db = new PostgresDbContext(_dbOptions);
        var disabled = new Connector { Id = 1, Name = "Disabled", Type = ConnectorType.GoogleWorkspace, Enabled = false };
        var enabled = new Connector { Id = 2, Name = "Enabled", Type = ConnectorType.GoogleWorkspace, Enabled = true };
        db.Connectors.AddRange(disabled, enabled);
        db.ConnectorOutboxTasks.AddRange(
            new ConnectorOutboxTask
            {
                ConnectorId = 1,
                TaskType = ConnectorOutboxTaskType.AddGroupMember,
                ExternalGroupIdentifier = "disabled@example.org",
                ExternalMemberIdentifier = "user@example.org",
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-10),
                NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(-10)
            },
            new ConnectorOutboxTask
            {
                ConnectorId = 2,
                TaskType = ConnectorOutboxTaskType.AddGroupMember,
                ExternalGroupIdentifier = "enabled@example.org",
                ExternalMemberIdentifier = "user@example.org",
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-1),
                NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(-1)
            }
        );
        await db.SaveChangesAsync();

        var worker = new ConnectorOutboxWorker(CreateServiceProvider(db), NullLogger<ConnectorOutboxWorker>.Instance);
        var processed = await worker.TryProcessNextTaskAsync(CancellationToken.None);

        Assert.True(processed);
        await _groupSyncProvider.Received(1).AddGroupMemberAsync(
            Arg.Is<Connector>(c => c.Id == 2),
            "enabled@example.org",
            "user@example.org",
            Arg.Any<CancellationToken>());

        var remaining = await db.ConnectorOutboxTasks.ToListAsync();
        Assert.Single(remaining);
        Assert.Equal(1u, remaining[0].ConnectorId);
    }

    [Fact]
    public async Task TryProcessNextTaskAsync_ReconcileGroup_ResolvesPerConnectorOverridesAndFallbackEmail()
    {
        using var db = new PostgresDbContext(_dbOptions);
        var currentYear = YearUtils.GetCommitteeYear();

        var connector = new Connector { Id = 1, Name = "GWS", Type = ConnectorType.GoogleWorkspace, Enabled = true };
        var group = new Group { Id = 10, Name = "Committee", Type = GroupType.Committee };
        var memberWithOverride = CreateMember("a@example.org");
        var memberWithoutOverride = CreateMember("b@example.org");
        var pastMember = CreateMember("past@example.org");

        db.Connectors.Add(connector);
        db.Groups.Add(group);
        db.Members.AddRange(memberWithOverride, memberWithoutOverride, pastMember);
        db.MemberConnectorConnections.Add(new MemberConnectorConnection
        {
            MemberId = memberWithOverride.Id,
            ConnectorId = 1,
            ExternalIdentifier = "a-override@example.org"
        });
        db.GroupMemberships.AddRange(
            new GroupMembership { GroupId = 10, MemberId = memberWithOverride.Id, MembershipYear = currentYear },
            new GroupMembership { GroupId = 10, MemberId = memberWithoutOverride.Id, MembershipYear = currentYear },
            new GroupMembership { GroupId = 10, MemberId = pastMember.Id, MembershipYear = currentYear - 1 }
        );
        db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
        {
            ConnectorId = 1,
            TaskType = ConnectorOutboxTaskType.ReconcileGroup,
            GroupId = 10,
            ExternalGroupIdentifier = "committee@example.org"
        });
        await db.SaveChangesAsync();

        var worker = new ConnectorOutboxWorker(CreateServiceProvider(db), NullLogger<ConnectorOutboxWorker>.Instance);
        Assert.True(await worker.TryProcessNextTaskAsync(CancellationToken.None));

        await _groupSyncProvider.Received(1).ReconcileGroupAsync(
            Arg.Is<Connector>(c => c.Id == 1),
            "committee@example.org",
            Arg.Is<IReadOnlyCollection<string>>(ids =>
                ids.Count == 2 &&
                ids.Contains("a-override@example.org") &&
                ids.Contains("b@example.org")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TryProcessNextTaskAsync_ProvisionAndDeprovisionUser_PersistsUpdatesAndClearsExternalAccountId()
    {
        using var db = new PostgresDbContext(_dbOptions);
        var registry = CreateRegistry(groupSync: false, userProvisioning: true);

        _userProvisioningProvider.ProvisionUserAsync(
            Arg.Any<Connector>(),
            Arg.Any<ConnectorUserDescriptor>(),
            Arg.Any<CancellationToken>())
            .Returns("vw-user-123", "vw-user-456");

        var connector = new Connector { Id = 1, Name = "VW", Type = ConnectorType.GoogleWorkspace, Enabled = true };
        var member = CreateMember("member@example.org");
        db.Connectors.Add(connector);
        db.Members.Add(member);
        db.ConnectorOutboxTasks.AddRange(
            new ConnectorOutboxTask
            {
                ConnectorId = 1,
                TaskType = ConnectorOutboxTaskType.ProvisionUser,
                MemberId = member.Id,
                ExternalMemberIdentifier = member.Email
            },
            new ConnectorOutboxTask
            {
                ConnectorId = 1,
                TaskType = ConnectorOutboxTaskType.ProvisionUser,
                MemberId = member.Id,
                ExternalMemberIdentifier = member.Email
            }
        );
        await db.SaveChangesAsync();

        var worker = new ConnectorOutboxWorker(CreateServiceProvider(db, registry), NullLogger<ConnectorOutboxWorker>.Instance);
        Assert.True(await worker.TryProcessNextTaskAsync(CancellationToken.None));
        Assert.True(await worker.TryProcessNextTaskAsync(CancellationToken.None));

        var conn = await db.MemberConnectorConnections.FirstOrDefaultAsync(mc => mc.MemberId == member.Id && mc.ConnectorId == 1);
        Assert.NotNull(conn);
        Assert.Equal("vw-user-456", conn.ExternalAccountId);

        db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
        {
            ConnectorId = 1,
            TaskType = ConnectorOutboxTaskType.DeprovisionUser,
            MemberId = member.Id,
            ExternalMemberIdentifier = member.Email
        });
        await db.SaveChangesAsync();

        Assert.True(await worker.TryProcessNextTaskAsync(CancellationToken.None));
        var updatedConn = await db.MemberConnectorConnections.FirstOrDefaultAsync(mc => mc.MemberId == member.Id && mc.ConnectorId == 1);
        Assert.NotNull(updatedConn);
        Assert.Null(updatedConn.ExternalAccountId);
    }

    [Fact]
    public async Task TryProcessNextTaskAsync_NonRetriableDiscarded_TransientRescheduledWithBackoff()
    {
        using var db = new PostgresDbContext(_dbOptions);
        var connector = new Connector { Id = 1, Name = "GWS", Type = ConnectorType.GoogleWorkspace, Enabled = true };
        db.Connectors.Add(connector);
        db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
        {
            ConnectorId = 1,
            TaskType = ConnectorOutboxTaskType.AddGroupMember,
            ExternalGroupIdentifier = "bad@example.org",
            ExternalMemberIdentifier = "user@example.org"
        });
        await db.SaveChangesAsync();

        _groupSyncProvider.AddGroupMemberAsync(Arg.Any<Connector>(), "bad@example.org", "user@example.org", Arg.Any<CancellationToken>())
            .ThrowsAsync(new NonRetriableConnectorException("Group not found"));

        var worker = new ConnectorOutboxWorker(CreateServiceProvider(db), NullLogger<ConnectorOutboxWorker>.Instance);
        Assert.True(await worker.TryProcessNextTaskAsync(CancellationToken.None));
        Assert.Empty(await db.ConnectorOutboxTasks.ToListAsync());

        db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
        {
            ConnectorId = 1,
            TaskType = ConnectorOutboxTaskType.AddGroupMember,
            ExternalGroupIdentifier = "flaky@example.org",
            ExternalMemberIdentifier = "user@example.org"
        });
        await db.SaveChangesAsync();

        _groupSyncProvider.AddGroupMemberAsync(Arg.Any<Connector>(), "flaky@example.org", "user@example.org", Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Temporary outage"));

        Assert.True(await worker.TryProcessNextTaskAsync(CancellationToken.None));
        var retried = await db.ConnectorOutboxTasks.SingleAsync();
        Assert.Equal(1, retried.RetryCount);
        Assert.True(retried.NextAttemptAt > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task ReconcileCommitteeGroupsAsync_EnqueuesOnlyEnabledNonBoardConnections_AndHandlesEmpty()
    {
        using var db = new PostgresDbContext(_dbOptions);
        db.Settings.AddRange(
            new Setting { Name = "BoardGroupId", Value = "1" },
            new Setting { Name = "CandidateBoardGroupId", Value = "2" }
        );
        await db.SaveChangesAsync();

        var worker = new ConnectorOutboxWorker(CreateServiceProvider(db), NullLogger<ConnectorOutboxWorker>.Instance);
        await worker.ReconcileCommitteeGroupsAsync();
        Assert.Empty(await db.ConnectorOutboxTasks.ToListAsync());

        var enabled = new Connector { Id = 1, Name = "Enabled", Type = ConnectorType.GoogleWorkspace, Enabled = true };
        var disabled = new Connector { Id = 2, Name = "Disabled", Type = ConnectorType.GoogleWorkspace, Enabled = false };
        db.Connectors.AddRange(enabled, disabled);
        db.Groups.AddRange(
            new Group { Id = 1, Name = "Board", Type = GroupType.Committee },
            new Group { Id = 2, Name = "Candidate Board", Type = GroupType.Committee },
            new Group { Id = 3, Name = "Committee A", Type = GroupType.Committee }
        );
        db.GroupConnectorConnections.AddRange(
            new GroupConnectorConnection { GroupId = 1, ConnectorId = 1, ExternalIdentifier = "board@example.org" },
            new GroupConnectorConnection { GroupId = 2, ConnectorId = 1, ExternalIdentifier = "kb@example.org" },
            new GroupConnectorConnection { GroupId = 3, ConnectorId = 1, ExternalIdentifier = "a@example.org" },
            new GroupConnectorConnection { GroupId = 3, ConnectorId = 2, ExternalIdentifier = "a-disabled@example.org" }
        );
        await db.SaveChangesAsync();

        await worker.ReconcileCommitteeGroupsAsync();

        var tasks = await db.ConnectorOutboxTasks.ToListAsync();
        Assert.Single(tasks);
        Assert.Equal(3u, tasks[0].GroupId);
        Assert.Equal("a@example.org", tasks[0].ExternalGroupIdentifier);
    }

    [Fact]
    public async Task ExecuteAsync_StartsAndStopsCleanlyOnCancellation()
    {
        using var db = new PostgresDbContext(_dbOptions);
        var connector = new Connector { Id = 1, Name = "GWS", Type = ConnectorType.GoogleWorkspace, Enabled = true };
        db.Connectors.Add(connector);
        db.ConnectorOutboxTasks.Add(new ConnectorOutboxTask
        {
            ConnectorId = 1,
            TaskType = ConnectorOutboxTaskType.AddGroupMember,
            ExternalGroupIdentifier = "g@example.org",
            ExternalMemberIdentifier = "u@example.org"
        });
        await db.SaveChangesAsync();

        var worker = new ConnectorOutboxWorker(CreateServiceProvider(db), NullLogger<ConnectorOutboxWorker>.Instance);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        await worker.StartAsync(cts.Token);
        await Task.Delay(100);
        await worker.StopAsync(CancellationToken.None);

        Assert.Empty(await db.ConnectorOutboxTasks.ToListAsync());
    }

    [Theory]
    [InlineData("08-01", "5 0 1 8 *")]
    [InlineData("09-15", "5 0 15 9 *")]
    [InlineData("invalid", "5 0 1 8 *")]
    [InlineData(null, "5 0 1 8 *")]
    public void BuildCommitteeYearSyncCronExpression_ParsesValidAndFallsBack(string? input, string expected)
    {
        Assert.Equal(expected, ConnectorOutboxWorker.BuildCommitteeYearSyncCronExpression(input));
    }
}
