#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor => Will be saturated by EFCore
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using System.ComponentModel.DataAnnotations;

namespace Backend.Models.Domain;

/// <summary>
/// Links a Tavern <see cref="Member"/> to a configured <see cref="Connector"/>, storing an optional
/// external identity override (e.g., alternate email) and/or provider-assigned account identifier.
/// </summary>
[PrimaryKey(nameof(Id))]
public class MemberConnectorConnection
{
    /// <summary>
    /// The unique identifier of this member connection.
    /// </summary>
    public uint Id { get; set; }

    /// <summary>
    /// The ID of the Tavern member.
    /// </summary>
    public Guid MemberId { get; set; }

    /// <summary>
    /// Navigation property to the Tavern member.
    /// </summary>
    [JsonIgnore]
    public virtual Member Member { get; set; }

    /// <summary>
    /// The ID of the target connector.
    /// </summary>
    public uint ConnectorId { get; set; }

    /// <summary>
    /// Navigation property to the target connector.
    /// </summary>
    [JsonIgnore]
    public virtual Connector Connector { get; set; }

    /// <summary>
    /// Optional override external identifier (e.g., alternate email address) for this member on this connector.
    /// When null or empty, the member's primary <see cref="Member.Email"/> is used.
    /// </summary>
    [StringLength(255)]
    public string? ExternalIdentifier { get; set; }

    /// <summary>
    /// Optional provider-assigned external user/account identifier populated by user-provisioning connectors.
    /// </summary>
    [StringLength(255)]
    public string? ExternalAccountId { get; set; }

    /// <summary>
    /// Optional provider-specific per-member metadata serialized as JSON (stored as jsonb).
    /// </summary>
    public string? MetadataJson { get; set; }

    /// <summary>
    /// UTC timestamp when this member connection was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// UTC timestamp when this member connection was last updated.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
