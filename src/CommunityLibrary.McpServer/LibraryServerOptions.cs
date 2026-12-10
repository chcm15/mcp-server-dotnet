namespace CommunityLibrary.McpServer;

/// <summary>Settings bound from the "Library" configuration section.</summary>
public sealed class LibraryServerOptions
{
    public const string SectionName = "Library";

    /// <summary>Maximum time a single tool call may run before it is cancelled.</summary>
    public TimeSpan ToolTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>How long a confirmation token from a preview stays valid.</summary>
    public TimeSpan ConfirmationTokenLifetime { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Artificial delay added to catalog searches. Zero in normal use; tests raise it to exercise the timeout.</summary>
    public TimeSpan SimulatedSearchLatency { get; set; } = TimeSpan.Zero;

    public int MaxPageSize { get; set; } = 10;

    public int SearchSynopsisMaxChars { get; set; } = 160;

    public int DetailSynopsisMaxChars { get; set; } = 600;
}
