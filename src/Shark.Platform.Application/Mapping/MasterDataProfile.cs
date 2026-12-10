using AutoMapper;
using Shark.Platform.Application.Dtos;
using Shark.Platform.Domain.MasterData;

namespace Shark.Platform.Application.Mapping;

/// <summary>DTOs and entities are always separated (docs 2.4). AutoMapper is kept from the legacy stack.</summary>
public sealed class MasterDataProfile : Profile
{
    public MasterDataProfile()
    {
        CreateMap<CreateWarehouseRequest, Warehouse>()
            .ForMember(d => d.Status, o => o.MapFrom(_ => "Active"));
        CreateMap<Warehouse, WarehouseDto>();

        CreateMap<CreateOwnerRequest, Owner>()
            .ForMember(d => d.Status, o => o.MapFrom(_ => "Active"));
        CreateMap<Owner, OwnerDto>();

        CreateMap<CreateProjectRequest, Project>()
            .ForMember(d => d.Status, o => o.MapFrom(_ => "Active"));
        CreateMap<Project, ProjectDto>();

        CreateMap<CreateSkuRequest, Sku>()
            .ForMember(d => d.Status, o => o.MapFrom(_ => "Active"));
        CreateMap<Sku, SkuDto>();
    }
}
