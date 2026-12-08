using Backend.Controllers.DTOs;
using Backend.Database;
using Backend.Interfaces;
using Backend.Models.Domain;
using Backend.Services.OutboxWorkers;
using Backend.Utils.DateTime;
using Backend.Validators;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Backend.Services.Domain;

/// <summary>
/// Implements CRUD management and manual synchronization triggers for external connectors,
/// group connections, and member connections/overrides.
/// </summary>
public class ConnectorService(
    PostgresDbContext db,
    IPermissionService permissionService,
    IConnectorProviderRegistry providerRegistry,
    ConnectorOutboxWorker connectorOutboxWorker,
    ILogger<ConnectorService> logger) : IConnectorService
{
    /// <inheritdoc />
    public Task<IEnumerable<ConnectorTypeInfoDTO>> GetConnectorTypes(Guid userId, CancellationToken ct)
    {
        permissionService.EnsureBoardOrCandidateBoardMember(userId);

        IEnumerable<ConnectorTypeInfoDTO> types = providerRegistry
            .GetAllProviders()
            .OrderBy(p => p.DisplayName)
            .Select(p => new ConnectorTypeInfoDTO
            {
                Type = p.Type,
                DisplayName = p.DisplayName,
                Capabilities = p.Capabilities
            })
            .ToList();

        return Task.FromResult(types);
    }

    /// <inheritdoc />
    public async Task<IEnumerable<ConnectorResponseDTO>> GetConnectors(Guid userId, CancellationToken ct)
    {
        permissionService.EnsureBoardOrCandidateBoardMember(userId);

        var connectors = await db.Connectors
            .Include(c => c.GroupConnections)
            .Include(c => c.MemberConnections)
            .OrderBy(c => c.Name)
            .ToListAsync(ct);

        return connectors.Select(ToConnectorDto).ToList();
    }

    /// <inheritdoc />
    public async Task<ConnectorResponseDTO?> GetConnector(uint id, Guid userId, CancellationToken ct)
    {
        permissionService.EnsureBoardOrCandidateBoardMember(userId);

        var connector = await db.Connectors
            .Include(c => c.GroupConnections)
            .Include(c => c.MemberConnections)
            .FirstOrDefaultAsync(c => c.Id == id, ct);

        return connector == null ? null : ToConnectorDto(connector);
    }

    /// <inheritdoc />
    public async Task<IEnumerable<MemberConfigurableConnectorDTO>> GetMemberConfigurableConnectors(Guid userId, CancellationToken ct)
    {
        var eligibleConnectorIds = await GetEligibleConnectorIdsForMemberAsync(userId, ct);
        if (eligibleConnectorIds.Count == 0)
        {
            return [];
        }

        return await db.Connectors
            .Where(c => c.Enabled && c.AllowMemberOverride && eligibleConnectorIds.Contains(c.Id))
            .OrderBy(c => c.Name)
            .Select(c => new MemberConfigurableConnectorDTO
            {
                Id = c.Id,
                Name = c.Name,
                Type = c.Type
            })
            .ToListAsync(ct);
    }

    /// <inheritdoc />
    public async Task<IEnumerable<ConnectorResponseDTO>> GetEligibleConnectorsForMember(Guid memberId, Guid userId, CancellationToken ct)
    {
        permissionService.EnsureBoardOrCandidateBoardMember(userId);

        var eligibleConnectorIds = await GetEligibleConnectorIdsForMemberAsync(memberId, ct);
        if (eligibleConnectorIds.Count == 0)
        {
            return [];
        }

        var connectors = await db.Connectors
            .Include(c => c.GroupConnections)
            .Include(c => c.MemberConnections)
            .Where(c => c.Enabled && eligibleConnectorIds.Contains(c.Id))
            .OrderBy(c => c.Name)
            .ToListAsync(ct);

        return connectors.Select(ToConnectorDto).ToList();
    }

    /// <inheritdoc />
    public async Task<ConnectorResponseDTO> CreateConnector(PostConnectorDTO dto, Guid userId, CancellationToken ct)
    {
        permissionService.EnsureBoardOrCandidateBoardMember(userId);
        logger.LogInformation("Creating connector {ConnectorName} ({ConnectorType}) by user {UserId}.", dto.Name, dto.Type, userId);

        var trimmedName = dto.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            throw new ArgumentException("Connector name is required.");
        }

        if (await db.Connectors.AnyAsync(c => c.Name.ToLower() == trimmedName.ToLower(), ct))
        {
            throw new InvalidOperationException("A connector with this name already exists.");
        }

        var provider = providerRegistry.GetProvider(dto.Type);
        var normalizedConfig = provider.ValidateAndNormalizeConfiguration(dto.ConfigurationJson, dto.Enabled);
        var now = DateTimeOffset.UtcNow;

        var connector = new Connector
        {
            Name = trimmedName,
            Type = dto.Type,
            Enabled = dto.Enabled,
            DryRun = dto.DryRun,
            AllowMemberOverride = dto.AllowMemberOverride,
            ConfigurationJson = normalizedConfig,
            CreatedAt = now,
            UpdatedAt = now
        };

        StateValidator.Validate(connector);

        db.Connectors.Add(connector);
        await db.SaveChangesAsync(ct);

        return ToConnectorDto(connector);
    }

    /// <inheritdoc />
    public async Task UpdateConnector(uint id, UpdateConnectorDTO dto, Guid userId, CancellationToken ct)
    {
        permissionService.EnsureBoardOrCandidateBoardMember(userId);
        logger.LogInformation("Updating connector {ConnectorId} by user {UserId}.", id, userId);

        var connector = await db.Connectors.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new KeyNotFoundException($"Connector with ID {id} not found.");

        var trimmedName = dto.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            throw new ArgumentException("Connector name is required.");
        }

        if (await db.Connectors.AnyAsync(c => c.Id != id && c.Name.ToLower() == trimmedName.ToLower(), ct))
        {
            throw new InvalidOperationException("A connector with this name already exists.");
        }

        var provider = providerRegistry.GetProvider(connector.Type);
        var mergedConfig = provider.MergeConfigurationSecrets(connector.ConfigurationJson, dto.ConfigurationJson, dto.ClearSecrets);
        var normalizedConfig = provider.ValidateAndNormalizeConfiguration(mergedConfig, dto.Enabled);

        connector.Name = trimmedName;
        connector.Enabled = dto.Enabled;
        connector.DryRun = dto.DryRun;
        connector.AllowMemberOverride = dto.AllowMemberOverride;
        connector.ConfigurationJson = normalizedConfig;
        connector.UpdatedAt = DateTimeOffset.UtcNow;

        StateValidator.Validate(connector);

        await db.SaveChangesAsync(ct);
    }

    /// <inheritdoc />
    public async Task DeleteConnector(uint id, Guid userId, CancellationToken ct)
    {
        permissionService.EnsureBoardOrCandidateBoardMember(userId);
        logger.LogInformation("Deleting connector {ConnectorId} by user {UserId}.", id, userId);

        var connector = await db.Connectors.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new KeyNotFoundException($"Connector with ID {id} not found.");

        db.Connectors.Remove(connector);
        await db.SaveChangesAsync(ct);
    }

    /// <inheritdoc />
    public async Task SyncConnectorAsync(uint connectorId, Guid userId, CancellationToken ct)
    {
        permissionService.EnsureBoardOrCandidateBoardMember(userId);
        logger.LogInformation("Enqueuing sync for all group connections on connector {ConnectorId} by user {UserId}.", connectorId, userId);

        var connector = await db.Connectors
            .Include(c => c.GroupConnections)
            .FirstOrDefaultAsync(c => c.Id == connectorId, ct)
            ?? throw new KeyNotFoundException($"Connector with ID {connectorId} not found.");

        if (!connector.Enabled)
        {
            throw new InvalidOperationException("Connector is not enabled.");
        }

        if (connector.GroupConnections.Count == 0)
        {
            throw new InvalidOperationException("Connector does not have any linked groups to synchronize.");
        }

        foreach (var connection in connector.GroupConnections)
        {
            connectorOutboxWorker.EnqueueReconcileGroupTask(connection, connector, db);
        }
    }

    /// <inheritdoc />
    public async Task<IEnumerable<GroupConnectorConnectionResponseDTO>> GetGroupConnections(uint? connectorId, uint? groupId, Guid userId, CancellationToken ct)
    {
        permissionService.EnsureBoardOrCandidateBoardMember(userId);

        var query = db.GroupConnectorConnections
            .Include(gc => gc.Group)
            .Include(gc => gc.Connector)
            .AsQueryable();

        if (connectorId.HasValue)
        {
            query = query.Where(gc => gc.ConnectorId == connectorId.Value);
        }

        if (groupId.HasValue)
        {
            query = query.Where(gc => gc.GroupId == groupId.Value);
        }

        return await query
            .OrderBy(gc => gc.Group.Name)
            .ThenBy(gc => gc.Connector.Name)
            .Select(gc => new GroupConnectorConnectionResponseDTO
            {
                Id = gc.Id,
                GroupId = gc.GroupId,
                GroupName = gc.Group.Name,
                ConnectorId = gc.ConnectorId,
                ConnectorName = gc.Connector.Name,
                ConnectorType = gc.Connector.Type,
                ConnectorEnabled = gc.Connector.Enabled,
                ExternalIdentifier = gc.ExternalIdentifier,
                MetadataJson = gc.MetadataJson,
                CreatedAt = gc.CreatedAt
            })
            .ToListAsync(ct);
    }

    /// <inheritdoc />
    public async Task<GroupConnectorConnectionResponseDTO> CreateGroupConnection(PostGroupConnectorConnectionDTO dto, Guid userId, CancellationToken ct)
    {
        permissionService.EnsureBoardOrCandidateBoardMember(userId);
        logger.LogInformation("Creating group connection for group {GroupId} on connector {ConnectorId} by user {UserId}.",
            dto.GroupId, dto.ConnectorId, userId);

        var group = await db.Groups.FirstOrDefaultAsync(g => g.Id == dto.GroupId, ct)
            ?? throw new KeyNotFoundException($"Group with ID {dto.GroupId} not found.");

        var connector = await db.Connectors.FirstOrDefaultAsync(c => c.Id == dto.ConnectorId, ct)
            ?? throw new KeyNotFoundException($"Connector with ID {dto.ConnectorId} not found.");

        var provider = providerRegistry.GetProvider(connector.Type);
        var normalizedIdentifier = provider.ValidateAndNormalizeGroupIdentifier(dto.ExternalIdentifier);
        var normalizedMetadata = ValidateOptionalJson(dto.MetadataJson);

        if (await db.GroupConnectorConnections.AnyAsync(
                gc => gc.ConnectorId == dto.ConnectorId && gc.ExternalIdentifier.ToLower() == normalizedIdentifier.ToLower(), ct))
        {
            throw new InvalidOperationException("This external group identifier is already linked to another group for this connector.");
        }

        var connection = new GroupConnectorConnection
        {
            GroupId = group.Id,
            ConnectorId = connector.Id,
            ExternalIdentifier = normalizedIdentifier,
            MetadataJson = normalizedMetadata,
            CreatedAt = DateTimeOffset.UtcNow
        };

        StateValidator.Validate(connection);

        db.GroupConnectorConnections.Add(connection);
        await db.SaveChangesAsync(ct);

        if (dto.SyncImmediately && connector.Enabled)
        {
            connectorOutboxWorker.EnqueueReconcileGroupTask(connection, connector, db);
        }

        return new GroupConnectorConnectionResponseDTO
        {
            Id = connection.Id,
            GroupId = group.Id,
            GroupName = group.Name,
            ConnectorId = connector.Id,
            ConnectorName = connector.Name,
            ConnectorType = connector.Type,
            ConnectorEnabled = connector.Enabled,
            ExternalIdentifier = connection.ExternalIdentifier,
            MetadataJson = connection.MetadataJson,
            CreatedAt = connection.CreatedAt
        };
    }

    /// <inheritdoc />
    public async Task UpdateGroupConnection(uint id, UpdateGroupConnectorConnectionDTO dto, Guid userId, CancellationToken ct)
    {
        permissionService.EnsureBoardOrCandidateBoardMember(userId);
        logger.LogInformation("Updating group connection {ConnectionId} by user {UserId}.", id, userId);

        var connection = await db.GroupConnectorConnections
            .Include(gc => gc.Connector)
            .FirstOrDefaultAsync(gc => gc.Id == id, ct)
            ?? throw new KeyNotFoundException($"Group connector connection with ID {id} not found.");

        var provider = providerRegistry.GetProvider(connection.Connector.Type);
        var normalizedIdentifier = provider.ValidateAndNormalizeGroupIdentifier(dto.ExternalIdentifier);
        var normalizedMetadata = ValidateOptionalJson(dto.MetadataJson);

        if (await db.GroupConnectorConnections.AnyAsync(
                gc => gc.Id != id &&
                      gc.ConnectorId == connection.ConnectorId &&
                      gc.ExternalIdentifier.ToLower() == normalizedIdentifier.ToLower(), ct))
        {
            throw new InvalidOperationException("This external group identifier is already linked to another group for this connector.");
        }

        var oldIdentifier = connection.ExternalIdentifier;
        connection.ExternalIdentifier = normalizedIdentifier;
        connection.MetadataJson = normalizedMetadata;

        StateValidator.Validate(connection);
        await db.SaveChangesAsync(ct);

        if (!string.Equals(oldIdentifier, normalizedIdentifier, StringComparison.OrdinalIgnoreCase) &&
            connection.Connector.Enabled)
        {
            connectorOutboxWorker.EnqueueReconcileGroupTask(connection, connection.Connector, db);
        }
    }

    /// <inheritdoc />
    public async Task DeleteGroupConnection(uint id, Guid userId, CancellationToken ct)
    {
        permissionService.EnsureBoardOrCandidateBoardMember(userId);
        logger.LogInformation("Deleting group connection {ConnectionId} by user {UserId}.", id, userId);

        var connection = await db.GroupConnectorConnections.FirstOrDefaultAsync(gc => gc.Id == id, ct)
            ?? throw new KeyNotFoundException($"Group connector connection with ID {id} not found.");

        db.GroupConnectorConnections.Remove(connection);
        await db.SaveChangesAsync(ct);
    }

    /// <inheritdoc />
    public async Task SyncGroupConnectionAsync(uint connectionId, Guid userId, CancellationToken ct)
    {
        permissionService.EnsureBoardOrCandidateBoardMember(userId);
        logger.LogInformation("Enqueuing sync for group connection {ConnectionId} by user {UserId}.", connectionId, userId);

        var connection = await db.GroupConnectorConnections
            .Include(gc => gc.Connector)
            .FirstOrDefaultAsync(gc => gc.Id == connectionId, ct)
            ?? throw new KeyNotFoundException($"Group connector connection with ID {connectionId} not found.");

        if (!connection.Connector.Enabled)
        {
            throw new InvalidOperationException("Connector is not enabled.");
        }

        connectorOutboxWorker.EnqueueReconcileGroupTask(connection, connection.Connector, db);
    }

    /// <inheritdoc />
    public async Task<IEnumerable<MemberConnectorConnectionResponseDTO>> GetMemberConnections(uint? connectorId, Guid? memberId, Guid userId, CancellationToken ct)
    {
        bool isBoard = permissionService.IsBoardOrCandidateBoardMember(userId);

        if (!isBoard)
        {
            if (!memberId.HasValue || memberId.Value != userId)
            {
                throw new UnauthorizedAccessException();
            }
        }

        var query = db.MemberConnectorConnections
            .Include(mc => mc.Member)
            .Include(mc => mc.Connector)
            .AsQueryable();

        if (!isBoard)
        {
            var eligibleConnectorIds = await GetEligibleConnectorIdsForMemberAsync(userId, ct);
            query = query.Where(mc =>
                mc.Connector.Enabled &&
                mc.Connector.AllowMemberOverride &&
                eligibleConnectorIds.Contains(mc.ConnectorId));
        }

        if (connectorId.HasValue)
        {
            query = query.Where(mc => mc.ConnectorId == connectorId.Value);
        }

        if (memberId.HasValue)
        {
            query = query.Where(mc => mc.MemberId == memberId.Value);
        }

        return await query
            .OrderBy(mc => mc.Member.FirstName)
            .ThenBy(mc => mc.Member.LastName)
            .ThenBy(mc => mc.Connector.Name)
            .Select(mc => new MemberConnectorConnectionResponseDTO
            {
                Id = mc.Id,
                MemberId = mc.MemberId,
                MemberName = mc.Member.FirstName + " " + mc.Member.LastName,
                MemberEmail = mc.Member.Email,
                ConnectorId = mc.ConnectorId,
                ConnectorName = mc.Connector.Name,
                ConnectorType = mc.Connector.Type,
                ConnectorEnabled = mc.Connector.Enabled,
                AllowMemberOverride = mc.Connector.AllowMemberOverride,
                ExternalIdentifier = mc.ExternalIdentifier,
                ExternalAccountId = mc.ExternalAccountId,
                CreatedAt = mc.CreatedAt,
                UpdatedAt = mc.UpdatedAt
            })
            .ToListAsync(ct);
    }

    /// <inheritdoc />
    public async Task<MemberConnectorConnectionResponseDTO> CreateMemberConnection(PostMemberConnectorConnectionDTO dto, Guid userId, CancellationToken ct)
    {
        bool isBoard = permissionService.IsBoardOrCandidateBoardMember(userId);
        if (!isBoard && dto.MemberId != userId)
        {
            throw new UnauthorizedAccessException();
        }

        var connector = await db.Connectors.FirstOrDefaultAsync(c => c.Id == dto.ConnectorId, ct)
            ?? throw new KeyNotFoundException($"Connector with ID {dto.ConnectorId} not found.");

        if (!isBoard && (!connector.Enabled || !connector.AllowMemberOverride))
        {
            throw new UnauthorizedAccessException("Members are not permitted to configure overrides for this connector.");
        }

        var member = await db.Members.FirstOrDefaultAsync(m => m.Id == dto.MemberId, ct)
            ?? throw new KeyNotFoundException($"Member with ID {dto.MemberId} not found.");

        if (!connector.Enabled)
        {
            throw new InvalidOperationException("Connector is not enabled.");
        }

        var eligibleConnectorIds = await GetEligibleConnectorIdsForMemberAsync(member.Id, ct);
        if (!eligibleConnectorIds.Contains(connector.Id))
        {
            throw new InvalidOperationException("Member does not belong to any active group linked to this connector.");
        }

        var provider = providerRegistry.GetProvider(connector.Type);
        var normalizedIdentifier = provider.ValidateAndNormalizeMemberIdentifier(dto.ExternalIdentifier);

        if (string.IsNullOrWhiteSpace(normalizedIdentifier))
        {
            throw new ArgumentException("External identifier is required when creating a member connector connection.");
        }

        if (await db.MemberConnectorConnections.AnyAsync(mc => mc.MemberId == dto.MemberId && mc.ConnectorId == dto.ConnectorId, ct))
        {
            throw new InvalidOperationException("This member already has a connection for this connector.");
        }

        if (await db.MemberConnectorConnections.AnyAsync(
                mc => mc.ConnectorId == dto.ConnectorId &&
                      mc.ExternalIdentifier != null &&
                      mc.ExternalIdentifier.ToLower() == normalizedIdentifier.ToLower(), ct))
        {
            throw new InvalidOperationException("This external identifier is already in use by another member for this connector.");
        }

        var oldEffective = member.Email;
        var now = DateTimeOffset.UtcNow;

        var connection = new MemberConnectorConnection
        {
            MemberId = member.Id,
            ConnectorId = connector.Id,
            ExternalIdentifier = normalizedIdentifier,
            CreatedAt = now,
            UpdatedAt = now
        };

        StateValidator.Validate(connection);

        db.MemberConnectorConnections.Add(connection);
        await db.SaveChangesAsync(ct);

        if (!string.Equals(oldEffective, normalizedIdentifier, StringComparison.OrdinalIgnoreCase))
        {
            connectorOutboxWorker.EnqueueMemberIdentifierChangedTasks(member.Id, connector, oldEffective, normalizedIdentifier, db);
        }

        return new MemberConnectorConnectionResponseDTO
        {
            Id = connection.Id,
            MemberId = member.Id,
            MemberName = $"{member.FirstName} {member.LastName}",
            MemberEmail = member.Email,
            ConnectorId = connector.Id,
            ConnectorName = connector.Name,
            ConnectorType = connector.Type,
            ConnectorEnabled = connector.Enabled,
            AllowMemberOverride = connector.AllowMemberOverride,
            ExternalIdentifier = connection.ExternalIdentifier,
            ExternalAccountId = connection.ExternalAccountId,
            CreatedAt = connection.CreatedAt,
            UpdatedAt = connection.UpdatedAt
        };
    }

    /// <inheritdoc />
    public async Task UpdateMemberConnection(uint id, UpdateMemberConnectorConnectionDTO dto, Guid userId, CancellationToken ct)
    {
        var connection = await db.MemberConnectorConnections
            .Include(mc => mc.Member)
            .Include(mc => mc.Connector)
            .FirstOrDefaultAsync(mc => mc.Id == id, ct)
            ?? throw new KeyNotFoundException($"Member connector connection with ID {id} not found.");

        bool isBoard = permissionService.IsBoardOrCandidateBoardMember(userId);
        if (!isBoard)
        {
            if (connection.MemberId != userId || !connection.Connector.Enabled || !connection.Connector.AllowMemberOverride)
            {
                throw new UnauthorizedAccessException();
            }

            var eligibleConnectorIds = await GetEligibleConnectorIdsForMemberAsync(userId, ct);
            if (!eligibleConnectorIds.Contains(connection.ConnectorId))
            {
                throw new UnauthorizedAccessException("You do not belong to any active group linked to this connector.");
            }
        }

        var provider = providerRegistry.GetProvider(connection.Connector.Type);
        var normalizedIdentifier = provider.ValidateAndNormalizeMemberIdentifier(dto.ExternalIdentifier);

        if (normalizedIdentifier != null &&
            await db.MemberConnectorConnections.AnyAsync(
                mc => mc.Id != id &&
                      mc.ConnectorId == connection.ConnectorId &&
                      mc.ExternalIdentifier != null &&
                      mc.ExternalIdentifier.ToLower() == normalizedIdentifier.ToLower(), ct))
        {
            throw new InvalidOperationException("This external identifier is already in use by another member for this connector.");
        }

        var oldEffective = !string.IsNullOrWhiteSpace(connection.ExternalIdentifier)
            ? connection.ExternalIdentifier
            : connection.Member.Email;

        var newEffective = !string.IsNullOrWhiteSpace(normalizedIdentifier)
            ? normalizedIdentifier
            : connection.Member.Email;

        if (normalizedIdentifier == null && string.IsNullOrWhiteSpace(connection.ExternalAccountId))
        {
            db.MemberConnectorConnections.Remove(connection);
        }
        else
        {
            connection.ExternalIdentifier = normalizedIdentifier;
            connection.UpdatedAt = DateTimeOffset.UtcNow;
            StateValidator.Validate(connection);
        }

        await db.SaveChangesAsync(ct);

        if (!string.Equals(oldEffective, newEffective, StringComparison.OrdinalIgnoreCase))
        {
            connectorOutboxWorker.EnqueueMemberIdentifierChangedTasks(connection.MemberId, connection.Connector, oldEffective, newEffective, db);
        }
    }

    /// <inheritdoc />
    public async Task DeleteMemberConnection(uint id, Guid userId, CancellationToken ct)
    {
        var connection = await db.MemberConnectorConnections
            .Include(mc => mc.Member)
            .Include(mc => mc.Connector)
            .FirstOrDefaultAsync(mc => mc.Id == id, ct)
            ?? throw new KeyNotFoundException($"Member connector connection with ID {id} not found.");

        bool isBoard = permissionService.IsBoardOrCandidateBoardMember(userId);
        if (!isBoard)
        {
            if (connection.MemberId != userId || !connection.Connector.Enabled || !connection.Connector.AllowMemberOverride)
            {
                throw new UnauthorizedAccessException();
            }

            var eligibleConnectorIds = await GetEligibleConnectorIdsForMemberAsync(userId, ct);
            if (!eligibleConnectorIds.Contains(connection.ConnectorId))
            {
                throw new UnauthorizedAccessException("You do not belong to any active group linked to this connector.");
            }
        }

        var oldEffective = !string.IsNullOrWhiteSpace(connection.ExternalIdentifier)
            ? connection.ExternalIdentifier
            : connection.Member.Email;
        var newEffective = connection.Member.Email;

        // If a provisioned ExternalAccountId is tracked, clear only the override so provisioning state is retained.
        if (!string.IsNullOrWhiteSpace(connection.ExternalAccountId))
        {
            connection.ExternalIdentifier = null;
            connection.UpdatedAt = DateTimeOffset.UtcNow;
        }
        else
        {
            db.MemberConnectorConnections.Remove(connection);
        }

        await db.SaveChangesAsync(ct);

        if (!string.Equals(oldEffective, newEffective, StringComparison.OrdinalIgnoreCase))
        {
            connectorOutboxWorker.EnqueueMemberIdentifierChangedTasks(connection.MemberId, connection.Connector, oldEffective, newEffective, db);
        }
    }

    private ConnectorResponseDTO ToConnectorDto(Connector connector)
    {
        var provider = providerRegistry.GetProvider(connector.Type);
        var (sanitizedJson, configuredSecrets) = provider.SanitizeConfigurationForResponse(connector.ConfigurationJson);

        return new ConnectorResponseDTO
        {
            Id = connector.Id,
            Name = connector.Name,
            Type = connector.Type,
            DisplayName = provider.DisplayName,
            Capabilities = provider.Capabilities,
            Enabled = connector.Enabled,
            DryRun = connector.DryRun,
            AllowMemberOverride = connector.AllowMemberOverride,
            ConfigurationJson = sanitizedJson,
            ConfiguredSecrets = configuredSecrets,
            GroupConnectionCount = connector.GroupConnections?.Count ?? 0,
            MemberConnectionCount = connector.MemberConnections?.Count ?? 0,
            CreatedAt = connector.CreatedAt,
            UpdatedAt = connector.UpdatedAt
        };
    }

    /// <summary>
    /// Returns the IDs of all enabled connectors linked to at least one active group that <paramref name="memberId"/> belongs to.
    /// Connectors are always group-scoped and cannot be configured directly on a member unless they belong to a connected active group.
    /// </summary>
    private async Task<HashSet<uint>> GetEligibleConnectorIdsForMemberAsync(Guid memberId, CancellationToken ct)
    {
        uint committeeYear = YearUtils.GetCommitteeYear();
        uint boardYear = YearUtils.GetBoardYear(db);
        var boardYearGroupIds = YearUtils.GetBoardYearGroupIds(db);

        var activeGroupIds = await db.GroupMemberships
            .Where(gm => gm.MemberId == memberId)
            .Where(gm => (boardYearGroupIds.Contains(gm.GroupId) && gm.MembershipYear == boardYear) ||
                         (!boardYearGroupIds.Contains(gm.GroupId) && gm.MembershipYear == committeeYear))
            .Select(gm => gm.GroupId)
            .Distinct()
            .ToListAsync(ct);

        if (activeGroupIds.Count == 0)
        {
            return [];
        }

        var connectorIds = await db.GroupConnectorConnections
            .Where(gc => activeGroupIds.Contains(gc.GroupId) && gc.Connector.Enabled)
            .Select(gc => gc.ConnectorId)
            .Distinct()
            .ToListAsync(ct);

        return connectorIds.ToHashSet();
    }

    private static string? ValidateOptionalJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        var trimmed = json.Trim();
        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Metadata JSON must be a valid JSON object.");
            }
            return trimmed;
        }
        catch (JsonException)
        {
            throw new ArgumentException("Metadata JSON is not valid JSON.");
        }
    }
}
