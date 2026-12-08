using System.Text.Json.Serialization;

namespace Backend.Services.ConnectorServices;

/// <summary>
/// Provider-specific configuration serialized inside <see cref="Models.Domain.Connector.ConfigurationJson"/>
/// for <see cref="Models.Domain.ConnectorType.GoogleWorkspace"/> connectors.
/// </summary>
public class GoogleWorkspaceConnectorConfig
{
    /// <summary>
    /// The Google Workspace admin account email to impersonate via domain-wide delegation.
    /// </summary>
    [JsonPropertyName("impersonatedAdminEmail")]
    public string ImpersonatedAdminEmail { get; set; } = string.Empty;

    /// <summary>
    /// Optional filesystem path to a mounted service account JSON key file (checked before <see cref="ServiceAccountKeyJson"/> if the file exists).
    /// </summary>
    [JsonPropertyName("serviceAccountKeyPath")]
    public string? ServiceAccountKeyPath { get; set; }

    /// <summary>
    /// Optional raw JSON content of the Google Cloud service account key.
    /// </summary>
    [JsonPropertyName("serviceAccountKeyJson")]
    public string? ServiceAccountKeyJson { get; set; }
}
