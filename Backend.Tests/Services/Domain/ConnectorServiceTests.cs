using Backend.Controllers.DTOs;
using Backend.Database;
using Backend.Interfaces;
using Backend.Models.Domain;
using Backend.Services.ConnectorServices;
using Backend.Services.Domain;
using Backend.Services.OutboxWorkers;
using Backend.Utils.DateTime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using System.Text.Json;
using Xunit;

namespace Backend.Tests.Services.Domain;

public class ConnectorServiceTests : IDisposable
{
    private readonly PostgresDbContext _db;
    private readonly IPermissionService _permissionService;
    private readonly IConnectorProviderRegistry _registry;
    private readonly ConnectorOutboxWorker _outboxWorker;
    private readonly ConnectorService _service;
    private readonly Guid _boardUserId = Guid.NewGuid();
    private readonly Guid _memberUserId = Guid.NewGuid();

    public ConnectorServiceTests()
    {
        var dbOptions = new DbContextOptionsBuilder<PostgresDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        _db = new PostgresDbContext(dbOptions);
        _permissionService = Substitute.For<IPermissionService>();
        _permissionService.IsBoardOrCandidateBoardMember(_boardUserId).Returns(true);
        _permissionService.IsBoardOrCandidateBoardMember(_memberUserId).Returns(false);
        _permissionService
            .When(p => p.EnsureBoardOrCandidateBoardMember(_memberUserId))
            .Do(_ => throw new UnauthorizedAccessException());

        var gwsProvider = new GoogleWorkspaceConnectorProvider(NullLogger<GoogleWorkspaceConnectorProvider>.Instance);
        _registry = new ConnectorProviderRegistry([gwsProvider]);
        _outboxWorker = Substitute.For<ConnectorOutboxWorker>(null, NullLogger<ConnectorOutboxWorker>.Instance);

        _service = new ConnectorService(
            _db,
            _permissionService,
            _registry,
            _outboxWorker,
            NullLogger<ConnectorService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private Member SeedMember(Guid id, string email = "member@example.org")
    {
        var member = new Member
        {
            Id = id,
            FirstName = "Test",
            LastName = "Member",
            Email = email,
            StudentNumber = "1234567",
            PhoneNumber = "0612345678",
            Street = "Main",
            HouseNumber = "1",
            PostalCode = "1234AB",
            City = "Utrecht",
            DateOfBirth = DateTimeOffset.UtcNow.AddYears(-20)
        };
        _db.Members.Add(member);
        _db.SaveChanges();
        return member;
    }

    [Fact]
    public async Task ConnectorCrud_AndTypes_AndMemberConfigurable_AndSyncConnector_WorkAndValidateErrors()
    {
        var types = (await _service.GetConnectorTypes(_boardUserId, CancellationToken.None)).ToList();
        Assert.Single(types);
        Assert.Equal(ConnectorType.GoogleWorkspace, types[0].Type);

        var configJson = JsonSerializer.Serialize(new
        {
            impersonatedAdminEmail = "admin@example.org",
            serviceAccountKeyJson = "{\"type\":\"service_account\",\"private_key\":\"super-secret\"}"
        });

        var created = await _service.CreateConnector(new PostConnectorDTO
        {
            Name = "Primary Google Workspace",
            Type = ConnectorType.GoogleWorkspace,
            Enabled = true,
            DryRun = true,
            AllowMemberOverride = true,
            ConfigurationJson = configJson
        }, _boardUserId, CancellationToken.None);

        Assert.Equal("Primary Google Workspace", created.Name);
        Assert.Contains(GoogleWorkspaceConnectorProvider.ServiceAccountKeyJsonSecretName, created.ConfiguredSecrets);
        Assert.DoesNotContain("super-secret", created.ConfigurationJson);

        // Blank or duplicate name rejected
        await Assert.ThrowsAsync<ArgumentException>(() => _service.CreateConnector(new PostConnectorDTO
        {
            Name = "   ",
            Type = ConnectorType.GoogleWorkspace
        }, _boardUserId, CancellationToken.None));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.CreateConnector(new PostConnectorDTO
        {
            Name = "primary google workspace",
            Type = ConnectorType.GoogleWorkspace
        }, _boardUserId, CancellationToken.None));

        // Read endpoints
        Assert.Single(await _service.GetConnectors(_boardUserId, CancellationToken.None));
        Assert.NotNull(await _service.GetConnector(created.Id, _boardUserId, CancellationToken.None));
        Assert.Null(await _service.GetConnector(999, _boardUserId, CancellationToken.None));

        // Member not in any connected active group sees no configurable or eligible connectors
        SeedMember(_memberUserId, "active@example.org");
        Assert.Empty(await _service.GetMemberConfigurableConnectors(_memberUserId, CancellationToken.None));
        Assert.Empty(await _service.GetEligibleConnectorsForMember(_memberUserId, _boardUserId, CancellationToken.None));

        // SyncConnector throws when no group connections exist
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.SyncConnectorAsync(created.Id, _boardUserId, CancellationToken.None));
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _service.SyncConnectorAsync(999, _boardUserId, CancellationToken.None));

