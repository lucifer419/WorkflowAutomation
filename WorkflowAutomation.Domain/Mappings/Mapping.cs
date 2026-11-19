using AutoMapper;
using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Domain.Mappings
{
    public class Mapping : Profile
    {
        public Mapping()
        {
            CreateMap<GetUserDTO, User>().ReverseMap();
            CreateMap<PurchaseRequestDTO, PurchaseRequest>().ReverseMap();
            CreateMap<PurchaseRequest, PurchaseRequestResponseDTO>();
        }
    }
}
