using Backend.Interfaces;
using Backend.Models.Domain;
using Backend.Services.ConnectorServices;
using Google.Apis.Admin.Directory.directory_v1;
using Google.Apis.Http;
using Google.Apis.Services;
using Microsoft.Extensions.Logging.Abstractions;
using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Backend.Tests.Services;

public class GoogleWorkspaceConnectorProviderTests
{
    private readonly GoogleWorkspaceConnectorProvider _provider =
        new(NullLogger<GoogleWorkspaceConnectorProvider>.Instance);

    [Fact]
    public void Properties_AndRegistry_WorkCorrectly()
    {
        Assert.Equal(ConnectorType.GoogleWorkspace, _provider.Type);
        Assert.Equal("Google Workspace", _provider.DisplayName);
        Assert.Contains(ConnectorCapability.GroupSync, _provider.Capabilities);

        var registry = new ConnectorProviderRegistry([_provider]);
        Assert.Same(_provider, registry.GetProvider(ConnectorType.GoogleWorkspace));
        Assert.Single(registry.GetAllProviders());
        Assert.True(registry.TryGetGroupSyncProvider(ConnectorType.GoogleWorkspace, out var groupProvider));
        Assert.Same(_provider, groupProvider);
        Assert.False(registry.TryGetUserProvisioningProvider(ConnectorType.GoogleWorkspace, out var userProvider));
        Assert.Null(userProvider);

        Assert.Throws<NotSupportedException>(() => registry.GetProvider((ConnectorType)999));
        Assert.False(registry.TryGetGroupSyncProvider((ConnectorType)999, out _));
    }

    [Fact]
    public void ValidateAndNormalizeConfiguration_CoversAllBranches()
    {
        var normalized = _provider.ValidateAndNormalizeConfiguration("{}", enabled: false);
        Assert.Contains("\"impersonatedAdminEmail\":\"\"", normalized);

        Assert.Contains("\"impersonatedAdminEmail\":\"\"", _provider.ValidateAndNormalizeConfiguration("", enabled: false));

        var validEnabled = _provider.ValidateAndNormalizeConfiguration(JsonSerializer.Serialize(new
        {
            impersonatedAdminEmail = "  admin@example.org ",
            serviceAccountKeyPath = " /secrets/sa.json ",
            serviceAccountKeyJson = " {\"type\":\"service_account\"} "
        }), enabled: true);
        Assert.Contains("admin@example.org", validEnabled);
        Assert.Contains("/secrets/sa.json", validEnabled);

        Assert.Throws<ArgumentException>(() => _provider.ValidateAndNormalizeConfiguration("{broken", enabled: false));
        Assert.Throws<ArgumentException>(() => _provider.ValidateAndNormalizeConfiguration(JsonSerializer.Serialize(new { serviceAccountKeyPath = "/secrets/key.json" }), enabled: true));
        Assert.Throws<ArgumentException>(() => _provider.ValidateAndNormalizeConfiguration(JsonSerializer.Serialize(new { impersonatedAdminEmail = "admin@example.org" }), enabled: true));
        Assert.Throws<ArgumentException>(() => _provider.ValidateAndNormalizeConfiguration(JsonSerializer.Serialize(new { impersonatedAdminEmail = "not-an-email" }), enabled: false));
        Assert.Throws<ArgumentException>(() => _provider.ValidateAndNormalizeConfiguration(JsonSerializer.Serialize(new { serviceAccountKeyJson = "{not-valid-json" }), enabled: false));
        Assert.Throws<ArgumentException>(() => _provider.ValidateAndNormalizeConfiguration(JsonSerializer.Serialize(new { serviceAccountKeyJson = "[]" }), enabled: false));
    }

