using Backend.Models.Domain;

namespace Backend.Interfaces;

/// <summary>
/// Result summary of an external group reconciliation performed by a connector provider.
/// </summary>
/// <param name="ExternalGroupIdentifier">The external group or collection identifier.</param>
/// <param name="AddedCount">Number of members added to the external group.</param>
/// <param name="RemovedCount">Number of members removed from the external group.</param>
/// <param name="UnchangedCount">Number of members whose membership was already in sync.</param>
/// <param name="AddedIdentifiers">List of member identifiers added.</param>
/// <param name="RemovedIdentifiers">List of member identifiers removed.</param>
/// <param name="DryRun">Whether the reconciliation was executed in dry-run mode.</param>
public record GroupReconciliationResult(
    string ExternalGroupIdentifier,
    int AddedCount,
    int RemovedCount,
    int UnchangedCount,
    IReadOnlyList<string> AddedIdentifiers,
    IReadOnlyList<string> RemovedIdentifiers,
    bool DryRun
);

/// <summary>
/// Descriptor containing member identity and group membership details passed to user-provisioning connectors.
/// </summary>
/// <param name="MemberId">The Tavern member's unique identifier.</param>
/// <param name="ExternalIdentifier">The member's effective external identifier (override if set, otherwise primary email).</param>
/// <param name="ExternalAccountId">The existing provider-assigned external account ID, if previously provisioned.</param>
/// <param name="FirstName">The member's first name.</param>
/// <param name="LastName">The member's last name.</param>
/// <param name="PrimaryEmail">The member's primary Tavern email address.</param>
/// <param name="ActiveGroupExternalIdentifiers">The external identifiers of all active groups linked to this connector that the member belongs to.</param>
public record ConnectorUserDescriptor(
    Guid MemberId,
    string ExternalIdentifier,
    string? ExternalAccountId,
    string FirstName,
    string LastName,
    string PrimaryEmail,
    IReadOnlyCollection<string> ActiveGroupExternalIdentifiers
);

/// <summary>
/// Base abstraction implemented by all external connector providers (e.g., Google Workspace, Vaultwarden).
/// </summary>
public interface IConnectorProvider
{
    /// <summary>
    /// The connector provider type handled by this implementation.
    /// </summary>
    ConnectorType Type { get; }

    /// <summary>
    /// Human-readable display name for this provider type (e.g., "Google Workspace").
    /// </summary>
    string DisplayName { get; }

    /// <summary>
    /// The set of synchronization and provisioning capabilities supported by this provider.
    /// </summary>
    IReadOnlyCollection<ConnectorCapability> Capabilities { get; }

    /// <summary>
    /// Validates and normalizes the provider-specific JSON configuration.
    /// </summary>
    /// <param name="configurationJson">Raw JSON configuration string supplied by the client.</param>
    /// <param name="enabled">Whether the connector is being saved in an enabled state.</param>
    /// <returns>Normalized JSON string ready for persistence.</returns>
    string ValidateAndNormalizeConfiguration(string configurationJson, bool enabled);

    /// <summary>
    /// Redacts secret fields from the persisted configuration JSON for safe API responses.
    /// </summary>
    /// <param name="configurationJson">The persisted JSON configuration string.</param>
    /// <returns>A tuple containing the sanitized JSON string and the list of secret field names currently populated.</returns>
    (string SanitizedJson, IReadOnlyList<string> ConfiguredSecrets) SanitizeConfigurationForResponse(string configurationJson);

    /// <summary>
    /// Merges incoming configuration updates with existing persisted secrets so omitted secret fields are preserved
    /// unless explicitly listed in <paramref name="clearSecrets"/>.
    /// </summary>
    /// <param name="existingConfigurationJson">Previously stored JSON configuration.</param>
    /// <param name="incomingConfigurationJson">Incoming JSON configuration update.</param>
    /// <param name="clearSecrets">Optional list of secret field names to explicitly clear.</param>
    /// <returns>Merged JSON configuration string.</returns>
    string MergeConfigurationSecrets(string existingConfigurationJson, string incomingConfigurationJson, IReadOnlyCollection<string>? clearSecrets = null);

    /// <summary>
    /// Validates and normalizes a group's external identifier for this provider (e.g., an email address for Google Workspace).
    /// </summary>
    /// <param name="externalIdentifier">The external group identifier to validate.</param>
    /// <returns>Normalized external group identifier.</returns>
    string ValidateAndNormalizeGroupIdentifier(string externalIdentifier);

