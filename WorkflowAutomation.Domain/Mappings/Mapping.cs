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
            CreateMap<PurchaseRequest, PurchaseRequestResponseDTO>()
                .ForMember(d => d.CreatedByName, o => o.MapFrom(s => s.User == null ? null : s.User.FirstName + " " + s.User.LastName))
                .ForMember(d => d.ActionByName, o => o.Ignore());
        }
    }
}