    [Fact]
    public void SanitizeAndMergeSecrets_RedactsOnRead_PreservesOnBlankUpdate_AndClearsWhenRequested()
    {
        var raw = JsonSerializer.Serialize(new
        {
            impersonatedAdminEmail = "admin@example.org",
            serviceAccountKeyJson = "{\"type\":\"service_account\",\"private_key\":\"secret\"}"
        });

        var (sanitized, configuredSecrets) = _provider.SanitizeConfigurationForResponse(raw);
        Assert.Contains(GoogleWorkspaceConnectorProvider.ServiceAccountKeyJsonSecretName, configuredSecrets);
        Assert.DoesNotContain("secret", sanitized);

        var (sanitizedEmpty, emptySecrets) = _provider.SanitizeConfigurationForResponse("{}");
        Assert.Empty(emptySecrets);
        Assert.NotEmpty(sanitizedEmpty);

        var incomingUpdate = JsonSerializer.Serialize(new
        {
            impersonatedAdminEmail = "new-admin@example.org",
            serviceAccountKeyJson = ""
        });
        var merged = _provider.MergeConfigurationSecrets(raw, incomingUpdate);
        Assert.Contains("new-admin@example.org", merged);
        Assert.Contains("secret", merged);

        var cleared = _provider.MergeConfigurationSecrets(raw, incomingUpdate, [GoogleWorkspaceConnectorProvider.ServiceAccountKeyJsonSecretName]);
        Assert.DoesNotContain("secret", cleared);
    }

    [Theory]
    [InlineData("Committee@Example.ORG", "committee@example.org")]
    [InlineData("  board@svsticky.nl  ", "board@svsticky.nl")]
    public void ValidateAndNormalizeGroupIdentifier_ValidEmails_Normalizes(string input, string expected)
    {
        Assert.Equal(expected, _provider.ValidateAndNormalizeGroupIdentifier(input));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-email")]
    [InlineData("bad@localhost")]
    public void ValidateAndNormalizeGroupIdentifier_InvalidEmails_Throws(string input)
    {
        Assert.Throws<ArgumentException>(() => _provider.ValidateAndNormalizeGroupIdentifier(input));
    }

    [Fact]
    public void ValidateAndNormalizeMemberIdentifier_BlankNormalizesToNull_ValidNormalizesLower()
    {
        Assert.Null(_provider.ValidateAndNormalizeMemberIdentifier(null));
        Assert.Null(_provider.ValidateAndNormalizeMemberIdentifier("   "));
        Assert.Equal("user@example.org", _provider.ValidateAndNormalizeMemberIdentifier(" User@Example.ORG "));
        Assert.Throws<ArgumentException>(() => _provider.ValidateAndNormalizeMemberIdentifier("invalid"));
    }

    [Fact]
    public async Task AddAndRemoveGroupMemberAsync_DisabledAndDryRun_DoNotInvokeHttp()
    {
        int calls = 0;
        var provider = CreateProviderWithHandler(_ =>
        {
            calls++;
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var disabledConnector = new Connector { Name = "GWS", Type = ConnectorType.GoogleWorkspace, Enabled = false, DryRun = false };
        await provider.AddGroupMemberAsync(disabledConnector, "group@example.org", "user@example.org");
        await provider.RemoveGroupMemberAsync(disabledConnector, "group@example.org", "user@example.org");
        var disabledReconcile = await provider.ReconcileGroupAsync(disabledConnector, "group@example.org", ["user@example.org"]);
        Assert.Equal(0, disabledReconcile.AddedCount);
        Assert.Equal(0, calls);

        var dryRunConnector = new Connector { Name = "GWS", Type = ConnectorType.GoogleWorkspace, Enabled = true, DryRun = true };
        await provider.AddGroupMemberAsync(dryRunConnector, "group@example.org", "user@example.org");
        await provider.RemoveGroupMemberAsync(dryRunConnector, "group@example.org", "user@example.org");
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task AddGroupMemberAsync_MissingCredentials_ThrowsInvalidOperationException()
    {
        var connector = new Connector { Name = "GWS", Type = ConnectorType.GoogleWorkspace, Enabled = true, DryRun = false, ConfigurationJson = "{}" };
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _provider.AddGroupMemberAsync(connector, "group@example.org", "user@example.org"));
    }

    [Fact]
    public async Task AddGroupMemberAsync_ConflictDuplicate_IsIgnoredIdempotently()
    {
        var provider = CreateProviderWithHandler(_ => new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = new StringContent("{\"error\":{\"code\":409,\"message\":\"Member already exists\",\"errors\":[{\"reason\":\"duplicate\"}]}}", Encoding.UTF8, "application/json")
        });

        var connector = new Connector { Name = "GWS", Type = ConnectorType.GoogleWorkspace, Enabled = true, DryRun = false };
        await provider.AddGroupMemberAsync(connector, "group@example.org", "user@example.org");
    }

    [Fact]
    public async Task AddGroupMemberAsync_NotFoundGroup_ThrowsNonRetriable()
    {
        var provider = CreateProviderWithHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("{\"error\":{\"code\":404,\"message\":\"Resource Not Found: groupKey\"}}", Encoding.UTF8, "application/json")
        });

        var connector = new Connector { Name = "GWS", Type = ConnectorType.GoogleWorkspace, Enabled = true, DryRun = false };
        await Assert.ThrowsAsync<NonRetriableConnectorException>(() =>
            provider.AddGroupMemberAsync(connector, "missing@example.org", "user@example.org"));
    }

