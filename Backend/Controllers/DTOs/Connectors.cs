using Backend.Models.Domain;
using System.ComponentModel.DataAnnotations;

namespace Backend.Controllers.DTOs;

/// <summary>
/// Describes an available connector provider type and its supported capabilities.
/// </summary>
public class ConnectorTypeInfoDTO
{
    /// <summary>
    /// The connector provider type enum value.
    /// </summary>
    public required ConnectorType Type { get; set; }

    /// <summary>
    /// Human-readable display name for this provider type.
    /// </summary>
    public required string DisplayName { get; set; }

    /// <summary>
    /// Capabilities supported by this provider type (e.g., GroupSync, UserProvisioning).
    /// </summary>
    public required IReadOnlyCollection<ConnectorCapability> Capabilities { get; set; }
}

/// <summary>
/// Response DTO representing a configured <see cref="Connector"/> with secret configuration fields redacted.
/// </summary>
public class ConnectorResponseDTO
{
    /// <inheritdoc cref="Connector.Id"/>
    public required uint Id { get; set; }

    /// <inheritdoc cref="Connector.Name"/>
    public required string Name { get; set; }

    /// <inheritdoc cref="Connector.Type"/>
    public required ConnectorType Type { get; set; }

    /// <summary>
    /// Human-readable display name of the underlying provider type.
    /// </summary>
    public required string DisplayName { get; set; }

    /// <summary>
    /// Capabilities supported by this connector's provider.
    /// </summary>
    public required IReadOnlyCollection<ConnectorCapability> Capabilities { get; set; }

    /// <inheritdoc cref="Connector.Enabled"/>
    public required bool Enabled { get; set; }

    /// <inheritdoc cref="Connector.DryRun"/>
    public required bool DryRun { get; set; }

    /// <inheritdoc cref="Connector.AllowMemberOverride"/>
    public required bool AllowMemberOverride { get; set; }

    /// <summary>
    /// Provider-specific configuration JSON with secret fields redacted.
    /// </summary>
    public required string ConfigurationJson { get; set; }

    /// <summary>
    /// Names of secret fields currently configured (populated) on this connector.
    /// </summary>
    public required IReadOnlyList<string> ConfiguredSecrets { get; set; }

    /// <summary>
    /// Total number of group connections currently linked to this connector.
    /// </summary>
    public required int GroupConnectionCount { get; set; }

    /// <summary>
    /// Total number of member connections/overrides currently linked to this connector.
    /// </summary>
    public required int MemberConnectionCount { get; set; }

    /// <inheritdoc cref="Connector.CreatedAt"/>
    public required DateTimeOffset CreatedAt { get; set; }

    /// <inheritdoc cref="Connector.UpdatedAt"/>
    public required DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// Lightweight DTO returned to authenticated members listing enabled connectors that allow self-service identifier overrides.
/// </summary>
public class MemberConfigurableConnectorDTO
{
    /// <inheritdoc cref="Connector.Id"/>
    public required uint Id { get; set; }

    /// <inheritdoc cref="Connector.Name"/>
    public required string Name { get; set; }

    /// <inheritdoc cref="Connector.Type"/>
    public required ConnectorType Type { get; set; }
}

/// <summary>
/// Request DTO for creating a new <see cref="Connector"/>.
/// </summary>
public class PostConnectorDTO
{
    /// <inheritdoc cref="Connector.Name"/>
    [StringLength(100)]
    [Required(AllowEmptyStrings = false)]
    public required string Name { get; set; }

    /// <inheritdoc cref="Connector.Type"/>
    public required ConnectorType Type { get; set; }

    /// <inheritdoc cref="Connector.Enabled"/>
    public bool Enabled { get; set; } = false;

    /// <inheritdoc cref="Connector.DryRun"/>
    public bool DryRun { get; set; } = false;

    /// <inheritdoc cref="Connector.AllowMemberOverride"/>
    public bool AllowMemberOverride { get; set; } = true;

    /// <inheritdoc cref="Connector.ConfigurationJson"/>
    public string ConfigurationJson { get; set; } = "{}";
}

/// <summary>
/// Request DTO for updating an existing <see cref="Connector"/>.
/// Secret fields omitted or left blank in <see cref="ConfigurationJson"/> are preserved unless listed in <see cref="ClearSecrets"/>.
/// </summary>
public class UpdateConnectorDTO
{
    /// <inheritdoc cref="Connector.Name"/>
    [StringLength(100)]
    [Required(AllowEmptyStrings = false)]
    public required string Name { get; set; }

    /// <inheritdoc cref="Connector.Enabled"/>
    public required bool Enabled { get; set; }

    /// <inheritdoc cref="Connector.DryRun"/>
    public required bool DryRun { get; set; }

    /// <inheritdoc cref="Connector.AllowMemberOverride"/>
    public required bool AllowMemberOverride { get; set; }

    /// <inheritdoc cref="Connector.ConfigurationJson"/>
    public string ConfigurationJson { get; set; } = "{}";

    /// <summary>
    /// Optional list of secret field names whose persisted values should be explicitly cleared.
    /// </summary>
    public List<string>? ClearSecrets { get; set; }
}

/// <summary>
/// Response DTO representing a <see cref="GroupConnectorConnection"/>.
/// </summary>
public class GroupConnectorConnectionResponseDTO
{
    /// <inheritdoc cref="GroupConnectorConnection.Id"/>
    public required uint Id { get; set; }

