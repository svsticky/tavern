#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor => Will be saturated by EFCore
using Newtonsoft.Json;

namespace Backend.Models.Domain;

/// <summary>
/// Identifies which operation a connector outbox task should perform.
/// </summary>
public enum ConnectorOutboxTaskType
{
    /// <summary>
    /// Add a member to an external group/collection.
    /// </summary>
    AddGroupMember,

    /// <summary>
    /// Remove a member from an external group/collection.
    /// </summary>
    RemoveGroupMember,

    /// <summary>
    /// Migrate a member's external identifier within an external group/collection.
    /// </summary>
    MigrateGroupMember,

    /// <summary>
    /// Fully reconcile an external group/collection against active Tavern members for the current association year.
    /// </summary>
    ReconcileGroup,

    /// <summary>
    /// Provision or invite a member account in an external system.
    /// </summary>
    ProvisionUser,

    /// <summary>
    /// Deprovision or revoke a member account in an external system.
    /// </summary>
    DeprovisionUser,

    /// <summary>
    /// Synchronize updated member identity or attributes in an external system.
    /// </summary>
    SyncUser
}

/// <summary>
/// Represents a transactional outbox task for external connector synchronization and user provisioning operations.
/// </summary>
public class ConnectorOutboxTask
{
    /// <summary>
    /// The unique identifier for the outbox task.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// The ID of the connector that should execute this task.
    /// </summary>
    public uint ConnectorId { get; set; }

    /// <summary>
    /// Navigation property to the target connector.
    /// </summary>
    [JsonIgnore]
    public virtual Connector Connector { get; set; }

    /// <summary>
    /// The type of connector operation this task should perform.
    /// </summary>
    public required ConnectorOutboxTaskType TaskType { get; set; }

    /// <summary>
    /// Optional Tavern group ID associated with this task (used for reconciliation and auditing).
    /// </summary>
    public uint? GroupId { get; set; }

    /// <summary>
    /// Optional <see cref="GroupConnectorConnection"/> ID associated with this task.
    /// </summary>
    public uint? GroupConnectionId { get; set; }

    /// <summary>
    /// Optional Tavern member ID associated with this task (used for user provisioning and auditing).
    /// </summary>
    public Guid? MemberId { get; set; }

    /// <summary>
    /// The target external group or collection identifier (e.g., Google Group email).
    /// </summary>
    public string? ExternalGroupIdentifier { get; set; }

    /// <summary>
    /// The member's effective external identifier (e.g., email address).
    /// </summary>
    public string? ExternalMemberIdentifier { get; set; }

    /// <summary>
    /// The member's previous external identifier, set for migration or user sync tasks.
    /// </summary>
    public string? OldExternalMemberIdentifier { get; set; }

    /// <summary>
    /// The timestamp indicating when the outbox task was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// The timestamp indicating when this task is eligible for its next processing attempt.
    /// </summary>
    public DateTimeOffset NextAttemptAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// The number of times this outbox task has been retried.
    /// </summary>
    public int RetryCount { get; set; } = 0;
}