    [Fact]
    public async Task RemoveGroupMemberAsync_SuccessNotFoundAndBadRequest_HandledCorrectly()
    {
        var okProvider = CreateProviderWithHandler(_ => new HttpResponseMessage(HttpStatusCode.NoContent));
        var connector = new Connector { Name = "GWS", Type = ConnectorType.GoogleWorkspace, Enabled = true, DryRun = false };
        await okProvider.RemoveGroupMemberAsync(connector, "group@example.org", "user@example.org");

        var notFoundProvider = CreateProviderWithHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("{\"error\":{\"code\":404,\"message\":\"Not Found\",\"errors\":[{\"reason\":\"notFound\"}]}}", Encoding.UTF8, "application/json")
        });
        await notFoundProvider.RemoveGroupMemberAsync(connector, "group@example.org", "user@example.org");

        var badReqProvider = CreateProviderWithHandler(_ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("{\"error\":{\"code\":400,\"message\":\"Bad Request\"}}", Encoding.UTF8, "application/json")
        });
        await Assert.ThrowsAsync<NonRetriableConnectorException>(() =>
            badReqProvider.RemoveGroupMemberAsync(connector, "group@example.org", "user@example.org"));
    }

    [Fact]
    public async Task ReconcileGroupAsync_PreservesOwners_SupportsDryRun_AndHandlesNotFound()
    {
        int mutationCalls = 0;
        var dryRunProvider = CreateProviderWithHandler(req =>
        {
            if (req.Method == HttpMethod.Get)
            {
                var listPayload = JsonSerializer.Serialize(new
                {
                    members = new[]
                    {
                        new { email = "owner@example.org", role = "OWNER" },
                        new { email = "keep@example.org", role = "MEMBER" },
                        new { email = "remove@example.org", role = "MEMBER" }
                    }
                });
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(listPayload, Encoding.UTF8, "application/json")
                };
            }

            mutationCalls++;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            };
        });

        var dryRunConnector = new Connector { Name = "GWS", Type = ConnectorType.GoogleWorkspace, Enabled = true, DryRun = true };
        var dryResult = await dryRunProvider.ReconcileGroupAsync(dryRunConnector, "committee@example.org", ["keep@example.org", "add@example.org"]);
        Assert.True(dryResult.DryRun);
        Assert.Equal(1, dryResult.AddedCount);
        Assert.Equal(1, dryResult.RemovedCount);
        Assert.Equal(0, mutationCalls);

        var liveConnector = new Connector { Name = "GWS", Type = ConnectorType.GoogleWorkspace, Enabled = true, DryRun = false };
        var liveResult = await dryRunProvider.ReconcileGroupAsync(liveConnector, "committee@example.org", ["keep@example.org", "add@example.org"]);
        Assert.False(liveResult.DryRun);
        Assert.Equal(2, mutationCalls);
        Assert.DoesNotContain("owner@example.org", liveResult.RemovedIdentifiers);

        var notFoundProvider = CreateProviderWithHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("{\"error\":{\"code\":404,\"message\":\"Not Found\"}}", Encoding.UTF8, "application/json")
        });
        await Assert.ThrowsAsync<NonRetriableConnectorException>(() =>
            notFoundProvider.ReconcileGroupAsync(liveConnector, "missing@example.org", ["a@example.org"]));
    }

    private static GoogleWorkspaceConnectorProvider CreateProviderWithHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        var handler = new StubHttpMessageHandler(responder);
        var directoryService = new DirectoryService(new BaseClientService.Initializer
        {
            HttpClientFactory = new StubHttpClientFactory(handler),
            ApplicationName = "TavernTest"
        });

        return new GoogleWorkspaceConnectorProvider(
            NullLogger<GoogleWorkspaceConnectorProvider>.Instance,
            _ => directoryService);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    private sealed class StubHttpClientFactory(HttpMessageHandler innerHandler) : HttpClientFactory
    {
        protected override HttpMessageHandler CreateHandler(CreateHttpClientArgs args) => innerHandler;
    }
}