    /// <inheritdoc cref="GroupConnectorConnection.GroupId"/>
    public required uint GroupId { get; set; }

    /// <summary>
    /// Display name of the linked Tavern group.
    /// </summary>
    public required string GroupName { get; set; }

    /// <inheritdoc cref="GroupConnectorConnection.ConnectorId"/>
    public required uint ConnectorId { get; set; }

    /// <summary>
    /// Display name of the linked connector.
    /// </summary>
    public required string ConnectorName { get; set; }

    /// <summary>
    /// Provider type of the linked connector.
    /// </summary>
    public required ConnectorType ConnectorType { get; set; }

    /// <summary>
    /// Whether the linked connector is currently enabled.
    /// </summary>
    public required bool ConnectorEnabled { get; set; }

    /// <inheritdoc cref="GroupConnectorConnection.ExternalIdentifier"/>
    public required string ExternalIdentifier { get; set; }

    /// <inheritdoc cref="GroupConnectorConnection.MetadataJson"/>
    public string? MetadataJson { get; set; }

    /// <inheritdoc cref="GroupConnectorConnection.CreatedAt"/>
    public required DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Request DTO for linking a Tavern group to a connector.
/// </summary>
public class PostGroupConnectorConnectionDTO
{
    /// <inheritdoc cref="GroupConnectorConnection.GroupId"/>
    public required uint GroupId { get; set; }

    /// <inheritdoc cref="GroupConnectorConnection.ConnectorId"/>
    public required uint ConnectorId { get; set; }

    /// <inheritdoc cref="GroupConnectorConnection.ExternalIdentifier"/>
    [StringLength(255)]
    [Required(AllowEmptyStrings = false)]
    public required string ExternalIdentifier { get; set; }

    /// <inheritdoc cref="GroupConnectorConnection.MetadataJson"/>
    public string? MetadataJson { get; set; }

    /// <summary>
    /// When true and the connector is enabled, immediately enqueues a group reconciliation task after creation.
    /// Defaults to false to prevent unintentional destructive syncs on newly linked existing external groups.
    /// </summary>
    public bool SyncImmediately { get; set; } = false;
}

/// <summary>
/// Request DTO for updating an existing <see cref="GroupConnectorConnection"/>.
/// </summary>
public class UpdateGroupConnectorConnectionDTO
{
    /// <inheritdoc cref="GroupConnectorConnection.ExternalIdentifier"/>
    [StringLength(255)]
    [Required(AllowEmptyStrings = false)]
    public required string ExternalIdentifier { get; set; }

    /// <inheritdoc cref="GroupConnectorConnection.MetadataJson"/>
    public string? MetadataJson { get; set; }
}

/// <summary>
/// Response DTO representing a <see cref="MemberConnectorConnection"/>.
/// </summary>
public class MemberConnectorConnectionResponseDTO
{
    /// <inheritdoc cref="MemberConnectorConnection.Id"/>
    public required uint Id { get; set; }

    /// <inheritdoc cref="MemberConnectorConnection.MemberId"/>
    public required Guid MemberId { get; set; }

    /// <summary>
    /// Full name of the linked member.
    /// </summary>
    public required string MemberName { get; set; }

    /// <summary>
    /// Primary email address of the linked member.
    /// </summary>
    public required string MemberEmail { get; set; }

    /// <inheritdoc cref="MemberConnectorConnection.ConnectorId"/>
    public required uint ConnectorId { get; set; }

    /// <summary>
    /// Display name of the linked connector.
    /// </summary>
    public required string ConnectorName { get; set; }

    /// <summary>
    /// Provider type of the linked connector.
    /// </summary>
    public required ConnectorType ConnectorType { get; set; }

    /// <summary>
    /// Whether the linked connector is currently enabled.
    /// </summary>
    public required bool ConnectorEnabled { get; set; }

    /// <summary>
    /// Whether the linked connector allows members to self-manage their override.
    /// </summary>
    public required bool AllowMemberOverride { get; set; }

    /// <inheritdoc cref="MemberConnectorConnection.ExternalIdentifier"/>
    public string? ExternalIdentifier { get; set; }

    /// <inheritdoc cref="MemberConnectorConnection.ExternalAccountId"/>
    public string? ExternalAccountId { get; set; }

    /// <inheritdoc cref="MemberConnectorConnection.CreatedAt"/>
    public required DateTimeOffset CreatedAt { get; set; }

    /// <inheritdoc cref="MemberConnectorConnection.UpdatedAt"/>
    public required DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// Request DTO for creating a member connection / external identifier override for a connector.
/// </summary>
public class PostMemberConnectorConnectionDTO
{
    /// <inheritdoc cref="MemberConnectorConnection.MemberId"/>
    public required Guid MemberId { get; set; }

    /// <inheritdoc cref="MemberConnectorConnection.ConnectorId"/>
    public required uint ConnectorId { get; set; }

    /// <inheritdoc cref="MemberConnectorConnection.ExternalIdentifier"/>
    [StringLength(255)]
    public string? ExternalIdentifier { get; set; }
}

/// <summary>
/// Request DTO for updating a member connection's external identifier override.
/// </summary>
public class UpdateMemberConnectorConnectionDTO
{
    /// <inheritdoc cref="MemberConnectorConnection.ExternalIdentifier"/>
    [StringLength(255)]
    public string? ExternalIdentifier { get; set; }
}
