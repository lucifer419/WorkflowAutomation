namespace WorkflowAutomation.Infrastructure.Rag
{
    // Bound from the "Rag" section of appsettings.json.
    public class RagOptions
    {
        public string OllamaUrl { get; set; } = "http://localhost:11434";
        public string ChatModel { get; set; } = "llama3.1";
        public string EmbeddingModel { get; set; } = "nomic-embed-text";
        public string StoragePath { get; set; } = "App_Data/policies";
        public int MaxFileSizeMb { get; set; } = 20;
        public int ChunkSize { get; set; } = 1000;
        public int ChunkOverlap { get; set; } = 200;
        public int TopK { get; set; } = 5;
        public int HistoryMessages { get; set; } = 6;
    }
}
