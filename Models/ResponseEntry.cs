namespace AiMemoryMcp.Models;

public class ResponseEntry
{
    public int Id { get; set; }
    public string Question { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
    public string SourceAi { get; set; } = "unknown";
    public string Tags { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
    public int AttachmentCount { get; set; }
    public bool IsStale { get; set; }
    public List<AttachmentEntry> Attachments { get; set; } = new();
}
