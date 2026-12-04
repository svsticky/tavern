using Backend.Database;
using Backend.Interfaces;
using Backend.Models.Domain;
using Backend.Services.DirectoryServices;
using Backend.Services.OutboxWorkers;
using Backend.Utils.DateTime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace Backend.Tests.Services;

public class DirectoryOutboxWorkerTests
{
    private readonly DbContextOptions<PostgresDbContext> _dbOptions;
    private readonly IDirectoryGroupSyncService _syncService;
    private readonly ILogger<DirectoryOutboxWorker> _logger;

    public DirectoryOutboxWorkerTests()
    {
        _dbOptions = new DbContextOptionsBuilder<PostgresDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .ConfigureWarnings(x => x.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _syncService = Substitute.For<IDirectoryGroupSyncService>();
        _logger = NullLogger<DirectoryOutboxWorker>.Instance;
    }

    private ServiceProvider CreateServiceProvider(PostgresDbContext db, bool enabled = true)
    {
        var optionsProvider = Substitute.For<IDirectoryOptionsProvider>();
        optionsProvider.GetOptions().Returns(new DirectoryOptions { Enabled = enabled });

        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddSingleton(_syncService);
        services.AddSingleton(optionsProvider);
        return services.BuildServiceProvider();
    }

    private static void EnableDirectory(PostgresDbContext db)
    {
        db.Settings.Add(new Setting { Name = "DirectoryEnabled", Value = "true" });
        db.SaveChanges();
    }

    [Fact]
    public async Task EnqueueAddMemberTask_SavesTaskToDatabase_WhenEnabled()
    {
        using var db = new PostgresDbContext(_dbOptions);
        EnableDirectory(db);
        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        worker.EnqueueAddMemberTask("test-committee@example.org", "member@example.org", db);

        var tasks = await db.DirectoryOutboxTasks.ToListAsync();
        Assert.Single(tasks);
        Assert.Equal(DirectoryOutboxTaskType.AddMember, tasks[0].TaskType);
        Assert.Equal("test-committee@example.org", tasks[0].GroupEmail);
        Assert.Equal("member@example.org", tasks[0].MemberEmail);
        Assert.Equal(0, tasks[0].RetryCount);
    }

    [Fact]
    public async Task EnqueueTasks_DoNotSave_WhenDirectoryDisabled()
    {
        using var db = new PostgresDbContext(_dbOptions);
        var provider = CreateServiceProvider(db, enabled: false);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        worker.EnqueueAddMemberTask("group@example.org", "member@example.org", db);
        worker.EnqueueRemoveMemberTask("group@example.org", "member@example.org", db);
        worker.EnqueueMigrateMemberEmailTask("group@example.org", "old@example.org", "new@example.org", db);
        worker.EnqueueReconcileGroupTask("group@example.org", db);

        Assert.Empty(await db.DirectoryOutboxTasks.ToListAsync());
    }

    [Fact]
    public async Task EnqueueRemoveMemberTask_SavesTaskToDatabase_WhenEnabled()
    {
        using var db = new PostgresDbContext(_dbOptions);
        EnableDirectory(db);
        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        worker.EnqueueRemoveMemberTask("test-committee@example.org", "member@example.org", db);

        var tasks = await db.DirectoryOutboxTasks.ToListAsync();
        Assert.Single(tasks);
        Assert.Equal(DirectoryOutboxTaskType.RemoveMember, tasks[0].TaskType);
        Assert.Equal("test-committee@example.org", tasks[0].GroupEmail);
        Assert.Equal("member@example.org", tasks[0].MemberEmail);
    }

    [Fact]
    public async Task EnqueueRemoveMemberFromActiveGroupsTask_EnqueuesOnlyForActiveLinkedGroups()
    {
        using var db = new PostgresDbContext(_dbOptions);
        EnableDirectory(db);
        uint currentYear = YearUtils.GetCommitteeYear();
        var memberId = Guid.NewGuid();

        var activeGroup = new Group { Id = 1, Name = "Active", Type = GroupType.Committee, DirectoryGroupEmail = "active@example.org" };
        var pastGroup = new Group { Id = 2, Name = "Past", Type = GroupType.Committee, DirectoryGroupEmail = "past@example.org" };
        var unlinkedGroup = new Group { Id = 3, Name = "Unlinked", Type = GroupType.Committee, DirectoryGroupEmail = null };
        db.Groups.AddRange(activeGroup, pastGroup, unlinkedGroup);
        db.GroupMemberships.AddRange(
            new GroupMembership { GroupId = 1, MemberId = memberId, MembershipYear = currentYear },
            new GroupMembership { GroupId = 2, MemberId = memberId, MembershipYear = currentYear - 1 },
            new GroupMembership { GroupId = 3, MemberId = memberId, MembershipYear = currentYear }
        );
        await db.SaveChangesAsync();

        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        worker.EnqueueRemoveMemberFromActiveGroupsTask(memberId, "member@example.org", db);

        var tasks = await db.DirectoryOutboxTasks.ToListAsync();
        Assert.Single(tasks);
        Assert.Equal(DirectoryOutboxTaskType.RemoveMember, tasks[0].TaskType);
        Assert.Equal("active@example.org", tasks[0].GroupEmail);
        Assert.Equal("member@example.org", tasks[0].MemberEmail);
    }

    [Fact]
    public async Task EnqueueRemoveMemberFromActiveGroupsTask_UsesBoardYearForBoardAndCandidateBoardGroups()
    {
        using var db = new PostgresDbContext(_dbOptions);
        EnableDirectory(db);
        uint committeeYear = YearUtils.GetCommitteeYear();
        uint boardYear = committeeYear - 1;
        var memberId = Guid.NewGuid();

        db.Settings.AddRange(
            new Setting { Name = "BoardGroupId", Value = "1" },
            new Setting { Name = "CandidateBoardGroupId", Value = "2" }
        );

        var boardGroup = new Group { Id = 1, Name = "Board", Type = GroupType.Committee, DirectoryGroupEmail = "board@example.org" };
        var candidateBoardGroup = new Group { Id = 2, Name = "Candidate Board", Type = GroupType.Committee, DirectoryGroupEmail = "kb@example.org" };
        var committeeGroup = new Group { Id = 3, Name = "Committee", Type = GroupType.Committee, DirectoryGroupEmail = "committee@example.org" };
        db.Groups.AddRange(boardGroup, candidateBoardGroup, committeeGroup);
        db.GroupMemberships.AddRange(
            new GroupMembership { GroupId = 1, MemberId = memberId, MembershipYear = boardYear },
            new GroupMembership { GroupId = 2, MemberId = memberId, MembershipYear = boardYear },
            new GroupMembership { GroupId = 3, MemberId = memberId, MembershipYear = boardYear }
        );
        await db.SaveChangesAsync();

        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        worker.EnqueueRemoveMemberFromActiveGroupsTask(memberId, "member@example.org", db);

        var tasks = await db.DirectoryOutboxTasks.ToListAsync();
        Assert.Equal(2, tasks.Count);
        Assert.Contains(tasks, t => t.GroupEmail == "board@example.org" && t.TaskType == DirectoryOutboxTaskType.RemoveMember);
        Assert.Contains(tasks, t => t.GroupEmail == "kb@example.org" && t.TaskType == DirectoryOutboxTaskType.RemoveMember);
    }

    [Fact]
    public async Task EnqueueMigrateMemberEmailTask_SavesTaskToDatabase_WhenEnabled()
    {
        using var db = new PostgresDbContext(_dbOptions);
        EnableDirectory(db);
        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        worker.EnqueueMigrateMemberEmailTask("test-committee@example.org", "old@example.org", "new@example.org", db);

        var tasks = await db.DirectoryOutboxTasks.ToListAsync();
        Assert.Single(tasks);
        Assert.Equal(DirectoryOutboxTaskType.MigrateEmail, tasks[0].TaskType);
        Assert.Equal("test-committee@example.org", tasks[0].GroupEmail);
        Assert.Equal("old@example.org", tasks[0].OldMemberEmail);
        Assert.Equal("new@example.org", tasks[0].MemberEmail);
    }

    [Fact]
    public async Task EnqueueReconcileGroupTask_SavesTaskToDatabase_WhenEnabled()
    {
        using var db = new PostgresDbContext(_dbOptions);
        EnableDirectory(db);
        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        worker.EnqueueReconcileGroupTask("test-committee@example.org", db);

        var tasks = await db.DirectoryOutboxTasks.ToListAsync();
        Assert.Single(tasks);
        Assert.Equal(DirectoryOutboxTaskType.ReconcileGroup, tasks[0].TaskType);
        Assert.Equal("test-committee@example.org", tasks[0].GroupEmail);
    }

    [Fact]
    public async Task TryProcessNextTaskAsync_ReturnsFalse_WhenNoTasks()
    {
        using var db = new PostgresDbContext(_dbOptions);
        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        var processed = await worker.TryProcessNextTaskAsync(CancellationToken.None);

        Assert.False(processed);
    }

    [Fact]
    public async Task TryProcessNextTaskAsync_ReturnsFalse_WhenNextAttemptInFuture()
    {
        using var db = new PostgresDbContext(_dbOptions);
        db.DirectoryOutboxTasks.Add(new DirectoryOutboxTask
        {
            TaskType = DirectoryOutboxTaskType.AddMember,
            GroupEmail = "group@example.org",
            MemberEmail = "user@example.org",
            NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(10)
        });
        await db.SaveChangesAsync();

        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        var processed = await worker.TryProcessNextTaskAsync(CancellationToken.None);

        Assert.False(processed);
        Assert.Single(await db.DirectoryOutboxTasks.ToListAsync());
    }

    [Fact]
    public async Task TryProcessNextTaskAsync_DoesNotBlockOnBackedOffOlderTask()
    {
        using var db = new PostgresDbContext(_dbOptions);
        db.DirectoryOutboxTasks.AddRange(
            new DirectoryOutboxTask
            {
                TaskType = DirectoryOutboxTaskType.AddMember,
                GroupEmail = "broken@example.org",
                MemberEmail = "user1@example.org",
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-10),
                NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(30),
                RetryCount = 3
            },
            new DirectoryOutboxTask
            {
                TaskType = DirectoryOutboxTaskType.AddMember,
                GroupEmail = "healthy@example.org",
                MemberEmail = "user2@example.org",
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-1),
                NextAttemptAt = DateTimeOffset.UtcNow.AddSeconds(-1),
                RetryCount = 0
            });
        await db.SaveChangesAsync();

        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        var processed = await worker.TryProcessNextTaskAsync(CancellationToken.None);

