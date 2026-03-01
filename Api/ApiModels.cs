namespace AiMemoryMcp.Api;

public class SaveRequest
{
    public string Question { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
    public string SourceAi { get; set; } = "unknown";
    public string Tags { get; set; } = string.Empty;
}
