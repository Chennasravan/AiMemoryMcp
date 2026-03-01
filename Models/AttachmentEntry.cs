namespace AiMemoryMcp.Models;

public class AttachmentEntry
{
    public int Id { get; set; }
    public int ResponseId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string FileType { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
}
