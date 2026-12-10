using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModelContextProtocol.Protocol;

namespace CommunityLibrary.McpServer.Tools;

public sealed record ToolError(string Error, string Message, string? HowToFix);

/// <summary>Builds tool results as compact JSON text, the same shape for success and error.</summary>
public static class ToolResults
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        // Keeps accents readable ("ç", not "ç"). The output is read by a model, never embedded in HTML.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static CallToolResult Success(object payload) => new()
    {
        Content = [new TextContentBlock { Text = JsonSerializer.Serialize(payload, JsonOptions) }],
    };

    public static CallToolResult Error(string code, string message, string? howToFix = null) => new()
    {
        IsError = true,
        Content = [new TextContentBlock { Text = JsonSerializer.Serialize(new ToolError(code, message, howToFix), JsonOptions) }],
    };
}
