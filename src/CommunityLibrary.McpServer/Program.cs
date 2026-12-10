using CommunityLibrary.McpServer;

// stdio is the default transport. Pass --http to serve Streamable HTTP on localhost instead.
if (args.Contains("--http"))
{
    await ServerApp.BuildHttpApp([.. args.Where(a => a != "--http")]).RunAsync();
}
else
{
    await ServerApp.BuildStdioHost(args).RunAsync();
}
