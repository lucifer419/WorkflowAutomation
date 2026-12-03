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
        // Characters (~4 chars = 1 token). 2400 chars ~ 600 tokens. Re-index documents after changing.
        public int ChunkSize { get; set; } = 2400;
        public int ChunkOverlap { get; set; } = 400;
        // Max chunks sent to the LLM.
        public int TopK { get; set; } = 3;
        // Chunks with cosine similarity (1 - distance) below this are dropped.
        public double MinSimilarity { get; set; } = 0.5;
        // Chunks more than this below the best chunk's similarity are dropped.
        public double MaxSimilarityGap { get; set; } = 0.12;
        // nomic-embed-text works best with these task prefixes. Re-index documents after changing.
        public string QueryPrefix { get; set; } = "search_query: ";
        public string DocumentPrefix { get; set; } = "search_document: ";
        // 0 = same answer every time.
        public double Temperature { get; set; } = 0;
        // Previous chat messages sent to the LLM (retrieval uses only the current question).
        public int HistoryMessages { get; set; } = 4;
    }
}
