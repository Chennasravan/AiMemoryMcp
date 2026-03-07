using System.Text;
using System.Text.Json;
using AiMemoryMcp.Data;

namespace AiMemoryMcp.Api;

public static class MemoryApi
{
    public static void MapMemoryEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        // POST /api/responses — Save a Q&A
        api.MapPost("/responses", (SaveRequest req) =>
        {
            if (string.IsNullOrWhiteSpace(req.Question) || string.IsNullOrWhiteSpace(req.Answer))
                return Results.BadRequest(new { error = "question and answer are required" });

            var similar = DatabaseService.FindSimilar(req.Question);
            var id = DatabaseService.SaveAndReturnId(
                req.Question, req.Answer, req.SourceAi, req.Tags);

            string? warning = null;
            if (similar.Count > 0)
            {
                var first = similar[0];
                var preview = first.Question.Length > 60 ? first.Question[..60] + "..." : first.Question;
                warning = $"Similar entry exists (ID: {first.Id}): '{preview}'";
            }

            return Results.Created($"/api/responses/{id}", new { message = "Saved successfully", id, warning });
        });

        // PUT /api/responses/{id} — Update a response
        api.MapPut("/responses/{id:int}", (int id, UpdateRequest req) =>
        {
            var result = DatabaseService.Update(id, req.Question, req.Answer, req.SourceAi, req.Tags);
            return result.Contains("updated")
                ? Results.Ok(new { message = result })
                : Results.NotFound(new { error = result });
        });

        // POST /api/responses/with-files — Save Q&A with file attachments (multipart/form-data)
        api.MapPost("/responses/with-files", async (HttpRequest request) =>
        {
            if (!request.HasFormContentType)
                return Results.BadRequest(new { error = "multipart/form-data required" });

            var form = await request.ReadFormAsync();

            var question = form["question"].ToString();
            var answer = form["answer"].ToString();
            var sourceAi = form["sourceAi"].ToString();
            var tags = form["tags"].ToString();

            if (string.IsNullOrWhiteSpace(question) || string.IsNullOrWhiteSpace(answer))
                return Results.BadRequest(new { error = "question and answer are required" });

            if (string.IsNullOrWhiteSpace(sourceAi))
                sourceAi = "unknown";

            var responseId = DatabaseService.SaveAndReturnId(question, answer, sourceAi, tags);

            var attachmentIds = new List<long>();
            foreach (var file in form.Files)
            {
                using var ms = new MemoryStream();
                await file.CopyToAsync(ms);
                var data = ms.ToArray();
                var attachmentId = DatabaseService.SaveAttachment(
                    (int)responseId, file.FileName, file.ContentType ?? "application/octet-stream", data);
                attachmentIds.Add(attachmentId);
            }

            return Results.Created($"/api/responses/{responseId}", new
            {
                message = "Saved successfully",
                id = responseId,
                attachments = attachmentIds.Count,
                attachmentIds
            });
        }).DisableAntiforgery();

        // GET /api/responses/{id}/attachments — List attachments for a response
        api.MapGet("/responses/{id:int}/attachments", (int id) =>
        {
            var attachments = DatabaseService.GetAttachmentsByResponseId(id);
            return Results.Ok(attachments);
        });

        // GET /api/attachments/{id} — Download a specific attachment
        api.MapGet("/attachments/{id:int}", (int id) =>
        {
            var info = DatabaseService.GetAttachmentInfo(id);
            if (info == null)
                return Results.NotFound(new { error = $"No attachment found with ID {id}" });

            var data = DatabaseService.GetAttachmentData(id);
            if (data == null)
                return Results.NotFound(new { error = $"Attachment data not found for ID {id}" });

            return Results.File(data, info.FileType, info.FileName);
        });

        // GET /api/responses/search?query=X&source_ai=chatgpt
        api.MapGet("/responses/search", (string query, string? source_ai) =>
        {
            if (string.IsNullOrWhiteSpace(query))
                return Results.BadRequest(new { error = "query parameter is required" });

            var results = DatabaseService.Search(query, source_ai);
            return Results.Ok(results);
        });

        // GET /api/responses/recent?limit=5
        api.MapGet("/responses/recent", (int? limit) =>
        {
            var results = DatabaseService.GetRecent(limit ?? 5);
            return Results.Ok(results);
        });

        // GET /api/responses/export?format=json|markdown&source_ai=optional
        api.MapGet("/responses/export", (string? format, string? source_ai) =>
        {
            var fmt = format ?? "json";
            var responses = DatabaseService.GetAllResponses(source_ai);

            if (responses.Count == 0)
                return Results.Ok(new { message = "No responses to export." });

            if (fmt.Equals("markdown", StringComparison.OrdinalIgnoreCase))
            {
                var sb = new StringBuilder();
                sb.AppendLine("# AI Memory Export");
                sb.AppendLine();
                foreach (var r in responses)
                {
                    sb.AppendLine($"## Entry {r.Id}");
                    sb.AppendLine($"- **Source:** {r.SourceAi}");
                    sb.AppendLine($"- **Date:** {r.CreatedAt[..10]}");
                    if (!string.IsNullOrEmpty(r.Tags))
                        sb.AppendLine($"- **Tags:** {r.Tags}");
                    sb.AppendLine();
                    sb.AppendLine($"**Q:** {r.Question}");
                    sb.AppendLine();
                    sb.AppendLine($"**A:** {r.Answer}");
                    sb.AppendLine();
                    sb.AppendLine("---");
                    sb.AppendLine();
                }
                var mdBytes = Encoding.UTF8.GetBytes(sb.ToString());
                return Results.File(mdBytes, "text/markdown", "ai-memory-export.md");
            }

            // Default: JSON
            var json = JsonSerializer.Serialize(responses, new JsonSerializerOptions { WriteIndented = true });
            var jsonBytes = Encoding.UTF8.GetBytes(json);
            return Results.File(jsonBytes, "application/json", "ai-memory-export.json");
        });

        // DELETE /api/responses/{id}
        api.MapDelete("/responses/{id:int}", (int id) =>
        {
            var result = DatabaseService.Delete(id);
            return result.Contains("deleted")
                ? Results.Ok(new { message = result })
                : Results.NotFound(new { error = result });
        });

        // GET /api/sources
        api.MapGet("/sources", () =>
        {
            var sources = DatabaseService.ListSources();
            return Results.Ok(sources);
        });

        // GET /api/health
        api.MapGet("/health", () =>
        {
            return Results.Ok(new { status = "ok", db = "connected" });
        });
    }
}