    /// <summary>
    /// Validates and normalizes an optional member external identifier override for this provider.
    /// Blank or whitespace-only values normalize to <c>null</c>.
    /// </summary>
    /// <param name="externalIdentifier">The optional external member identifier.</param>
    /// <returns>Normalized external member identifier, or <c>null</c> when empty.</returns>
    string? ValidateAndNormalizeMemberIdentifier(string? externalIdentifier);
}

/// <summary>
/// Capability interface for connectors that synchronize Tavern group memberships with external groups or collections.
/// </summary>
public interface IConnectorGroupSyncProvider : IConnectorProvider
{
    /// <summary>
    /// Adds a member identifier to an external group or collection.
    /// </summary>
    /// <param name="connector">The configured connector instance.</param>
    /// <param name="externalGroupIdentifier">The target external group identifier.</param>
    /// <param name="memberIdentifier">The member's effective external identifier.</param>
    /// <param name="ct">Cancellation token.</param>
    Task AddGroupMemberAsync(Connector connector, string externalGroupIdentifier, string memberIdentifier, CancellationToken ct = default);

    /// <summary>
    /// Removes a member identifier from an external group or collection.
    /// </summary>
    /// <param name="connector">The configured connector instance.</param>
    /// <param name="externalGroupIdentifier">The target external group identifier.</param>
    /// <param name="memberIdentifier">The member's effective external identifier.</param>
    /// <param name="ct">Cancellation token.</param>
    Task RemoveGroupMemberAsync(Connector connector, string externalGroupIdentifier, string memberIdentifier, CancellationToken ct = default);

    /// <summary>
    /// Reconciles the external group membership against the expected set of active member identifiers.
    /// </summary>
    /// <param name="connector">The configured connector instance.</param>
    /// <param name="externalGroupIdentifier">The target external group identifier.</param>
    /// <param name="expectedMemberIdentifiers">Complete set of member identifiers expected in the group.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A summary of added, removed, and unchanged member counts.</returns>
    Task<GroupReconciliationResult> ReconcileGroupAsync(Connector connector, string externalGroupIdentifier, IReadOnlyCollection<string> expectedMemberIdentifiers, CancellationToken ct = default);
}

/// <summary>
/// Capability interface for connectors that provision, update, and deprovision external user accounts
/// (e.g., Vaultwarden organization members) based on active Tavern group memberships.
/// </summary>
public interface IConnectorUserProvisioningProvider : IConnectorProvider
{
    /// <summary>
    /// Idempotently ensures the member has an account or invitation in the external system.
    /// </summary>
    /// <param name="connector">The configured connector instance.</param>
    /// <param name="user">Descriptor of the Tavern member to provision.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The external account ID assigned or discovered by the provider, if any.</returns>
    Task<string?> ProvisionUserAsync(Connector connector, ConnectorUserDescriptor user, CancellationToken ct = default);

    /// <summary>
    /// Updates an already-provisioned user's external identity or attributes in the external system.
    /// </summary>
    /// <param name="connector">The configured connector instance.</param>
    /// <param name="user">Updated descriptor of the Tavern member.</param>
    /// <param name="previousExternalIdentifier">The member's previous external identifier, if changed.</param>
    /// <param name="ct">Cancellation token.</param>
    Task SyncUserAsync(Connector connector, ConnectorUserDescriptor user, string? previousExternalIdentifier, CancellationToken ct = default);

    /// <summary>
    /// Deprovisions or revokes the member's external account when they are no longer eligible.
    /// </summary>
    /// <param name="connector">The configured connector instance.</param>
    /// <param name="user">Descriptor of the Tavern member to deprovision.</param>
    /// <param name="ct">Cancellation token.</param>
    Task DeprovisionUserAsync(Connector connector, ConnectorUserDescriptor user, CancellationToken ct = default);
}

/// <summary>
/// Registry resolving registered <see cref="IConnectorProvider"/> implementations by <see cref="ConnectorType"/>.
/// </summary>
public interface IConnectorProviderRegistry
{
    /// <summary>
    /// Returns the provider registered for the given <paramref name="type"/>, throwing if none is registered.
    /// </summary>
    IConnectorProvider GetProvider(ConnectorType type);

    /// <summary>
    /// Returns all registered connector providers.
    /// </summary>
    IReadOnlyCollection<IConnectorProvider> GetAllProviders();

    /// <summary>
    /// Attempts to resolve a provider supporting <see cref="IConnectorGroupSyncProvider"/> for the given type.
    /// </summary>
    bool TryGetGroupSyncProvider(ConnectorType type, out IConnectorGroupSyncProvider? provider);

    /// <summary>
    /// Attempts to resolve a provider supporting <see cref="IConnectorUserProvisioningProvider"/> for the given type.
    /// </summary>
    bool TryGetUserProvisioningProvider(ConnectorType type, out IConnectorUserProvisioningProvider? provider);
}
