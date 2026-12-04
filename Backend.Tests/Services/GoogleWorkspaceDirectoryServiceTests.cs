using Backend.Database;
using Backend.Interfaces;
using Backend.Services.DirectoryServices;
using Google.Apis.Admin.Directory.directory_v1;
using Google.Apis.Http;
using Google.Apis.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Net;
using System.Text;
using Xunit;

namespace Backend.Tests.Services;

public class GoogleWorkspaceDirectoryServiceTests
{
    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Uri, string? Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content != null ? await request.Content.ReadAsStringAsync(cancellationToken) : null;
            Requests.Add((request.Method, request.RequestUri?.ToString() ?? string.Empty, body));
            return responder(request);
        }
    }

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : HttpClientFactory
    {
        protected override HttpMessageHandler CreateHandler(CreateHttpClientArgs args) => handler;
    }

    private static DirectoryService CreateFakeDirectoryService(HttpMessageHandler handler) =>
        new(new BaseClientService.Initializer
        {
            HttpClientFactory = new StubHttpClientFactory(handler),
            ApplicationName = "Tavern-Tests"
        });

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string json) =>
        new(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    [Fact]
    public void ProviderName_IsGoogleWorkspace()
    {
        using var service = new GoogleWorkspaceDirectoryService(
            new DirectoryOptions { Enabled = false },
            NullLogger<GoogleWorkspaceDirectoryService>.Instance);

        Assert.Equal("GoogleWorkspace", service.ProviderName);
    }

    [Fact]
    public async Task AddMemberAsync_ReturnsEarly_WhenDisabled()
    {
        using var service = new GoogleWorkspaceDirectoryService(
            new DirectoryOptions { Enabled = false },
            NullLogger<GoogleWorkspaceDirectoryService>.Instance);

        await service.AddMemberAsync("group@example.org", "member@example.org");
    }

    [Fact]
    public async Task AddMemberAsync_ReturnsEarly_WhenDryRun()
    {
        var handler = new StubHttpMessageHandler(_ => throw new InvalidOperationException("Should not hit API in dry-run"));
        using var directoryService = CreateFakeDirectoryService(handler);
        using var service = new GoogleWorkspaceDirectoryService(
            new DirectoryOptions { Enabled = true, DryRun = true },
            NullLogger<GoogleWorkspaceDirectoryService>.Instance,
            directoryService);

        await service.AddMemberAsync("group@example.org", "member@example.org");

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AddMemberAsync_InsertsMember_AndIgnoresConflict()
    {
        var callCount = 0;
        var handler = new StubHttpMessageHandler(_ =>
        {
            callCount++;
            return callCount == 1
                ? JsonResponse(HttpStatusCode.OK, "{\"email\":\"member@example.org\",\"role\":\"MEMBER\"}")
                : JsonResponse(HttpStatusCode.Conflict, "{\"error\":{\"code\":409,\"message\":\"Member already exists\",\"errors\":[{\"reason\":\"duplicate\"}]}}");
        });
        using var directoryService = CreateFakeDirectoryService(handler);
        using var service = new GoogleWorkspaceDirectoryService(
            new DirectoryOptions { Enabled = true },
            NullLogger<GoogleWorkspaceDirectoryService>.Instance,
            directoryService);

        await service.AddMemberAsync("group@example.org", "member@example.org");
        await service.AddMemberAsync("group@example.org", "member@example.org");

        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, r => Assert.Equal(HttpMethod.Post, r.Method));
    }

    [Fact]
    public async Task AddMemberAsync_ThrowsNonRetriable_OnNotFound()
    {
        var handler = new StubHttpMessageHandler(_ =>
            JsonResponse(HttpStatusCode.NotFound, "{\"error\":{\"code\":404,\"message\":\"Group not found\"}}"));
        using var directoryService = CreateFakeDirectoryService(handler);
        using var service = new GoogleWorkspaceDirectoryService(
            new DirectoryOptions { Enabled = true },
            NullLogger<GoogleWorkspaceDirectoryService>.Instance,
            directoryService);

        await Assert.ThrowsAsync<NonRetriableDirectoryException>(() =>
            service.AddMemberAsync("missing@example.org", "member@example.org"));
    }

    [Fact]
    public async Task RemoveMemberAsync_ReturnsEarly_WhenDisabledOrDryRun()
    {
        var handler = new StubHttpMessageHandler(_ => throw new InvalidOperationException("Should not hit API"));
        using var directoryService = CreateFakeDirectoryService(handler);

        using var disabled = new GoogleWorkspaceDirectoryService(
            new DirectoryOptions { Enabled = false },
            NullLogger<GoogleWorkspaceDirectoryService>.Instance,
            directoryService);
        await disabled.RemoveMemberAsync("group@example.org", "member@example.org");

        using var dryRun = new GoogleWorkspaceDirectoryService(
            new DirectoryOptions { Enabled = true, DryRun = true },
            NullLogger<GoogleWorkspaceDirectoryService>.Instance,
            directoryService);
        await dryRun.RemoveMemberAsync("group@example.org", "member@example.org");

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task RemoveMemberAsync_DeletesMember_AndIgnoresNotFound()
    {
        var callCount = 0;
        var handler = new StubHttpMessageHandler(_ =>
        {
            callCount++;
            return callCount == 1
                ? new HttpResponseMessage(HttpStatusCode.NoContent)
                : JsonResponse(HttpStatusCode.NotFound, "{\"error\":{\"code\":404,\"message\":\"Resource Not Found\",\"errors\":[{\"reason\":\"notFound\"}]}}");
        });
        using var directoryService = CreateFakeDirectoryService(handler);
        using var service = new GoogleWorkspaceDirectoryService(
            new DirectoryOptions { Enabled = true },
            NullLogger<GoogleWorkspaceDirectoryService>.Instance,
            directoryService);

        await service.RemoveMemberAsync("group@example.org", "member@example.org");
        await service.RemoveMemberAsync("group@example.org", "member@example.org");

        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, r => Assert.Equal(HttpMethod.Delete, r.Method));
    }

    [Fact]
    public async Task RemoveMemberAsync_ThrowsNonRetriable_OnBadRequest()
    {
        var handler = new StubHttpMessageHandler(_ =>
            JsonResponse(HttpStatusCode.BadRequest, "{\"error\":{\"code\":400,\"message\":\"Invalid member key\"}}"));
        using var directoryService = CreateFakeDirectoryService(handler);
        using var service = new GoogleWorkspaceDirectoryService(
            new DirectoryOptions { Enabled = true },
            NullLogger<GoogleWorkspaceDirectoryService>.Instance,
            directoryService);

        await Assert.ThrowsAsync<NonRetriableDirectoryException>(() =>
            service.RemoveMemberAsync("group@example.org", "bad-email"));
    }

    [Fact]
    public async Task ReconcileGroupAsync_ReturnsZeroCounts_WhenDisabled()
    {
        using var service = new GoogleWorkspaceDirectoryService(
            new DirectoryOptions { Enabled = false, DryRun = true },
            NullLogger<GoogleWorkspaceDirectoryService>.Instance);

        var result = await service.ReconcileGroupAsync("group@example.org", ["member@example.org"]);

        Assert.Equal("group@example.org", result.GroupEmail);
        Assert.Equal(0, result.AddedCount);
        Assert.Equal(0, result.RemovedCount);
        Assert.Equal(0, result.UnchangedCount);
        Assert.True(result.DryRun);
    }

    [Fact]
    public async Task ReconcileGroupAsync_PaginatesPreservesOwnersAndAppliesDiff()
    {
        var handler = new StubHttpMessageHandler(req =>
        {
            if (req.Method == HttpMethod.Get)
            {
                if (req.RequestUri!.Query.Contains("pageToken=page2"))
                {
                    return JsonResponse(HttpStatusCode.OK, """
                        {
                          "members": [
                            { "email": "stale@example.org", "role": "MEMBER" },
                            { "email": "keep@example.org", "role": "MEMBER" }
                          ]
                        }
                        """);
                }

                return JsonResponse(HttpStatusCode.OK, """
                    {
                      "members": [
                        { "email": "owner@example.org", "role": "OWNER" }
                      ],
                      "nextPageToken": "page2"
                    }
                    """);
            }

            if (req.Method == HttpMethod.Post)
            {
                return JsonResponse(HttpStatusCode.OK, "{\"email\":\"new@example.org\",\"role\":\"MEMBER\"}");
            }

            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });

        using var directoryService = CreateFakeDirectoryService(handler);
        using var service = new GoogleWorkspaceDirectoryService(
            new DirectoryOptions { Enabled = true, DryRun = false },
            NullLogger<GoogleWorkspaceDirectoryService>.Instance,
            directoryService);

        var result = await service.ReconcileGroupAsync(
            "committee@example.org",
            ["KEEP@example.org", "new@example.org"]);

        Assert.Equal(1, result.AddedCount);
        Assert.Contains("new@example.org", result.AddedEmails);
        Assert.Equal(1, result.RemovedCount);
        Assert.Contains("stale@example.org", result.RemovedEmails);
        Assert.Equal(1, result.UnchangedCount);
        Assert.False(result.DryRun);

        // 2 GETs (pagination), 1 POST (add new@), 1 DELETE (remove stale@); owner@ is never removed
        Assert.Equal(2, handler.Requests.Count(r => r.Method == HttpMethod.Get));
        Assert.Single(handler.Requests, r => r.Method == HttpMethod.Post);
        Assert.Single(handler.Requests, r => r.Method == HttpMethod.Delete && r.Uri.Contains("stale%40example.org"));
        Assert.DoesNotContain(handler.Requests, r => r.Method == HttpMethod.Delete && r.Uri.Contains("owner"));
    }

    [Fact]
    public async Task ReconcileGroupAsync_ThrowsNonRetriable_WhenGroupNotFound()
    {
        var handler = new StubHttpMessageHandler(_ =>
            JsonResponse(HttpStatusCode.NotFound, "{\"error\":{\"code\":404,\"message\":\"Group not found\"}}"));
        using var directoryService = CreateFakeDirectoryService(handler);
        using var service = new GoogleWorkspaceDirectoryService(
            new DirectoryOptions { Enabled = true },
            NullLogger<GoogleWorkspaceDirectoryService>.Instance,
            directoryService);

        await Assert.ThrowsAsync<NonRetriableDirectoryException>(() =>
            service.ReconcileGroupAsync("missing@example.org", ["member@example.org"]));
    }

    [Fact]
    public async Task AddMemberAsync_ThrowsInvalidOperation_WhenCredentialsMissing()
    {
        using var service = new GoogleWorkspaceDirectoryService(
            new DirectoryOptions { Enabled = true, DryRun = false },
            NullLogger<GoogleWorkspaceDirectoryService>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.AddMemberAsync("group@example.org", "member@example.org"));
    }

    [Fact]
    public void DependencyInjection_CanResolveService_WithValidateOnBuild()
    {
        var services = new ServiceCollection();
        var dbOptions = new DbContextOptionsBuilder<PostgresDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(x => x.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        services.AddScoped(_ => new PostgresDbContext(dbOptions));
        services.AddLogging();
        services.AddScoped<IDirectoryOptionsProvider, DirectoryOptionsProvider>();
        services.AddScoped<DirectoryOptions>(sp => sp.GetRequiredService<IDirectoryOptionsProvider>().GetOptions());
        services.AddScoped(sp => new GoogleWorkspaceDirectoryService(
            sp.GetRequiredService<IDirectoryOptionsProvider>(),
            sp.GetRequiredService<ILogger<GoogleWorkspaceDirectoryService>>()));
        services.AddScoped<IDirectoryGroupSyncService>(sp => sp.GetRequiredService<GoogleWorkspaceDirectoryService>());

        var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });

        using var scope = provider.CreateScope();
        var resolvedService = scope.ServiceProvider.GetRequiredService<GoogleWorkspaceDirectoryService>();
        var syncService = scope.ServiceProvider.GetRequiredService<IDirectoryGroupSyncService>();
        var activatorService = ActivatorUtilities.CreateInstance<GoogleWorkspaceDirectoryService>(scope.ServiceProvider);

        Assert.NotNull(resolvedService);
        Assert.NotNull(syncService);
        Assert.NotNull(activatorService);
    }
}
