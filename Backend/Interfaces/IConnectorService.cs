using Backend.Controllers.DTOs;

namespace Backend.Interfaces;

/// <summary>
/// Service abstraction for managing external connectors, group connections, member connections/overrides, and manual synchronization triggers.
/// </summary>
public interface IConnectorService
{
    /// <summary>
    /// Returns metadata for all available connector provider types.
    /// </summary>
    Task<IEnumerable<ConnectorTypeInfoDTO>> GetConnectorTypes(Guid userId, CancellationToken ct);

    /// <summary>
    /// Returns all configured connectors with secret configuration fields redacted.
    /// </summary>
    Task<IEnumerable<ConnectorResponseDTO>> GetConnectors(Guid userId, CancellationToken ct);

    /// <summary>
    /// Returns a single configured connector by ID, or null if not found.
    /// </summary>
    Task<ConnectorResponseDTO?> GetConnector(uint id, Guid userId, CancellationToken ct);

    /// <summary>
    /// Returns enabled connectors that permit regular members to configure their own identifier overrides
    /// and are linked to at least one active group the requesting member belongs to.
    /// </summary>
    Task<IEnumerable<MemberConfigurableConnectorDTO>> GetMemberConfigurableConnectors(Guid userId, CancellationToken ct);

    /// <summary>
    /// Returns enabled connectors linked to at least one active group that the specified member belongs to.
    /// </summary>
    Task<IEnumerable<ConnectorResponseDTO>> GetEligibleConnectorsForMember(Guid memberId, Guid userId, CancellationToken ct);

    /// <summary>
    /// Creates a new configured connector instance.
    /// </summary>
    Task<ConnectorResponseDTO> CreateConnector(PostConnectorDTO dto, Guid userId, CancellationToken ct);

    /// <summary>
    /// Updates an existing configured connector instance.
    /// </summary>
    Task UpdateConnector(uint id, UpdateConnectorDTO dto, Guid userId, CancellationToken ct);

    /// <summary>
    /// Deletes a configured connector instance along with its group/member connections and queued outbox tasks.
    /// </summary>
    Task DeleteConnector(uint id, Guid userId, CancellationToken ct);

    /// <summary>
    /// Enqueues reconciliation tasks for all group connections belonging to the specified connector.
    /// </summary>
    Task SyncConnectorAsync(uint connectorId, Guid userId, CancellationToken ct);

    /// <summary>
    /// Retrieves group connector connections, optionally filtered by connector ID and/or group ID.
    /// </summary>
    Task<IEnumerable<GroupConnectorConnectionResponseDTO>> GetGroupConnections(uint? connectorId, uint? groupId, Guid userId, CancellationToken ct);

    /// <summary>
    /// Creates a new group connector connection.
    /// </summary>
    Task<GroupConnectorConnectionResponseDTO> CreateGroupConnection(PostGroupConnectorConnectionDTO dto, Guid userId, CancellationToken ct);

    /// <summary>
    /// Updates an existing group connector connection and enqueues reconciliation when the external identifier changes.
    /// </summary>
    Task UpdateGroupConnection(uint id, UpdateGroupConnectorConnectionDTO dto, Guid userId, CancellationToken ct);

    /// <summary>
    /// Deletes a group connector connection.
    /// </summary>
    Task DeleteGroupConnection(uint id, Guid userId, CancellationToken ct);

    /// <summary>
    /// Enqueues a manual reconciliation task for a single group connector connection.
    /// </summary>
    Task SyncGroupConnectionAsync(uint connectionId, Guid userId, CancellationToken ct);

    /// <summary>
    /// Retrieves member connector connections, optionally filtered by connector ID and/or member ID.
    /// Regular members may query only their own connections for enabled self-overridable connectors.
    /// </summary>
    Task<IEnumerable<MemberConnectorConnectionResponseDTO>> GetMemberConnections(uint? connectorId, Guid? memberId, Guid userId, CancellationToken ct);

    /// <summary>
    /// Creates a member connector connection (external identifier override).
    /// </summary>
    Task<MemberConnectorConnectionResponseDTO> CreateMemberConnection(PostMemberConnectorConnectionDTO dto, Guid userId, CancellationToken ct);

    /// <summary>
    /// Updates a member connector connection's external identifier override.
    /// </summary>
    Task UpdateMemberConnection(uint id, UpdateMemberConnectorConnectionDTO dto, Guid userId, CancellationToken ct);

    /// <summary>
    /// Deletes a member connector connection (or clears its external identifier override if a provisioned account ID is tracked).
    /// </summary>
    Task DeleteMemberConnection(uint id, Guid userId, CancellationToken ct);
}
