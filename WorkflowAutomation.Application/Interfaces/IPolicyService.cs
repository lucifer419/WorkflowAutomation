using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Application.Interfaces
{
    public interface IPolicyService
    {
        Task<PolicyDocumentDTO> UploadAsync(int userId, Stream content, string fileName, long length);
        Task<PolicyDocumentDTO> ReplaceAsync(int id, int userId, Stream content, string fileName, long length);
        Task<PolicyDocumentDTO> ReindexAsync(int id, int userId);
        Task DeleteAsync(int id, int userId);
        Task<PagedResult<PolicyDocumentDTO>> SearchAsync(PolicyFilter filter);
        Task<PolicyFileDTO> GetFileAsync(int id);

        Task<PolicyAnswerDTO> AskAsync(int userId, string role, AskPolicyRequest request);
        Task<PagedResult<PolicyChatDTO>> GetChatsAsync(int userId, PageQuery query);
        Task<List<PolicyChatMessageDTO>> GetChatMessagesAsync(int userId, int chatId);
        Task DeleteChatAsync(int userId, int chatId);
    }
}
