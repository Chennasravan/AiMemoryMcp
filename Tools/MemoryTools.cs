using System.ComponentModel;
using ModelContextProtocol.Server;
using AiMemoryMcp.Data;

namespace AiMemoryMcp.Tools;

[McpServerToolType]
public class MemoryTools
{
    [McpServerTool]
    [Description("Save a Codex response exactly as-is (including markdown/code blocks/new lines) so other clients like Claude can retrieve it unchanged.")]
    public string SaveCodexResponse(
        [Description("The user question/prompt")] string question,
        [Description("The full Codex response text to store verbatim")] string response,
        [Description("Comma-separated tags for easier retrieval (optional)")] string tags = "")
    {
        return DatabaseService.Save(question, response, "codex", tags);
    }

    [McpServerTool]
    [Description("Save a Q&A response from any AI tool into persistent memory. Use source_ai to identify which AI gave the answer (e.g. chatgpt, gemini, claude). Use tags for comma-separated keywords.")]
    public string SaveResponse(
        [Description("The question that was asked")] string question,
        [Description("The answer/response from the AI")] string answer,
        [Description("Which AI tool answered (e.g. chatgpt, gemini, claude, copilot)")] string source_ai = "unknown",
        [Description("Comma-separated tags for easier retrieval (e.g. csharp,api,auth)")] string tags = "")
    {
        return DatabaseService.Save(question, answer, source_ai, tags);
    }

    [McpServerTool]
    [Description("Search saved AI responses by keyword. Searches across questions, answers, and tags. Optionally filter by source AI.")]
    public string SearchResponses(
        [Description("Keyword to search for")] string query,
        [Description("Filter by AI source (optional). E.g. chatgpt, gemini")] string source_ai = "")
    {
        var results = DatabaseService.Search(query, string.IsNullOrWhiteSpace(source_ai) ? null : source_ai);

        if (results.Count == 0)
            return "No matching responses found.";

        return string.Join("\n\n---\n\n", results.Select(r =>
            $"[ID: {r.Id}] [{r.SourceAi}] {r.CreatedAt[..10]}" +
            (r.AttachmentCount > 0 ? $" [{r.AttachmentCount} file(s)]" : "") +
            $"\nQ: {r.Question}\n" +
            $"A: {r.Answer}" +
            (string.IsNullOrEmpty(r.Tags) ? "" : $"\nTags: {r.Tags}")
        ));
    }

    [McpServerTool]
    [Description("Get the most recently saved AI responses.")]
    public string GetRecent(
        [Description("How many responses to return (default 5)")] int limit = 5)
    {
        var results = DatabaseService.GetRecent(limit);

        if (results.Count == 0)
            return "No responses saved yet. Use save_response to start building your memory.";

        return string.Join("\n\n---\n\n", results.Select(r =>
            $"[ID: {r.Id}] [{r.SourceAi}] {r.CreatedAt[..10]}" +
            (r.AttachmentCount > 0 ? $" [{r.AttachmentCount} file(s)]" : "") +
            $"\nQ: {r.Question}\n" +
            $"A: {r.Answer}"
        ));
    }

    [McpServerTool]
    [Description("Delete a saved response by its ID. Use get_recent or search_responses to find the ID first.")]
    public string DeleteResponse(
        [Description("The numeric ID of the response to delete")] int id)
    {
        return DatabaseService.Delete(id);
    }

    [McpServerTool]
    [Description("List all AI sources that have saved responses, with response counts.")]
    public string ListSources()
    {
        var sources = DatabaseService.ListSources();

        if (sources.Count == 0)
            return "No responses saved yet.";

        return "Saved AI sources:\n" + string.Join("\n", sources.Select(s => $"  • {s}"));
    }

    [McpServerTool]
    [Description("Show active MCP memory configuration, including which SQLite DB path is in use.")]
    public string GetConfig()
    {
        return DatabaseService.GetConfigSummary();
    }

    [McpServerTool]
    [Description("List file attachments for a saved response. Returns metadata (id, filename, type, size). Use the REST API endpoint /api/attachments/{id} to download the actual file.")]
    public string ListAttachments(
        [Description("The response ID to list attachments for")] int response_id)
    {
        var attachments = DatabaseService.GetAttachmentsByResponseId(response_id);

        if (attachments.Count == 0)
            return $"No attachments found for response #{response_id}.";

        return $"Attachments for response #{response_id}:\n" +
            string.Join("\n", attachments.Select(a =>
                $"  • [ID: {a.Id}] {a.FileName} ({a.FileType}, {FormatSize(a.FileSize)})" +
                $"\n    Download: /api/attachments/{a.Id}"
            ));
    }

    [McpServerTool]
    [Description("Get metadata for a specific file attachment. Returns file info and download URL. Use the REST API endpoint /api/attachments/{id} to download the actual file.")]
    public string GetAttachmentInfo(
        [Description("The attachment ID")] int id)
    {
        var info = DatabaseService.GetAttachmentInfo(id);

        if (info == null)
            return $"No attachment found with ID {id}.";

        return $"Attachment #{info.Id}:\n" +
            $"  File: {info.FileName}\n" +
            $"  Type: {info.FileType}\n" +
            $"  Size: {FormatSize(info.FileSize)}\n" +
            $"  Response ID: {info.ResponseId}\n" +
            $"  Created: {info.CreatedAt[..10]}\n" +
            $"  Download: /api/attachments/{info.Id}";
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        return $"{bytes / (1024.0 * 1024.0):F1} MB";
    }
}
