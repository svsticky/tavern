using Backend.Interfaces;
using Backend.Models.Domain;

namespace Backend.Services.ConnectorServices;

/// <summary>
/// Default implementation of <see cref="IConnectorProviderRegistry"/> backed by DI-registered <see cref="IConnectorProvider"/> instances.
/// </summary>
public class ConnectorProviderRegistry : IConnectorProviderRegistry
{
    private readonly Dictionary<ConnectorType, IConnectorProvider> _providers;

    /// <summary>
    /// Initializes a new instance of <see cref="ConnectorProviderRegistry"/>.
    /// </summary>
    /// <param name="providers">All registered connector providers.</param>
    public ConnectorProviderRegistry(IEnumerable<IConnectorProvider> providers)
    {
        _providers = providers.ToDictionary(p => p.Type);
    }

    /// <inheritdoc />
    public IConnectorProvider GetProvider(ConnectorType type)
    {
        if (_providers.TryGetValue(type, out var provider))
        {
            return provider;
        }

        throw new NotSupportedException($"Unsupported connector type: '{type}'.");
    }

    /// <inheritdoc />
    public IReadOnlyCollection<IConnectorProvider> GetAllProviders() => _providers.Values.ToList();

    /// <inheritdoc />
    public bool TryGetGroupSyncProvider(ConnectorType type, out IConnectorGroupSyncProvider? provider)
    {
        if (_providers.TryGetValue(type, out var baseProvider) && baseProvider is IConnectorGroupSyncProvider groupSyncProvider)
        {
            provider = groupSyncProvider;
            return true;
        }

        provider = null;
        return false;
    }

    /// <inheritdoc />
    public bool TryGetUserProvisioningProvider(ConnectorType type, out IConnectorUserProvisioningProvider? provider)
    {
        if (_providers.TryGetValue(type, out var baseProvider) && baseProvider is IConnectorUserProvisioningProvider userProvisioningProvider)
        {
            provider = userProvisioningProvider;
            return true;
        }

        provider = null;
        return false;
    }
}