        // Add group connection + active membership for member -> now configurable & eligible
        var group = new Group { Name = "Tech", Type = GroupType.Committee };
        _db.Groups.Add(group);
        await _db.SaveChangesAsync();
        _db.GroupMemberships.Add(new GroupMembership
        {
            GroupId = group.Id,
            MemberId = _memberUserId,
            MembershipYear = YearUtils.GetCommitteeYear()
        });
        await _db.SaveChangesAsync();

        await _service.CreateGroupConnection(new PostGroupConnectorConnectionDTO
        {
            GroupId = group.Id,
            ConnectorId = created.Id,
            ExternalIdentifier = "tech@example.org",
            SyncImmediately = true,
            MetadataJson = "{\"role\":\"MEMBER\"}"
        }, _boardUserId, CancellationToken.None);

        Assert.Single(await _service.GetMemberConfigurableConnectors(_memberUserId, CancellationToken.None));
        Assert.Single(await _service.GetEligibleConnectorsForMember(_memberUserId, _boardUserId, CancellationToken.None));

        await _service.SyncConnectorAsync(created.Id, _boardUserId, CancellationToken.None);
        _outboxWorker.Received(2).EnqueueReconcileGroupTask(Arg.Any<GroupConnectorConnection>(), Arg.Any<Connector>(), _db);

        // Update without providing secret preserves it
        await _service.UpdateConnector(created.Id, new UpdateConnectorDTO
        {
            Name = "Primary Google Workspace",
            Enabled = false,
            DryRun = false,
            AllowMemberOverride = false,
            ConfigurationJson = JsonSerializer.Serialize(new { impersonatedAdminEmail = "admin2@example.org" })
        }, _boardUserId, CancellationToken.None);

        var entity = await _db.Connectors.FindAsync(created.Id);
        Assert.NotNull(entity);
        Assert.Contains("super-secret", entity.ConfigurationJson);
        Assert.Contains("admin2@example.org", entity.ConfigurationJson);
        Assert.Empty(await _service.GetMemberConfigurableConnectors(_memberUserId, CancellationToken.None));
        Assert.Empty(await _service.GetEligibleConnectorsForMember(_memberUserId, _boardUserId, CancellationToken.None));

