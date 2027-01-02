#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor => Will be saturated by EFCore
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using System.ComponentModel.DataAnnotations;

namespace Backend.Models.Domain;

/// <summary>
/// Identifies the external service provider implementation for a <see cref="Connector"/>.
/// </summary>
public enum ConnectorType
{
    /// <summary>
    /// Google Workspace Admin Directory API v1 group membership synchronization.
    /// </summary>
    GoogleWorkspace
}

/// <summary>
/// Describes a synchronization or provisioning capability supported by a connector provider.
/// </summary>
public enum ConnectorCapability
{
    /// <summary>
    /// Supports synchronizing Tavern group memberships with an external group or collection.
    /// </summary>
    GroupSync,

    /// <summary>
    /// Supports provisioning, updating, and deprovisioning external user accounts based on group membership.
    /// </summary>
    UserProvisioning
}

/// <summary>
/// Represents a configured external connector instance (e.g., Google Workspace, Vaultwarden)
/// that synchronizes Tavern groups and/or provisions user accounts.
/// </summary>
[PrimaryKey(nameof(Id))]
public class Connector
{
    /// <summary>
    /// The unique identifier of the connector.
    /// </summary>
    public uint Id { get; set; }

    /// <summary>
    /// Human-readable display name for this connector instance (e.g., "Sticky Google Workspace").
    /// </summary>
    [StringLength(100)]
    [Required(AllowEmptyStrings = false)]
    public required string Name { get; set; }

    /// <summary>
    /// The external provider implementation backing this connector.
    /// </summary>
    public ConnectorType Type { get; set; }

    /// <summary>
    /// Whether this connector is actively processing and enqueuing synchronization tasks.
    /// </summary>
    public bool Enabled { get; set; } = false;

    /// <summary>
    /// When true, remote operations are simulated and logged as [DryRun] without mutating external systems.
    /// </summary>
    public bool DryRun { get; set; } = false;

    /// <summary>
    /// Whether regular members may configure their own external identifier override for this connector on their account page.
    /// </summary>
    public bool AllowMemberOverride { get; set; } = true;

    /// <summary>
    /// Provider-specific configuration serialized as JSON (stored as jsonb in PostgreSQL).
    /// </summary>
    [Required]
    public string ConfigurationJson { get; set; } = "{}";

    /// <summary>
    /// UTC timestamp when the connector was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// UTC timestamp when the connector was last updated.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Group connections bound to this connector.
    /// </summary>
    [JsonIgnore]
    public virtual ICollection<GroupConnectorConnection> GroupConnections { get; set; } = new List<GroupConnectorConnection>();

    /// <summary>
    /// Member connections and overrides bound to this connector.
    /// </summary>
    [JsonIgnore]
    public virtual ICollection<MemberConnectorConnection> MemberConnections { get; set; } = new List<MemberConnectorConnection>();

    /// <summary>
    /// Outbox tasks queued for this connector.
    /// </summary>
    [JsonIgnore]
    public virtual ICollection<ConnectorOutboxTask> OutboxTasks { get; set; } = new List<ConnectorOutboxTask>();
}
