using Backend.Interfaces;
using Backend.Models.Domain;
using Google;
using Google.Apis.Admin.Directory.directory_v1;
using Google.Apis.Admin.Directory.directory_v1.Data;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Services;
using Polly;
using Polly.Retry;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Backend.Services.ConnectorServices;

/// <summary>
/// Google Workspace implementation of <see cref="IConnectorGroupSyncProvider"/> using the Google Admin Directory API v1.
/// Stateless across connector instances so multiple Google Workspace connectors can coexist independently.
/// </summary>
public class GoogleWorkspaceConnectorProvider : IConnectorGroupSyncProvider
{
    /// <summary>
    /// JSON property name for the redacted service account key JSON secret.
    /// </summary>
    public const string ServiceAccountKeyJsonSecretName = "serviceAccountKeyJson";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly Regex EmailRegex = new(
        @"^[a-zA-Z0-9!#$%&'*+/=?^_`{|}~.-]+@[a-zA-Z0-9-]+(\.[a-zA-Z0-9-]+)+$",
        RegexOptions.Compiled);

    private readonly ILogger<GoogleWorkspaceConnectorProvider> _logger;
    private readonly Func<GoogleWorkspaceConnectorConfig, DirectoryService>? _directoryServiceFactory;
    private readonly ResiliencePipeline _retryPipeline;

    /// <inheritdoc />
    public ConnectorType Type => ConnectorType.GoogleWorkspace;

    /// <inheritdoc />
    public string DisplayName => "Google Workspace";

    /// <inheritdoc />
    public IReadOnlyCollection<ConnectorCapability> Capabilities { get; } = [ConnectorCapability.GroupSync];

