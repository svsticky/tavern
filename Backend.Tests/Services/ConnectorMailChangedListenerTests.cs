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
using Xunit;

namespace Backend.Tests.Services;

public class ConnectorMailChangedListenerTests
{
    private readonly DbContextOptions<PostgresDbContext> _dbOptions = new DbContextOptionsBuilder<PostgresDbContext>()
        .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
        .Options;

    [Fact]
    public async Task OnMailChanged_SkipsConnectorsWithOverride_AndMigratesConnectorsWithoutOverride()
    {
        using var db = new PostgresDbContext(_dbOptions);
        var currentYear = YearUtils.GetCommitteeYear();

        var groupSyncProvider = Substitute.For<IConnectorGroupSyncProvider>();
        var registry = Substitute.For<IConnectorProviderRegistry>();
        registry.TryGetGroupSyncProvider(ConnectorType.GoogleWorkspace, out Arg.Any<IConnectorGroupSyncProvider?>())
            .Returns(call => { call[1] = groupSyncProvider; return true; });

        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddSingleton(registry);
        var worker = new ConnectorOutboxWorker(services.BuildServiceProvider(), NullLogger<ConnectorOutboxWorker>.Instance);
        var listener = new ConnectorMailChangedListener(worker);

        var c1 = new Connector { Id = 1, Name = "GWS 1", Type = ConnectorType.GoogleWorkspace, Enabled = true };
        var c2 = new Connector { Id = 2, Name = "GWS 2", Type = ConnectorType.GoogleWorkspace, Enabled = true };
        var group = new Group { Id = 10, Name = "Committee", Type = GroupType.Committee };
        var member = new Member
        {
            Id = Guid.NewGuid(),
            FirstName = "Bob",
            LastName = "Test",
            Email = "new@example.org",
            StudentNumber = "7654321",
            PhoneNumber = "0612345678",
            Street = "Main",
            HouseNumber = "1",
            PostalCode = "1234AB",
            City = "Utrecht",
            DateOfBirth = DateTimeOffset.UtcNow.AddYears(-21)
        };

        db.Connectors.AddRange(c1, c2);
        db.Groups.Add(group);
        db.Members.Add(member);
        db.GroupMemberships.Add(new GroupMembership { GroupId = 10, MemberId = member.Id, MembershipYear = currentYear });
        db.GroupConnectorConnections.AddRange(
            new GroupConnectorConnection { GroupId = 10, ConnectorId = 1, ExternalIdentifier = "c1@example.org" },
            new GroupConnectorConnection { GroupId = 10, ConnectorId = 2, ExternalIdentifier = "c2@example.org" }
        );
        // Member has explicit override on c1, so c1 should NOT be migrated on primary email change
        db.MemberConnectorConnections.Add(new MemberConnectorConnection
        {
            MemberId = member.Id,
            ConnectorId = 1,
            ExternalIdentifier = "custom@example.org"
        });
        await db.SaveChangesAsync();

        listener.OnMailChanged(member.Id, "old@example.org", "new@example.org", db);

        var tasks = await db.ConnectorOutboxTasks.ToListAsync();
        Assert.Single(tasks);
        Assert.Equal(2u, tasks[0].ConnectorId);
        Assert.Equal(ConnectorOutboxTaskType.MigrateGroupMember, tasks[0].TaskType);
        Assert.Equal("old@example.org", tasks[0].OldExternalMemberIdentifier);
        Assert.Equal("new@example.org", tasks[0].ExternalMemberIdentifier);
    }

    [Fact]
    public void OnMailChanged_SameEmailCaseInsensitive_DoesNothing()
    {
        using var db = new PostgresDbContext(_dbOptions);
        var worker = Substitute.For<ConnectorOutboxWorker>(null, NullLogger<ConnectorOutboxWorker>.Instance);
        var listener = new ConnectorMailChangedListener(worker);

        listener.OnMailChanged(Guid.NewGuid(), "user@example.org", "USER@EXAMPLE.ORG", db);

        worker.DidNotReceiveWithAnyArgs().EnqueueMemberPrimaryEmailChangedTasks(default, default!, default!, default!);
    }
}
