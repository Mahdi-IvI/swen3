namespace GenAiWorker;

public class GeminiOptions
{
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gemini-3.5-flash-lite";
    public string BaseAddress { get; set; } = "https://generativelanguage.googleapis.com/v1beta/";
}
