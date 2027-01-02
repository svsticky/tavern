#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor => Will be saturated by EFCore
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using System.ComponentModel.DataAnnotations;

namespace Backend.Models.Domain;

/// <summary>
/// Links a Tavern <see cref="Group"/> to a configured <see cref="Connector"/> using a provider-specific external identifier.
/// </summary>
[PrimaryKey(nameof(Id))]
public class GroupConnectorConnection
{
    /// <summary>
    /// The unique identifier of this group connection.
    /// </summary>
    public uint Id { get; set; }

    /// <summary>
    /// The ID of the Tavern group linked to the connector.
    /// </summary>
    public uint GroupId { get; set; }

    /// <summary>
    /// Navigation property to the linked Tavern group.
    /// </summary>
    [JsonIgnore]
    public virtual Group Group { get; set; }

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
    /// Provider-specific external group identifier (e.g., Google Group email address or Vaultwarden collection ID).
    /// </summary>
    [StringLength(255)]
    [Required(AllowEmptyStrings = false)]
    public required string ExternalIdentifier { get; set; }

    /// <summary>
    /// Optional provider-specific per-group metadata serialized as JSON (stored as jsonb).
    /// </summary>
    public string? MetadataJson { get; set; }

    /// <summary>
    /// UTC timestamp when this group connection was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
