using Backend.Database;
using Backend.Interfaces;
using Backend.Services.OutboxWorkers;

namespace Backend.Services.ConnectorServices;

/// <summary>
/// Listens for member primary email changes and enqueues connector migration/sync tasks
/// for every enabled connector where the member does not have an explicit identifier override.
/// </summary>
public class ConnectorMailChangedListener(
    ConnectorOutboxWorker connectorOutboxWorker) : IMailChangedListener
{
    /// <inheritdoc />
    public bool IsEnabled => true;

    /// <inheritdoc />
    public void OnMailChanged(Guid memberId, string oldEmail, string newEmail, PostgresDbContext db)
    {
        if (string.Equals(oldEmail, newEmail, StringComparison.OrdinalIgnoreCase))
            return;

        connectorOutboxWorker.EnqueueMemberPrimaryEmailChangedTasks(memberId, oldEmail, newEmail, db);
    }
}
