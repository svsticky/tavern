using Backend.Controllers.DTOs;
using Backend.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Backend.Controllers;

/// <summary>
/// Controller for managing external connectors (e.g., Google Workspace, future Vaultwarden),
/// group connections, member connections/overrides, and manual synchronization triggers.
/// </summary>
/// <param name="connectorService">The connector service handling business logic and authorization.</param>
[Route("[controller]")]
[ApiController]
[Authorize]
public class ConnectorsController(IConnectorService connectorService) : ControllerBase
{
    private Guid GetUserId()
    {
        return Guid.Parse(User.Claims.First(c => c.Type == "UserId").Value);
    }

    // GET: connectors/types
    /// <summary>
    /// Lists all supported connector provider types and their capabilities.
    /// </summary>
    [HttpGet("types")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(IEnumerable<ConnectorTypeInfoDTO>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<IEnumerable<ConnectorTypeInfoDTO>>> GetConnectorTypes(CancellationToken ct)
    {
        return Ok(await connectorService.GetConnectorTypes(GetUserId(), ct));
    }

    // GET: connectors/member-configurable
    /// <summary>
    /// Lists enabled connectors that permit members to configure their own identifier override
    /// and are linked to at least one active group the requesting member belongs to.
    /// </summary>
    [HttpGet("member-configurable")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(IEnumerable<MemberConfigurableConnectorDTO>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<IEnumerable<MemberConfigurableConnectorDTO>>> GetMemberConfigurableConnectors(CancellationToken ct)
    {
        return Ok(await connectorService.GetMemberConfigurableConnectors(GetUserId(), ct));
    }

    // GET: connectors/eligible/{memberId}
    /// <summary>
    /// Lists enabled connectors linked to at least one active group that the specified member belongs to.
    /// </summary>
    [HttpGet("eligible/{memberId}")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(IEnumerable<ConnectorResponseDTO>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<IEnumerable<ConnectorResponseDTO>>> GetEligibleConnectorsForMember(Guid memberId, CancellationToken ct)
    {
        return Ok(await connectorService.GetEligibleConnectorsForMember(memberId, GetUserId(), ct));
    }

    // GET: connectors
    /// <summary>
    /// Retrieves all configured connectors with secret fields redacted.
    /// </summary>
    [HttpGet]
    [Produces("application/json")]
    [ProducesResponseType(typeof(IEnumerable<ConnectorResponseDTO>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<IEnumerable<ConnectorResponseDTO>>> GetConnectors(CancellationToken ct)
    {
        return Ok(await connectorService.GetConnectors(GetUserId(), ct));
    }

    // GET: connectors/{id}
    /// <summary>
    /// Retrieves a single configured connector by its ID.
    /// </summary>
    [HttpGet("{id}")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(ConnectorResponseDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ConnectorResponseDTO>> GetConnector(uint id, CancellationToken ct)
    {
        var result = await connectorService.GetConnector(id, GetUserId(), ct);
        return result != null ? Ok(result) : NotFound();
    }

    // POST: connectors
    /// <summary>
    /// Creates a new connector configuration.
    /// </summary>
    [HttpPost]
    [Consumes("application/json")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(ConnectorResponseDTO), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ConnectorResponseDTO>> PostConnector(PostConnectorDTO dto, CancellationToken ct)
    {
        var created = await connectorService.CreateConnector(dto, GetUserId(), ct);
        return CreatedAtAction(nameof(GetConnector), new { id = created.Id }, created);
    }

    // PUT: connectors/{id}
    /// <summary>
    /// Updates an existing connector configuration.
    /// </summary>
    [HttpPut("{id}")]
    [Consumes("application/json")]
    [Produces("application/json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult> PutConnector(uint id, UpdateConnectorDTO dto, CancellationToken ct)
    {
        await connectorService.UpdateConnector(id, dto, GetUserId(), ct);
        return NoContent();
    }

    // DELETE: connectors/{id}
    /// <summary>
    /// Deletes a configured connector and all its group and member connections.
    /// </summary>
    [HttpDelete("{id}")]
    [Produces("application/json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult> DeleteConnector(uint id, CancellationToken ct)
    {
        await connectorService.DeleteConnector(id, GetUserId(), ct);
        return NoContent();
    }

    // POST: connectors/{id}/sync
    /// <summary>
    /// Enqueues reconciliation for all group connections attached to the specified connector.
    /// </summary>
    [HttpPost("{id}/sync")]
    [Produces("application/json")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult> SyncConnector(uint id, CancellationToken ct)
    {
        await connectorService.SyncConnectorAsync(id, GetUserId(), ct);
        return Accepted(new { Message = "Connector synchronization enqueued." });
    }

    // GET: connectors/group-connections
    /// <summary>
    /// Lists group connector connections, optionally filtered by connector ID and/or group ID.
    /// </summary>
    [HttpGet("group-connections")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(IEnumerable<GroupConnectorConnectionResponseDTO>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<IEnumerable<GroupConnectorConnectionResponseDTO>>> GetGroupConnections(
        [FromQuery] uint? connectorId,
        [FromQuery] uint? groupId,
        CancellationToken ct)
    {
        return Ok(await connectorService.GetGroupConnections(connectorId, groupId, GetUserId(), ct));
    }

    // POST: connectors/group-connections
    /// <summary>
    /// Links a Tavern group to a connector.
    /// </summary>
    [HttpPost("group-connections")]
    [Consumes("application/json")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(GroupConnectorConnectionResponseDTO), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<GroupConnectorConnectionResponseDTO>> PostGroupConnection(
        PostGroupConnectorConnectionDTO dto,
        CancellationToken ct)
    {
        var created = await connectorService.CreateGroupConnection(dto, GetUserId(), ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    // PUT: connectors/group-connections/{id}
    /// <summary>
    /// Updates an existing group connector connection.
    /// </summary>
    [HttpPut("group-connections/{id}")]
    [Consumes("application/json")]
    [Produces("application/json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult> PutGroupConnection(uint id, UpdateGroupConnectorConnectionDTO dto, CancellationToken ct)
    {
        await connectorService.UpdateGroupConnection(id, dto, GetUserId(), ct);
        return NoContent();
    }

    // DELETE: connectors/group-connections/{id}
    /// <summary>
    /// Removes a group connector connection.
    /// </summary>
    [HttpDelete("group-connections/{id}")]
    [Produces("application/json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult> DeleteGroupConnection(uint id, CancellationToken ct)
    {
        await connectorService.DeleteGroupConnection(id, GetUserId(), ct);
        return NoContent();
    }

    // POST: connectors/group-connections/{id}/sync
    /// <summary>
    /// Enqueues synchronization for a single group connector connection.
    /// </summary>
    [HttpPost("group-connections/{id}/sync")]
    [Produces("application/json")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult> SyncGroupConnection(uint id, CancellationToken ct)
    {
        await connectorService.SyncGroupConnectionAsync(id, GetUserId(), ct);
        return Accepted(new { Message = "Group connector synchronization enqueued." });
    }

    // GET: connectors/member-connections
    /// <summary>
    /// Lists member connector connections, optionally filtered by connector ID and/or member ID.
    /// </summary>
    [HttpGet("member-connections")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(IEnumerable<MemberConnectorConnectionResponseDTO>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<IEnumerable<MemberConnectorConnectionResponseDTO>>> GetMemberConnections(
        [FromQuery] uint? connectorId,
        [FromQuery] Guid? memberId,
        CancellationToken ct)
    {
        return Ok(await connectorService.GetMemberConnections(connectorId, memberId, GetUserId(), ct));
    }

    // POST: connectors/member-connections
    /// <summary>
    /// Creates a member connector connection (external identifier override).
    /// </summary>
    [HttpPost("member-connections")]
    [Consumes("application/json")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(MemberConnectorConnectionResponseDTO), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<MemberConnectorConnectionResponseDTO>> PostMemberConnection(
        PostMemberConnectorConnectionDTO dto,
        CancellationToken ct)
    {
        var created = await connectorService.CreateMemberConnection(dto, GetUserId(), ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    // PUT: connectors/member-connections/{id}
    /// <summary>
    /// Updates a member connector connection's external identifier override.
    /// </summary>
    [HttpPut("member-connections/{id}")]
    [Consumes("application/json")]
    [Produces("application/json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult> PutMemberConnection(uint id, UpdateMemberConnectorConnectionDTO dto, CancellationToken ct)
    {
        await connectorService.UpdateMemberConnection(id, dto, GetUserId(), ct);
        return NoContent();
    }

    // DELETE: connectors/member-connections/{id}
    /// <summary>
    /// Removes a member connector connection (or clears its external identifier override if a provisioned account ID is tracked).
    /// </summary>
    [HttpDelete("member-connections/{id}")]
    [Produces("application/json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult> DeleteMemberConnection(uint id, CancellationToken ct)
    {
        await connectorService.DeleteMemberConnection(id, GetUserId(), ct);
        return NoContent();
    }
}