    /// <summary>
    /// Initializes a new instance of <see cref="GoogleWorkspaceConnectorProvider"/>.
    /// </summary>
    /// <param name="logger">Logger instance.</param>
    /// <param name="directoryServiceFactory">Optional factory for creating a <see cref="DirectoryService"/> (primarily for unit testing).</param>
    public GoogleWorkspaceConnectorProvider(
        ILogger<GoogleWorkspaceConnectorProvider> logger,
        Func<GoogleWorkspaceConnectorConfig, DirectoryService>? directoryServiceFactory = null)
    {
        _logger = logger;
        _directoryServiceFactory = directoryServiceFactory;

        _retryPipeline = new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = new PredicateBuilder().Handle<GoogleApiException>(ex =>
                    ex.HttpStatusCode == HttpStatusCode.TooManyRequests ||
                    (ex.HttpStatusCode == HttpStatusCode.Forbidden &&
                     ex.Error?.Errors?.Any(e => e.Reason == "quotaExceeded" || e.Reason == "rateLimitExceeded") == true)),
                MaxRetryAttempts = 3,
                Delay = TimeSpan.FromSeconds(2),
                BackoffType = DelayBackoffType.Exponential
            })
            .Build();
    }

    /// <inheritdoc />
    public string ValidateAndNormalizeConfiguration(string configurationJson, bool enabled)
    {
        var config = DeserializeConfig(configurationJson);

        config.ImpersonatedAdminEmail = config.ImpersonatedAdminEmail?.Trim() ?? string.Empty;
        config.ServiceAccountKeyPath = string.IsNullOrWhiteSpace(config.ServiceAccountKeyPath)
            ? null
            : config.ServiceAccountKeyPath.Trim();
        config.ServiceAccountKeyJson = string.IsNullOrWhiteSpace(config.ServiceAccountKeyJson)
            ? null
            : config.ServiceAccountKeyJson.Trim();

        if (!string.IsNullOrEmpty(config.ImpersonatedAdminEmail) && !EmailRegex.IsMatch(config.ImpersonatedAdminEmail))
        {
            throw new ArgumentException("Impersonated admin email is not a valid email address.");
        }

        if (config.ServiceAccountKeyJson != null)
        {
            try
            {
                using var doc = JsonDocument.Parse(config.ServiceAccountKeyJson);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    throw new ArgumentException("Service account key JSON must be a valid JSON object.");
                }
            }
            catch (JsonException)
            {
                throw new ArgumentException("Service account key JSON is not valid JSON.");
            }
        }

        if (enabled)
        {
            if (string.IsNullOrWhiteSpace(config.ImpersonatedAdminEmail))
            {
                throw new ArgumentException("Impersonated admin email is required when the Google Workspace connector is enabled.");
            }

            if (string.IsNullOrWhiteSpace(config.ServiceAccountKeyPath) && string.IsNullOrWhiteSpace(config.ServiceAccountKeyJson))
            {
                throw new ArgumentException("Provide either a service account key JSON or key path before enabling the Google Workspace connector.");
            }
        }

        return JsonSerializer.Serialize(config, SerializerOptions);
    }

    /// <inheritdoc />
    public (string SanitizedJson, IReadOnlyList<string> ConfiguredSecrets) SanitizeConfigurationForResponse(string configurationJson)
    {
        var config = DeserializeConfig(configurationJson);
        var configuredSecrets = new List<string>();

        if (!string.IsNullOrWhiteSpace(config.ServiceAccountKeyJson))
        {
            configuredSecrets.Add(ServiceAccountKeyJsonSecretName);
            config.ServiceAccountKeyJson = null;
        }

        return (JsonSerializer.Serialize(config, SerializerOptions), configuredSecrets);
    }

    /// <inheritdoc />
    public string MergeConfigurationSecrets(string existingConfigurationJson, string incomingConfigurationJson, IReadOnlyCollection<string>? clearSecrets = null)
    {
        var existing = DeserializeConfig(existingConfigurationJson);
        var incoming = DeserializeConfig(incomingConfigurationJson);

        bool shouldClearKeyJson = clearSecrets?.Contains(ServiceAccountKeyJsonSecretName, StringComparer.OrdinalIgnoreCase) == true;

        if (shouldClearKeyJson)
        {
            incoming.ServiceAccountKeyJson = null;
        }
        else if (string.IsNullOrWhiteSpace(incoming.ServiceAccountKeyJson))
        {
            incoming.ServiceAccountKeyJson = existing.ServiceAccountKeyJson;
        }

        return JsonSerializer.Serialize(incoming, SerializerOptions);
    }

    /// <inheritdoc />
    public string ValidateAndNormalizeGroupIdentifier(string externalIdentifier)
    {
        var normalized = externalIdentifier?.Trim();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > 255 || !EmailRegex.IsMatch(normalized))
        {
            throw new ArgumentException("Google Workspace group identifier must be a valid email address.");
        }

        return normalized.ToLowerInvariant();
    }

    /// <inheritdoc />
    public string? ValidateAndNormalizeMemberIdentifier(string? externalIdentifier)
    {
        if (string.IsNullOrWhiteSpace(externalIdentifier))
        {
            return null;
        }

        var normalized = externalIdentifier.Trim();
        if (normalized.Length > 255 || !EmailRegex.IsMatch(normalized))
        {
            throw new ArgumentException("Google Workspace member identifier must be a valid email address.");
        }

        return normalized.ToLowerInvariant();
    }

    /// <inheritdoc />
    public async Task AddGroupMemberAsync(Connector connector, string externalGroupIdentifier, string memberIdentifier, CancellationToken ct = default)
    {
        if (!connector.Enabled)
        {
            _logger.LogInformation("Connector {ConnectorName} ({ConnectorId}) is disabled; skipping AddGroupMember for {MemberIdentifier} in {GroupIdentifier}.",
                connector.Name, connector.Id, memberIdentifier, externalGroupIdentifier);
            return;
        }

        if (connector.DryRun)
        {
            _logger.LogInformation("[DryRun] Connector {ConnectorName}: Would add member {MemberIdentifier} to Google Workspace group {GroupIdentifier}.",
                connector.Name, memberIdentifier, externalGroupIdentifier);
            return;
        }

        var config = DeserializeConfig(connector.ConfigurationJson);
        var (service, ownsService) = CreateDirectoryService(config);

        try
        {
            await AddGroupMemberWithServiceAsync(service, connector, externalGroupIdentifier, memberIdentifier, ct);
        }
        finally
        {
            if (ownsService)
            {
                service.Dispose();
            }
        }
    }

    /// <inheritdoc />
    public async Task RemoveGroupMemberAsync(Connector connector, string externalGroupIdentifier, string memberIdentifier, CancellationToken ct = default)
    {
        if (!connector.Enabled)
        {
            _logger.LogInformation("Connector {ConnectorName} ({ConnectorId}) is disabled; skipping RemoveGroupMember for {MemberIdentifier} in {GroupIdentifier}.",
                connector.Name, connector.Id, memberIdentifier, externalGroupIdentifier);
            return;
        }

        if (connector.DryRun)
        {
            _logger.LogInformation("[DryRun] Connector {ConnectorName}: Would remove member {MemberIdentifier} from Google Workspace group {GroupIdentifier}.",
                connector.Name, memberIdentifier, externalGroupIdentifier);
            return;
        }

        var config = DeserializeConfig(connector.ConfigurationJson);
        var (service, ownsService) = CreateDirectoryService(config);

        try
        {
            await RemoveGroupMemberWithServiceAsync(service, connector, externalGroupIdentifier, memberIdentifier, ct);
        }
        finally
        {
            if (ownsService)
            {
                service.Dispose();
            }
        }
    }

    /// <inheritdoc />
    public async Task<GroupReconciliationResult> ReconcileGroupAsync(Connector connector, string externalGroupIdentifier, IReadOnlyCollection<string> expectedMemberIdentifiers, CancellationToken ct = default)
    {
        if (!connector.Enabled)
        {
            _logger.LogInformation("Connector {ConnectorName} ({ConnectorId}) is disabled; skipping ReconcileGroup for {GroupIdentifier}.",
                connector.Name, connector.Id, externalGroupIdentifier);
            return new GroupReconciliationResult(externalGroupIdentifier, 0, 0, 0, [], [], connector.DryRun);
        }

        var config = DeserializeConfig(connector.ConfigurationJson);
        var (service, ownsService) = CreateDirectoryService(config);

        try
        {
            // 1. Fetch all existing members via pagination
            var existingMembers = new List<Google.Apis.Admin.Directory.directory_v1.Data.Member>();
            string? pageToken = null;

            try
            {
                do
                {
                    var listRequest = service.Members.List(externalGroupIdentifier);
                    listRequest.PageToken = pageToken;

                    var response = await _retryPipeline.ExecuteAsync(async state =>
                    {
                        return await listRequest.ExecuteAsync(state);
                    }, ct);

                    if (response.MembersValue != null)
                    {
                        existingMembers.AddRange(response.MembersValue);
                    }

                    pageToken = response.NextPageToken;
                } while (!string.IsNullOrEmpty(pageToken));
            }
            catch (GoogleApiException ex) when (ex.HttpStatusCode == HttpStatusCode.BadRequest ||
                                                ex.HttpStatusCode == HttpStatusCode.NotFound)
            {
                throw new NonRetriableConnectorException(
                    $"Cannot reconcile Google Workspace group {externalGroupIdentifier} ({ex.HttpStatusCode}).", ex);
            }

            // 2. Identify owners and current members (owners are protected and never removed)
            var ownerEmails = existingMembers
                .Where(m => string.Equals(m.Role, "OWNER", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(m.Email))
                .Select(m => m.Email.Trim().ToLowerInvariant())
                .ToHashSet();

            var currentNonOwnerEmails = existingMembers
                .Where(m => !string.Equals(m.Role, "OWNER", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(m.Email))
                .Select(m => m.Email.Trim().ToLowerInvariant())
                .ToHashSet();

            var normalizedExpected = expectedMemberIdentifiers
                .Where(e => !string.IsNullOrWhiteSpace(e))
                .Select(e => e.Trim().ToLowerInvariant())
                .ToHashSet();

            // 3. Compute diffs
            var toAdd = normalizedExpected
                .Except(currentNonOwnerEmails)
                .Except(ownerEmails)
                .ToList();

            var toRemove = currentNonOwnerEmails
                .Except(normalizedExpected)
                .ToList();

            int unchangedCount = normalizedExpected.Intersect(currentNonOwnerEmails).Count() +
                                 normalizedExpected.Intersect(ownerEmails).Count();

            _logger.LogInformation(
                "Reconciling Google Workspace group {GroupIdentifier} via connector {ConnectorName}: {ToAddCount} to add, {ToRemoveCount} to remove, {UnchangedCount} unchanged, {OwnerCount} owners preserved (DryRun: {DryRun}).",
                externalGroupIdentifier, connector.Name, toAdd.Count, toRemove.Count, unchangedCount, ownerEmails.Count, connector.DryRun);

            // 4. Apply changes
            foreach (var email in toAdd)
            {
                if (connector.DryRun)
                {
                    _logger.LogInformation("[DryRun] Connector {ConnectorName}: Would add member {MemberIdentifier} to Google Workspace group {GroupIdentifier}.",
                        connector.Name, email, externalGroupIdentifier);
                }
                else
                {
                    await AddGroupMemberWithServiceAsync(service, connector, externalGroupIdentifier, email, ct);
                }
            }

            foreach (var email in toRemove)
            {
                if (connector.DryRun)
                {
                    _logger.LogInformation("[DryRun] Connector {ConnectorName}: Would remove member {MemberIdentifier} from Google Workspace group {GroupIdentifier}.",
                        connector.Name, email, externalGroupIdentifier);
                }
                else
                {
                    await RemoveGroupMemberWithServiceAsync(service, connector, externalGroupIdentifier, email, ct);
                }
            }

            return new GroupReconciliationResult(
                externalGroupIdentifier,
                toAdd.Count,
                toRemove.Count,
                unchangedCount,
                toAdd,
                toRemove,
                connector.DryRun
            );
        }
        finally
        {
            if (ownsService)
            {
                service.Dispose();
            }
        }
    }

    private async Task AddGroupMemberWithServiceAsync(
        DirectoryService service,
        Connector connector,
        string externalGroupIdentifier,
        string memberIdentifier,
        CancellationToken ct)
    {
        try
        {
            var member = new Google.Apis.Admin.Directory.directory_v1.Data.Member
            {
                Email = memberIdentifier,
                Role = "MEMBER"
            };

            await _retryPipeline.ExecuteAsync(async state =>
            {
                return await service.Members.Insert(member, externalGroupIdentifier).ExecuteAsync(state);
            }, ct);

            _logger.LogInformation("Connector {ConnectorName}: Added member {MemberIdentifier} to Google Workspace group {GroupIdentifier}.",
                connector.Name, memberIdentifier, externalGroupIdentifier);
        }
        catch (GoogleApiException ex) when (ex.HttpStatusCode == HttpStatusCode.Conflict ||
                                            ex.Error?.Errors?.Any(e => e.Reason == "duplicate") == true)
        {
            _logger.LogInformation("Connector {ConnectorName}: Member {MemberIdentifier} is already in Google Workspace group {GroupIdentifier}; skipping.",
                connector.Name, memberIdentifier, externalGroupIdentifier);
        }
        catch (GoogleApiException ex) when (ex.HttpStatusCode == HttpStatusCode.BadRequest ||
                                            ex.HttpStatusCode == HttpStatusCode.NotFound)
        {
            throw new NonRetriableConnectorException(
                $"Cannot add member {memberIdentifier} to Google Workspace group {externalGroupIdentifier} ({ex.HttpStatusCode}).", ex);
        }
    }

    private async Task RemoveGroupMemberWithServiceAsync(
        DirectoryService service,
        Connector connector,
        string externalGroupIdentifier,
        string memberIdentifier,
        CancellationToken ct)
    {
        try
        {
            await _retryPipeline.ExecuteAsync(async state =>
            {
                return await service.Members.Delete(externalGroupIdentifier, memberIdentifier).ExecuteAsync(state);
            }, ct);

            _logger.LogInformation("Connector {ConnectorName}: Removed member {MemberIdentifier} from Google Workspace group {GroupIdentifier}.",
                connector.Name, memberIdentifier, externalGroupIdentifier);
        }
        catch (GoogleApiException ex) when (ex.HttpStatusCode == HttpStatusCode.NotFound ||
                                            ex.Error?.Errors?.Any(e => e.Reason == "notFound") == true)
        {
            _logger.LogInformation("Connector {ConnectorName}: Member {MemberIdentifier} not found in Google Workspace group {GroupIdentifier}; skipping removal.",
                connector.Name, memberIdentifier, externalGroupIdentifier);
        }
        catch (GoogleApiException ex) when (ex.HttpStatusCode == HttpStatusCode.BadRequest)
        {
            throw new NonRetriableConnectorException(
                $"Cannot remove member {memberIdentifier} from Google Workspace group {externalGroupIdentifier} ({ex.HttpStatusCode}).", ex);
        }
    }

    private static GoogleWorkspaceConnectorConfig DeserializeConfig(string? configurationJson)
    {
        if (string.IsNullOrWhiteSpace(configurationJson))
        {
            return new GoogleWorkspaceConnectorConfig();
        }

        try
        {
            return JsonSerializer.Deserialize<GoogleWorkspaceConnectorConfig>(configurationJson, SerializerOptions)
                   ?? new GoogleWorkspaceConnectorConfig();
        }
        catch (JsonException ex)
        {
            throw new ArgumentException("Invalid Google Workspace connector configuration JSON.", ex);
        }
    }

    private (DirectoryService Service, bool OwnsService) CreateDirectoryService(GoogleWorkspaceConnectorConfig config)
    {
        if (_directoryServiceFactory != null)
        {
            return (_directoryServiceFactory(config), false);
        }

#pragma warning disable CS0618 // Type or member is obsolete
        GoogleCredential credential;

        if (!string.IsNullOrWhiteSpace(config.ServiceAccountKeyPath) &&
            File.Exists(config.ServiceAccountKeyPath))
        {
            using var stream = File.OpenRead(config.ServiceAccountKeyPath);
            credential = GoogleCredential.FromStream(stream);
        }
        else if (!string.IsNullOrWhiteSpace(config.ServiceAccountKeyJson))
        {
            credential = GoogleCredential.FromJson(config.ServiceAccountKeyJson);
        }
        else
        {
            throw new InvalidOperationException(
                "Google Workspace connector service account key is not configured. Provide serviceAccountKeyPath or serviceAccountKeyJson.");
        }
#pragma warning restore CS0618

        credential = credential
            .CreateScoped([
                DirectoryService.ScopeConstants.AdminDirectoryGroup,
                DirectoryService.ScopeConstants.AdminDirectoryGroupMember
            ])
            .CreateWithUser(config.ImpersonatedAdminEmail);

        var service = new DirectoryService(new BaseClientService.Initializer
        {
            HttpClientInitializer = credential,
            ApplicationName = "Tavern"
        });

        return (service, true);
    }
}
