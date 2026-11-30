namespace WorkflowAutomation.Domain.DTO
{
    public class PurchaseRequestResponseDTO
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public string Description { get; set; } = string.Empty;
        public int CreatedByUserId { get; set; }
        public bool IsActive { get; set; }
        [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
        public RequestStatus Status { get; set; }
        public string? Remarks { get; set; }
        public int? ActionByUserId { get; set; }
        public DateTime? ActionDate { get; set; }
        public DateTime CreatedDate { get; set; }
        public string? CreatedByName { get; set; }
        public string? ActionByName { get; set; }
        public GetUserDTO? User { get; set; }
    }
}