        Assert.True(processed);
        await _syncService.Received(1).AddMemberAsync("healthy@example.org", "user2@example.org", Arg.Any<CancellationToken>());
        var remaining = await db.DirectoryOutboxTasks.SingleAsync();
        Assert.Equal("broken@example.org", remaining.GroupEmail);
    }

    [Fact]
    public async Task TryProcessNextTaskAsync_ProcessesAddMemberSuccessfully()
    {
        using var db = new PostgresDbContext(_dbOptions);
        db.DirectoryOutboxTasks.Add(new DirectoryOutboxTask
        {
            TaskType = DirectoryOutboxTaskType.AddMember,
            GroupEmail = "group@example.org",
            MemberEmail = "user@example.org"
        });
        await db.SaveChangesAsync();

        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        var processed = await worker.TryProcessNextTaskAsync(CancellationToken.None);

        Assert.True(processed);
        await _syncService.Received(1).AddMemberAsync("group@example.org", "user@example.org", Arg.Any<CancellationToken>());
        Assert.Empty(await db.DirectoryOutboxTasks.ToListAsync());
    }

    [Fact]
    public async Task TryProcessNextTaskAsync_ProcessesRemoveMemberSuccessfully()
    {
        using var db = new PostgresDbContext(_dbOptions);
        db.DirectoryOutboxTasks.Add(new DirectoryOutboxTask
        {
            TaskType = DirectoryOutboxTaskType.RemoveMember,
            GroupEmail = "group@example.org",
            MemberEmail = "user@example.org"
        });
        await db.SaveChangesAsync();

        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        var processed = await worker.TryProcessNextTaskAsync(CancellationToken.None);

        Assert.True(processed);
        await _syncService.Received(1).RemoveMemberAsync("group@example.org", "user@example.org", Arg.Any<CancellationToken>());
        Assert.Empty(await db.DirectoryOutboxTasks.ToListAsync());
    }

    [Fact]
    public async Task TryProcessNextTaskAsync_ProcessesMigrateEmailSuccessfully()
    {
        using var db = new PostgresDbContext(_dbOptions);
        db.DirectoryOutboxTasks.Add(new DirectoryOutboxTask
        {
            TaskType = DirectoryOutboxTaskType.MigrateEmail,
            GroupEmail = "group@example.org",
            OldMemberEmail = "old@example.org",
            MemberEmail = "new@example.org"
        });
        await db.SaveChangesAsync();

        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        var processed = await worker.TryProcessNextTaskAsync(CancellationToken.None);

        Assert.True(processed);
        await _syncService.Received(1).RemoveMemberAsync("group@example.org", "old@example.org", Arg.Any<CancellationToken>());
        await _syncService.Received(1).AddMemberAsync("group@example.org", "new@example.org", Arg.Any<CancellationToken>());
        Assert.Empty(await db.DirectoryOutboxTasks.ToListAsync());
    }

    [Fact]
    public async Task TryProcessNextTaskAsync_ReconcileGroup_UsesDirectoryEmailOverride_WhenSet()
    {
        using var db = new PostgresDbContext(_dbOptions);
        uint groupId = 600;
        uint currentCommitteeYear = YearUtils.GetCommitteeYear();

        var memberWithOverride = new Member
        {
            Id = Guid.NewGuid(),
            FirstName = "Override",
            LastName = "User",
            Email = "koala@example.com",
            DirectoryEmailOverride = "override@example.org",
            StudentNumber = "s6001",
            PhoneNumber = "0612345678",
            Street = "Street",
            HouseNumber = "1",
            PostalCode = "1234AB",
            City = "City"
        };
        db.Members.Add(memberWithOverride);

        var group = new Group
        {
            Id = groupId,
            Name = "Active Committee 2",
            Type = GroupType.Committee,
            DirectoryGroupEmail = "active2-committee@example.org",
            GroupMemberships =
            [
                new GroupMembership
                {
                    GroupId = groupId,
                    MemberId = memberWithOverride.Id,
                    Member = memberWithOverride,
                    MembershipYear = currentCommitteeYear
                }
            ]
        };
        db.Groups.Add(group);

        db.DirectoryOutboxTasks.Add(new DirectoryOutboxTask
        {
            TaskType = DirectoryOutboxTaskType.ReconcileGroup,
            GroupEmail = "active2-committee@example.org"
        });
        await db.SaveChangesAsync();

        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        var processed = await worker.TryProcessNextTaskAsync(CancellationToken.None);

        Assert.True(processed);
        await _syncService.Received(1).ReconcileGroupAsync(
            "active2-committee@example.org",
            Arg.Is<IReadOnlyCollection<string>>(emails => emails.Count == 1 && emails.Contains("override@example.org") && !emails.Contains("koala@example.com")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TryProcessNextTaskAsync_DiscardsTask_OnNonRetriableException()
    {
        using var db = new PostgresDbContext(_dbOptions);
        db.DirectoryOutboxTasks.Add(new DirectoryOutboxTask
        {
            TaskType = DirectoryOutboxTaskType.AddMember,
            GroupEmail = "nonexistent@example.org",
            MemberEmail = "user@example.org"
        });
        await db.SaveChangesAsync();

        _syncService.When(s => s.AddMemberAsync("nonexistent@example.org", "user@example.org", Arg.Any<CancellationToken>()))
            .Do(_ => throw new NonRetriableDirectoryException("Group not found"));

        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        var processed = await worker.TryProcessNextTaskAsync(CancellationToken.None);

        Assert.True(processed);
        Assert.Empty(await db.DirectoryOutboxTasks.ToListAsync());
    }

    [Fact]
    public async Task TryProcessNextTaskAsync_IncrementsRetryAndBackoff_OnFailure()
    {
        using var db = new PostgresDbContext(_dbOptions);
        db.DirectoryOutboxTasks.Add(new DirectoryOutboxTask
        {
            TaskType = DirectoryOutboxTaskType.AddMember,
            GroupEmail = "group@example.org",
            MemberEmail = "user@example.org",
            RetryCount = 0
        });
        await db.SaveChangesAsync();

        _syncService.When(s => s.AddMemberAsync("group@example.org", "user@example.org", Arg.Any<CancellationToken>()))
            .Do(_ => throw new HttpRequestException("Network failure"));

        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        var processed = await worker.TryProcessNextTaskAsync(CancellationToken.None);

        Assert.True(processed);
        var task = await db.DirectoryOutboxTasks.SingleAsync();
        Assert.Equal(1, task.RetryCount);
        Assert.True(task.NextAttemptAt > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task TryProcessNextTaskAsync_ContinuesRetryingWithOneHourCap_WhenRetryCountIsHigh()
    {
        using var db = new PostgresDbContext(_dbOptions);
        db.DirectoryOutboxTasks.Add(new DirectoryOutboxTask
        {
            TaskType = DirectoryOutboxTaskType.AddMember,
            GroupEmail = "group@example.org",
            MemberEmail = "user@example.org",
            RetryCount = 20
        });
        await db.SaveChangesAsync();

        _syncService.When(s => s.AddMemberAsync("group@example.org", "user@example.org", Arg.Any<CancellationToken>()))
            .Do(_ => throw new HttpRequestException("Persistent failure"));

        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        var before = DateTimeOffset.UtcNow;
        var processed = await worker.TryProcessNextTaskAsync(CancellationToken.None);

        Assert.True(processed);
        var tasks = await db.DirectoryOutboxTasks.ToListAsync();
        Assert.Single(tasks);
        Assert.Equal(21, tasks[0].RetryCount);
        Assert.InRange(tasks[0].NextAttemptAt, before.AddSeconds(3595), DateTimeOffset.UtcNow.AddSeconds(3605));
    }

    [Fact]
    public async Task ReconcileCommitteeGroupsAsync_EnqueuesOnlyLinkedCommitteeGroups()
    {
        using var db = new PostgresDbContext(_dbOptions);
        EnableDirectory(db);
        db.Settings.AddRange(
            new Setting { Name = "BoardGroupId", Value = "1" },
            new Setting { Name = "CandidateBoardGroupId", Value = "2" }
        );
        db.Groups.AddRange(
            new Group { Id = 1, Name = "Board", Type = GroupType.Committee, DirectoryGroupEmail = "board@example.org" },
            new Group { Id = 2, Name = "Candidate Board", Type = GroupType.Committee, DirectoryGroupEmail = "kb@example.org" },
            new Group { Id = 3, Name = "Activities Committee", Type = GroupType.Committee, DirectoryGroupEmail = "actie@example.org" },
            new Group { Id = 4, Name = "IT Committee", Type = GroupType.Committee, DirectoryGroupEmail = "it@example.org" },
            new Group { Id = 5, Name = "Unlinked Committee", Type = GroupType.Committee, DirectoryGroupEmail = null }
        );
        await db.SaveChangesAsync();

        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        await worker.ReconcileCommitteeGroupsAsync();

        var tasks = await db.DirectoryOutboxTasks.ToListAsync();
        Assert.Equal(2, tasks.Count);
        Assert.All(tasks, t => Assert.Equal(DirectoryOutboxTaskType.ReconcileGroup, t.TaskType));
        Assert.Contains(tasks, t => t.GroupEmail == "actie@example.org");
        Assert.Contains(tasks, t => t.GroupEmail == "it@example.org");
        Assert.DoesNotContain(tasks, t => t.GroupEmail == "board@example.org");
        Assert.DoesNotContain(tasks, t => t.GroupEmail == "kb@example.org");
    }

    [Fact]
    public async Task ReconcileCommitteeGroupsAsync_SkipsWhenDirectoryDisabled()
    {
        using var db = new PostgresDbContext(_dbOptions);
        db.Groups.Add(new Group { Id = 3, Name = "Activities Committee", Type = GroupType.Committee, DirectoryGroupEmail = "actie@example.org" });
        await db.SaveChangesAsync();

        var provider = CreateServiceProvider(db, enabled: false);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        await worker.ReconcileCommitteeGroupsAsync();

        Assert.Empty(await db.DirectoryOutboxTasks.ToListAsync());
    }

    [Theory]
    [InlineData("08-01", "5 0 1 8 *")]
    [InlineData("09-15", "5 0 15 9 *")]
    [InlineData("02-29", "5 0 29 2 *")]
    [InlineData(null, "5 0 1 8 *")]
    [InlineData("", "5 0 1 8 *")]
    [InlineData("invalid", "5 0 1 8 *")]
    [InlineData("13-01", "5 0 1 8 *")]
    [InlineData("02-31", "5 0 1 8 *")]
    public void BuildCommitteeYearSyncCronExpression_ReturnsExpectedCron(string? settingValue, string expectedCron)
    {
        Assert.Equal(expectedCron, DirectoryOutboxWorker.BuildCommitteeYearSyncCronExpression(settingValue));
    }

    [Fact]
    public async Task TryProcessNextTaskAsync_ProcessesReconcileGroupSuccessfully()
    {
        using var db = new PostgresDbContext(_dbOptions);
        uint groupId = 10;
        var member1 = new Member
        {
            Id = Guid.NewGuid(),
            Email = "member1@example.org",
            StudentNumber = "s1234567",
            FirstName = "First",
            LastName = "One",
            PhoneNumber = "0612345678",
            Street = "Street",
            HouseNumber = "1",
            PostalCode = "1234AB",
            City = "Utrecht"
        };
        var member2 = new Member
        {
            Id = Guid.NewGuid(),
            Email = "member2@example.org",
            StudentNumber = "s1234568",
            FirstName = "Second",
            LastName = "Two",
            PhoneNumber = "0612345679",
            Street = "Street",
            HouseNumber = "2",
            PostalCode = "1234AB",
            City = "Utrecht"
        };
        db.Members.AddRange(member1, member2);

        var currentCommitteeYear = YearUtils.GetCommitteeYear();
        var group = new Group
        {
            Id = groupId,
            Name = "Active Committee",
            Type = GroupType.Committee,
            DirectoryGroupEmail = "active-committee@example.org",
            GroupMemberships =
            [
                new GroupMembership
                {
                    GroupId = groupId,
                    MemberId = member1.Id,
                    Member = member1,
                    MembershipYear = currentCommitteeYear
                },
                new GroupMembership
                {
                    GroupId = groupId,
                    MemberId = member2.Id,
                    Member = member2,
                    MembershipYear = currentCommitteeYear - 1
                }
            ]
        };
        db.Groups.Add(group);

        db.DirectoryOutboxTasks.Add(new DirectoryOutboxTask
        {
            TaskType = DirectoryOutboxTaskType.ReconcileGroup,
            GroupEmail = "active-committee@example.org"
        });
        await db.SaveChangesAsync();

        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        var processed = await worker.TryProcessNextTaskAsync(CancellationToken.None);

        Assert.True(processed);
        await _syncService.Received(1).ReconcileGroupAsync(
            "active-committee@example.org",
            Arg.Is<IReadOnlyCollection<string>>(emails => emails.Count == 1 && emails.Contains("member1@example.org")),
            Arg.Any<CancellationToken>());
        Assert.Empty(await db.DirectoryOutboxTasks.ToListAsync());
    }

    [Fact]
    public async Task TryProcessNextTaskAsync_DisabledDirectory_NoOps()
    {
        using var db = new PostgresDbContext(_dbOptions);
        db.DirectoryOutboxTasks.Add(new DirectoryOutboxTask
        {
            TaskType = DirectoryOutboxTaskType.AddMember,
            GroupEmail = "group@example.org",
            MemberEmail = "user@example.org"
        });
        await db.SaveChangesAsync();

        var provider = CreateServiceProvider(db, enabled: false);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        var processed = await worker.TryProcessNextTaskAsync(CancellationToken.None);

        Assert.False(processed);
        Assert.Single(await db.DirectoryOutboxTasks.ToListAsync());
        await _syncService.DidNotReceiveWithAnyArgs().AddMemberAsync(default!, default!, default);
    }

    [Fact]
    public async Task ExecuteAsync_ProcessesTasksAndDelays()
    {
        using var db = new PostgresDbContext(_dbOptions);
        var provider = CreateServiceProvider(db);
        var worker = new DirectoryOutboxWorker(provider, _logger);

        using var cts = new CancellationTokenSource();
        var startTask = worker.StartAsync(cts.Token);

        await Task.Delay(100);

        cts.Cancel();
        await worker.StopAsync(CancellationToken.None);
        await startTask;
    }
}