        // SyncConnector throws when disabled
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.SyncConnectorAsync(created.Id, _boardUserId, CancellationToken.None));

        // Update validation errors
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.UpdateConnector(999, new UpdateConnectorDTO
        {
            Name = "X", Enabled = false, DryRun = false, AllowMemberOverride = false
        }, _boardUserId, CancellationToken.None));

        await Assert.ThrowsAsync<ArgumentException>(() => _service.UpdateConnector(created.Id, new UpdateConnectorDTO
        {
            Name = "  ", Enabled = false, DryRun = false, AllowMemberOverride = false
        }, _boardUserId, CancellationToken.None));

        // Delete
        await _service.DeleteConnector(created.Id, _boardUserId, CancellationToken.None);
        Assert.Empty(await _db.Connectors.ToListAsync());
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.DeleteConnector(999, _boardUserId, CancellationToken.None));
    }

    [Fact]
    public async Task GroupConnection_CrudFilterValidationAndSync_WorksCorrectly()
    {
        var connector = new Connector { Name = "GWS", Type = ConnectorType.GoogleWorkspace, Enabled = true, ConfigurationJson = "{}" };
        var disabledConnector = new Connector { Name = "Off", Type = ConnectorType.GoogleWorkspace, Enabled = false, ConfigurationJson = "{}" };
        var group1 = new Group { Name = "Committee", Type = GroupType.Committee };
        var group2 = new Group { Name = "Board", Type = GroupType.Committee };
        _db.Connectors.AddRange(connector, disabledConnector);
        _db.Groups.AddRange(group1, group2);
        await _db.SaveChangesAsync();

        var created = await _service.CreateGroupConnection(new PostGroupConnectorConnectionDTO
        {
            GroupId = group1.Id,
            ConnectorId = connector.Id,
            ExternalIdentifier = "  Committee@Example.ORG "
        }, _boardUserId, CancellationToken.None);

        Assert.Equal("committee@example.org", created.ExternalIdentifier);
        _outboxWorker.DidNotReceiveWithAnyArgs().EnqueueReconcileGroupTask(default!, default!, default!);

        // Duplicate external identifier rejected
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.CreateGroupConnection(new PostGroupConnectorConnectionDTO
        {
            GroupId = group2.Id,
            ConnectorId = connector.Id,
            ExternalIdentifier = "COMMITTEE@example.org"
        }, _boardUserId, CancellationToken.None));

        // Invalid metadata JSON rejected
        await Assert.ThrowsAsync<ArgumentException>(() => _service.CreateGroupConnection(new PostGroupConnectorConnectionDTO
        {
            GroupId = group2.Id,
            ConnectorId = connector.Id,
            ExternalIdentifier = "board@example.org",
            MetadataJson = "[]"
        }, _boardUserId, CancellationToken.None));

        await Assert.ThrowsAsync<ArgumentException>(() => _service.CreateGroupConnection(new PostGroupConnectorConnectionDTO
        {
            GroupId = group2.Id,
            ConnectorId = connector.Id,
            ExternalIdentifier = "board@example.org",
            MetadataJson = "{invalid"
        }, _boardUserId, CancellationToken.None));

        // Missing group/connector
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.CreateGroupConnection(new PostGroupConnectorConnectionDTO
        {
            GroupId = 999, ConnectorId = connector.Id, ExternalIdentifier = "x@example.org"
        }, _boardUserId, CancellationToken.None));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.CreateGroupConnection(new PostGroupConnectorConnectionDTO
        {
            GroupId = group1.Id, ConnectorId = 999, ExternalIdentifier = "x@example.org"
        }, _boardUserId, CancellationToken.None));

        // Filtered reads
        Assert.Single(await _service.GetGroupConnections(connector.Id, group1.Id, _boardUserId, CancellationToken.None));
        Assert.Empty(await _service.GetGroupConnections(disabledConnector.Id, null, _boardUserId, CancellationToken.None));

        // Update identifier triggers reconcile
        await _service.UpdateGroupConnection(created.Id, new UpdateGroupConnectorConnectionDTO
        {
            ExternalIdentifier = "new-committee@example.org"
        }, _boardUserId, CancellationToken.None);

        _outboxWorker.Received(1).EnqueueReconcileGroupTask(
            Arg.Is<GroupConnectorConnection>(gc => gc.Id == created.Id && gc.ExternalIdentifier == "new-committee@example.org"),
            Arg.Is<Connector>(c => c.Id == connector.Id),
            _db);

        // Manual sync
        await _service.SyncGroupConnectionAsync(created.Id, _boardUserId, CancellationToken.None);
        _outboxWorker.Received(2).EnqueueReconcileGroupTask(Arg.Any<GroupConnectorConnection>(), Arg.Any<Connector>(), _db);

        // Disabled connector sync throws
        var disabledConn = await _service.CreateGroupConnection(new PostGroupConnectorConnectionDTO
        {
            GroupId = group2.Id, ConnectorId = disabledConnector.Id, ExternalIdentifier = "off@example.org"
        }, _boardUserId, CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.SyncGroupConnectionAsync(disabledConn.Id, _boardUserId, CancellationToken.None));

        // Not found errors on update/delete/sync
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.UpdateGroupConnection(999, new UpdateGroupConnectorConnectionDTO { ExternalIdentifier = "a@example.org" }, _boardUserId, CancellationToken.None));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.DeleteGroupConnection(999, _boardUserId, CancellationToken.None));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.SyncGroupConnectionAsync(999, _boardUserId, CancellationToken.None));

        // Delete
        await _service.DeleteGroupConnection(created.Id, _boardUserId, CancellationToken.None);
        Assert.Single(await _db.GroupConnectorConnections.ToListAsync());
    }

    [Fact]
    public async Task MemberConnection_CrudSelfServiceAndAuthRules_EnforcedCorrectly()
    {
        SeedMember(_memberUserId, "primary@example.org");
        var otherMemberId = Guid.NewGuid();
        SeedMember(otherMemberId, "other@example.org");

        var allowedConnector = new Connector { Name = "Allowed GWS", Type = ConnectorType.GoogleWorkspace, Enabled = true, AllowMemberOverride = true };
        var lockedConnector = new Connector { Name = "Locked GWS", Type = ConnectorType.GoogleWorkspace, Enabled = true, AllowMemberOverride = false };
        var unconnectedConnector = new Connector { Name = "Unconnected GWS", Type = ConnectorType.GoogleWorkspace, Enabled = true, AllowMemberOverride = true };
        var disabledConnector = new Connector { Name = "Disabled GWS", Type = ConnectorType.GoogleWorkspace, Enabled = false, AllowMemberOverride = true };
        var activeGroup = new Group { Name = "Active Committee", Type = GroupType.Committee };
        _db.Connectors.AddRange(allowedConnector, lockedConnector, unconnectedConnector, disabledConnector);
        _db.Groups.Add(activeGroup);
        await _db.SaveChangesAsync();

        var currentYear = YearUtils.GetCommitteeYear();
        _db.GroupMemberships.AddRange(
            new GroupMembership { GroupId = activeGroup.Id, MemberId = _memberUserId, MembershipYear = currentYear },
            new GroupMembership { GroupId = activeGroup.Id, MemberId = otherMemberId, MembershipYear = currentYear }
        );
        _db.GroupConnectorConnections.AddRange(
            new GroupConnectorConnection { GroupId = activeGroup.Id, ConnectorId = allowedConnector.Id, ExternalIdentifier = "allowed@example.org" },
            new GroupConnectorConnection { GroupId = activeGroup.Id, ConnectorId = lockedConnector.Id, ExternalIdentifier = "locked@example.org" },
            new GroupConnectorConnection { GroupId = activeGroup.Id, ConnectorId = disabledConnector.Id, ExternalIdentifier = "disabled@example.org" }
        );
        await _db.SaveChangesAsync();

        // Member/board CANNOT create a connection for a connector not linked to any of the member's active groups or disabled
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.CreateMemberConnection(new PostMemberConnectorConnectionDTO
        {
            MemberId = _memberUserId, ConnectorId = unconnectedConnector.Id, ExternalIdentifier = "nope@example.org"
        }, _boardUserId, CancellationToken.None));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.CreateMemberConnection(new PostMemberConnectorConnectionDTO
        {
            MemberId = _memberUserId, ConnectorId = disabledConnector.Id, ExternalIdentifier = "nope@example.org"
        }, _boardUserId, CancellationToken.None));

        // Member can create their own override on allowed connector
        var created = await _service.CreateMemberConnection(new PostMemberConnectorConnectionDTO
        {
            MemberId = _memberUserId,
            ConnectorId = allowedConnector.Id,
            ExternalIdentifier = "my-override@example.org"
        }, _memberUserId, CancellationToken.None);

        Assert.Equal("my-override@example.org", created.ExternalIdentifier);

        // Duplicate connection or identifier rejected
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.CreateMemberConnection(new PostMemberConnectorConnectionDTO
        {
            MemberId = _memberUserId, ConnectorId = allowedConnector.Id, ExternalIdentifier = "another@example.org"
        }, _boardUserId, CancellationToken.None));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.CreateMemberConnection(new PostMemberConnectorConnectionDTO
        {
            MemberId = otherMemberId, ConnectorId = allowedConnector.Id, ExternalIdentifier = "MY-OVERRIDE@example.org"
        }, _boardUserId, CancellationToken.None));

        // Blank identifier rejected on create
        await Assert.ThrowsAsync<ArgumentException>(() => _service.CreateMemberConnection(new PostMemberConnectorConnectionDTO
        {
            MemberId = otherMemberId, ConnectorId = allowedConnector.Id, ExternalIdentifier = "  "
        }, _boardUserId, CancellationToken.None));

        // Read permissions: member can read own, not all or others; board can read all
        Assert.Single(await _service.GetMemberConnections(allowedConnector.Id, _memberUserId, _memberUserId, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.GetMemberConnections(null, null, _memberUserId, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.GetMemberConnections(null, otherMemberId, _memberUserId, CancellationToken.None));
        Assert.Single(await _service.GetMemberConnections(null, null, _boardUserId, CancellationToken.None));

        // Update override by self
        await _service.UpdateMemberConnection(created.Id, new UpdateMemberConnectorConnectionDTO
        {
            ExternalIdentifier = "updated-override@example.org"
        }, _memberUserId, CancellationToken.None);
        _outboxWorker.Received(1).EnqueueMemberIdentifierChangedTasks(
            _memberUserId,
            Arg.Is<Connector>(c => c.Id == allowedConnector.Id),
            "my-override@example.org",
            "updated-override@example.org",
            _db);

        // Member CANNOT create override on locked connector or for another member
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.CreateMemberConnection(new PostMemberConnectorConnectionDTO
        {
            MemberId = _memberUserId, ConnectorId = lockedConnector.Id, ExternalIdentifier = "locked@example.org"
        }, _memberUserId, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.CreateMemberConnection(new PostMemberConnectorConnectionDTO
        {
            MemberId = otherMemberId, ConnectorId = allowedConnector.Id, ExternalIdentifier = "someone@example.org"
        }, _memberUserId, CancellationToken.None));

        // Clearing override via UpdateMemberConnection (when no ExternalAccountId) removes the row and migrates back
        await _service.UpdateMemberConnection(created.Id, new UpdateMemberConnectorConnectionDTO
        {
            ExternalIdentifier = ""
        }, _memberUserId, CancellationToken.None);
        Assert.Empty(await _db.MemberConnectorConnections.ToListAsync());
        _outboxWorker.Received(1).EnqueueMemberIdentifierChangedTasks(
            _memberUserId,
            Arg.Is<Connector>(c => c.Id == allowedConnector.Id),
            "updated-override@example.org",
            "primary@example.org",
            _db);

        // Not found errors
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.UpdateMemberConnection(999, new UpdateMemberConnectorConnectionDTO { ExternalIdentifier = "x@example.org" }, _boardUserId, CancellationToken.None));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.DeleteMemberConnection(999, _boardUserId, CancellationToken.None));
    }

    [Fact]
    public async Task DeleteMemberConnection_WithAndWithoutExternalAccountId_WorksCorrectly()
    {
        SeedMember(_memberUserId, "primary@example.org");
        var connector1 = new Connector { Name = "Provisioning", Type = ConnectorType.GoogleWorkspace, Enabled = true, AllowMemberOverride = true };
        var connector2 = new Connector { Name = "GroupOnly", Type = ConnectorType.GoogleWorkspace, Enabled = true, AllowMemberOverride = true };
        var group = new Group { Name = "Active", Type = GroupType.Committee };
        _db.Connectors.AddRange(connector1, connector2);
        _db.Groups.Add(group);
        await _db.SaveChangesAsync();

        _db.GroupMemberships.Add(new GroupMembership
        {
            GroupId = group.Id,
            MemberId = _memberUserId,
            MembershipYear = YearUtils.GetCommitteeYear()
        });
        _db.GroupConnectorConnections.AddRange(
            new GroupConnectorConnection { GroupId = group.Id, ConnectorId = connector1.Id, ExternalIdentifier = "p@example.org" },
            new GroupConnectorConnection { GroupId = group.Id, ConnectorId = connector2.Id, ExternalIdentifier = "g@example.org" }
        );
        await _db.SaveChangesAsync();

        var connWithAccount = new MemberConnectorConnection
        {
            MemberId = _memberUserId,
            ConnectorId = connector1.Id,
            ExternalIdentifier = "override@example.org",
            ExternalAccountId = "ext-acct-42"
        };
        var connWithoutAccount = new MemberConnectorConnection
        {
            MemberId = _memberUserId,
            ConnectorId = connector2.Id,
            ExternalIdentifier = "override2@example.org"
        };
        _db.MemberConnectorConnections.AddRange(connWithAccount, connWithoutAccount);
        await _db.SaveChangesAsync();

        await _service.DeleteMemberConnection(connWithAccount.Id, _boardUserId, CancellationToken.None);
        var remaining = await _db.MemberConnectorConnections.FindAsync(connWithAccount.Id);
        Assert.NotNull(remaining);
        Assert.Null(remaining.ExternalIdentifier);
        Assert.Equal("ext-acct-42", remaining.ExternalAccountId);

        await _service.DeleteMemberConnection(connWithoutAccount.Id, _memberUserId, CancellationToken.None);
        Assert.Null(await _db.MemberConnectorConnections.FindAsync(connWithoutAccount.Id));
    }
}
