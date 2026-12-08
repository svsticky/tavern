using Backend.Controllers;
using Backend.Controllers.DTOs;
using Backend.Interfaces;
using Backend.Models.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using System.Security.Claims;
using Xunit;

namespace Backend.Tests.Controllers;

public class ConnectorsControllerTests
{
    private readonly IConnectorService _serviceMock;
    private readonly ConnectorsController _controller;
    private readonly Guid _userId = Guid.NewGuid();

    public ConnectorsControllerTests()
    {
        _serviceMock = Substitute.For<IConnectorService>();
        _controller = new ConnectorsController(_serviceMock);

        var claims = new List<Claim> { new("UserId", _userId.ToString()) };
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"))
            }
        };
    }

    private static ConnectorResponseDTO SampleConnectorDto(uint id = 5) => new()
    {
        Id = id,
        Name = "GWS",
        Type = ConnectorType.GoogleWorkspace,
        DisplayName = "Google Workspace",
        Capabilities = [ConnectorCapability.GroupSync],
        Enabled = true,
        DryRun = false,
        AllowMemberOverride = true,
        ConfigurationJson = "{}",
        ConfiguredSecrets = [],
        GroupConnectionCount = 0,
        MemberConnectionCount = 0,
        CreatedAt = DateTimeOffset.UtcNow,
        UpdatedAt = DateTimeOffset.UtcNow
    };

    [Fact]
    public async Task GetConnectorTypesAndMemberConfigurableAndList_ReturnOk()
    {
        _serviceMock.GetConnectorTypes(_userId, Arg.Any<CancellationToken>())
            .Returns([new ConnectorTypeInfoDTO { Type = ConnectorType.GoogleWorkspace, DisplayName = "Google Workspace", Capabilities = [ConnectorCapability.GroupSync] }]);
        _serviceMock.GetMemberConfigurableConnectors(_userId, Arg.Any<CancellationToken>())
            .Returns([new MemberConfigurableConnectorDTO { Id = 1, Name = "GWS", Type = ConnectorType.GoogleWorkspace }]);
        _serviceMock.GetEligibleConnectorsForMember(_userId, _userId, Arg.Any<CancellationToken>())
            .Returns([SampleConnectorDto(1)]);
        _serviceMock.GetConnectors(_userId, Arg.Any<CancellationToken>())
            .Returns([SampleConnectorDto(1)]);
        _serviceMock.GetConnector(1, _userId, Arg.Any<CancellationToken>())
            .Returns(SampleConnectorDto(1));

        Assert.IsType<OkObjectResult>((await _controller.GetConnectorTypes(CancellationToken.None)).Result);
        Assert.IsType<OkObjectResult>((await _controller.GetMemberConfigurableConnectors(CancellationToken.None)).Result);
        Assert.IsType<OkObjectResult>((await _controller.GetEligibleConnectorsForMember(_userId, CancellationToken.None)).Result);
        Assert.IsType<OkObjectResult>((await _controller.GetConnectors(CancellationToken.None)).Result);
        Assert.IsType<OkObjectResult>((await _controller.GetConnector(1, CancellationToken.None)).Result);
    }

    [Fact]
    public async Task GetConnector_NotFound_Returns404()
    {
        _serviceMock.GetConnector(99, _userId, Arg.Any<CancellationToken>()).Returns((ConnectorResponseDTO?)null);
        Assert.IsType<NotFoundResult>((await _controller.GetConnector(99, CancellationToken.None)).Result);
    }

    [Fact]
    public async Task PostConnector_ReturnsCreatedAtAction()
    {
        var dto = new PostConnectorDTO { Name = "GWS", Type = ConnectorType.GoogleWorkspace };
        _serviceMock.CreateConnector(dto, _userId, Arg.Any<CancellationToken>()).Returns(SampleConnectorDto(5));

        var result = await _controller.PostConnector(dto, CancellationToken.None);
        var createdResult = Assert.IsType<CreatedAtActionResult>(result.Result);
        Assert.Equal(nameof(ConnectorsController.GetConnector), createdResult.ActionName);
        Assert.Equal(5u, ((ConnectorResponseDTO)createdResult.Value!).Id);
    }

    [Fact]
    public async Task GroupAndMemberConnectionGetAndPost_ReturnExpectedStatuses()
    {
        _serviceMock.GetGroupConnections(1, 2, _userId, Arg.Any<CancellationToken>())
            .Returns([]);
        _serviceMock.CreateGroupConnection(Arg.Any<PostGroupConnectorConnectionDTO>(), _userId, Arg.Any<CancellationToken>())
            .Returns(new GroupConnectorConnectionResponseDTO
            {
                Id = 1, GroupId = 2, GroupName = "G", ConnectorId = 1, ConnectorName = "C",
                ConnectorType = ConnectorType.GoogleWorkspace, ConnectorEnabled = true,
                ExternalIdentifier = "g@example.org", CreatedAt = DateTimeOffset.UtcNow
            });

        _serviceMock.GetMemberConnections(1, _userId, _userId, Arg.Any<CancellationToken>())
            .Returns([]);
        _serviceMock.CreateMemberConnection(Arg.Any<PostMemberConnectorConnectionDTO>(), _userId, Arg.Any<CancellationToken>())
            .Returns(new MemberConnectorConnectionResponseDTO
            {
                Id = 1, MemberId = _userId, MemberName = "M", MemberEmail = "m@example.org",
                ConnectorId = 1, ConnectorName = "C", ConnectorType = ConnectorType.GoogleWorkspace,
                ConnectorEnabled = true, AllowMemberOverride = true, ExternalIdentifier = "o@example.org",
                CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
            });

        Assert.IsType<OkObjectResult>((await _controller.GetGroupConnections(1, 2, CancellationToken.None)).Result);
        var createdGroup = Assert.IsType<ObjectResult>((await _controller.PostGroupConnection(new PostGroupConnectorConnectionDTO { GroupId = 2, ConnectorId = 1, ExternalIdentifier = "g@example.org" }, CancellationToken.None)).Result);
        Assert.Equal(StatusCodes.Status201Created, createdGroup.StatusCode);

        Assert.IsType<OkObjectResult>((await _controller.GetMemberConnections(1, _userId, CancellationToken.None)).Result);
        var createdMember = Assert.IsType<ObjectResult>((await _controller.PostMemberConnection(new PostMemberConnectorConnectionDTO { MemberId = _userId, ConnectorId = 1, ExternalIdentifier = "o@example.org" }, CancellationToken.None)).Result);
        Assert.Equal(StatusCodes.Status201Created, createdMember.StatusCode);
    }

    [Fact]
    public async Task SyncEndpoints_ReturnAccepted()
    {
        Assert.IsType<AcceptedResult>(await _controller.SyncConnector(1, CancellationToken.None));
        await _serviceMock.Received(1).SyncConnectorAsync(1, _userId, Arg.Any<CancellationToken>());

        Assert.IsType<AcceptedResult>(await _controller.SyncGroupConnection(2, CancellationToken.None));
        await _serviceMock.Received(1).SyncGroupConnectionAsync(2, _userId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PutAndDeleteEndpoints_ReturnNoContent()
    {
        Assert.IsType<NoContentResult>(await _controller.PutConnector(1, new UpdateConnectorDTO { Name = "GWS", Enabled = true, DryRun = false, AllowMemberOverride = true }, CancellationToken.None));
        Assert.IsType<NoContentResult>(await _controller.DeleteConnector(1, CancellationToken.None));
        Assert.IsType<NoContentResult>(await _controller.PutGroupConnection(1, new UpdateGroupConnectorConnectionDTO { ExternalIdentifier = "g@example.org" }, CancellationToken.None));
        Assert.IsType<NoContentResult>(await _controller.DeleteGroupConnection(1, CancellationToken.None));
        Assert.IsType<NoContentResult>(await _controller.PutMemberConnection(1, new UpdateMemberConnectorConnectionDTO { ExternalIdentifier = "u@example.org" }, CancellationToken.None));
        Assert.IsType<NoContentResult>(await _controller.DeleteMemberConnection(1, CancellationToken.None));
    }
}
