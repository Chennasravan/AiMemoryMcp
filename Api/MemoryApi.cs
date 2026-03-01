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

            var id = DatabaseService.SaveAndReturnId(
                req.Question, req.Answer, req.SourceAi, req.Tags);

            return Results.Created($"/api/responses/{id}", new { message = "Saved successfully", id });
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
