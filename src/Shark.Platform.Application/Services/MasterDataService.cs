using AutoMapper;
using Shark.Platform.Application.Abstractions;
using Shark.Platform.Application.Dtos;
using Shark.Platform.Domain.MasterData;
using Shark.SharedKernel.Abstractions;
using Shark.SharedKernel.Errors;
using Shark.SharedKernel.Guards;
using Shark.SharedKernel.Results;

namespace Shark.Platform.Application.Services;

/// <summary>B01~B05 minimal but real master-data API: create + paged query, with permission and owner scope checks.</summary>
public sealed class MasterDataService
{
    private readonly IRepository<Warehouse> _warehouses;
    private readonly IRepository<Owner> _owners;
    private readonly IRepository<Project> _projects;
    private readonly IRepository<Sku> _skus;
    private readonly IPermissionService _permissions;
    private readonly IMapper _mapper;

    public MasterDataService(IRepository<Warehouse> warehouses, IRepository<Owner> owners,
        IRepository<Project> projects, IRepository<Sku> skus, IPermissionService permissions, IMapper mapper)
    {
        _warehouses = warehouses;
        _owners = owners;
        _projects = projects;
        _skus = skus;
        _permissions = permissions;
        _mapper = mapper;
    }

    public async Task<WarehouseDto> CreateWarehouseAsync(CreateWarehouseRequest request, CancellationToken ct = default)
    {
        await _permissions.EnsurePermissionAsync("master.write", ct);
        Guard.NotEmpty(request.WarehouseCode, nameof(request.WarehouseCode));
        if (await _warehouses.AnyAsync(w => w.WarehouseCode == request.WarehouseCode, ct))
        {
            throw AppException.Conflict(ErrorCodes.PlatformConflict, "Warehouse code already exists.");
        }

        var entity = _mapper.Map<Warehouse>(request);
        await _warehouses.InsertAsync(entity, ct);
        return _mapper.Map<WarehouseDto>(entity);
    }

    public async Task<PagedResult<WarehouseDto>> QueryWarehousesAsync(PagedQuery query, CancellationToken ct = default)
    {
        var page = await _warehouses.PagedAsync(w => !w.IsDeleted, query.Page, query.PageSize, ct);
        return Map(page, _mapper.Map<WarehouseDto>);
    }

    public async Task<OwnerDto> CreateOwnerAsync(CreateOwnerRequest request, CancellationToken ct = default)
    {
        await _permissions.EnsurePermissionAsync("master.write", ct);
        Guard.NotEmpty(request.OwnerCode, nameof(request.OwnerCode));
        if (await _owners.AnyAsync(o => o.OwnerCode == request.OwnerCode, ct))
        {
            throw AppException.Conflict(ErrorCodes.PlatformConflict, "Owner code already exists.");
        }

        var entity = _mapper.Map<Owner>(request);
        await _owners.InsertAsync(entity, ct);
        return _mapper.Map<OwnerDto>(entity);
    }

    public async Task<PagedResult<OwnerDto>> QueryOwnersAsync(PagedQuery query, CancellationToken ct = default)
    {
        var page = await _owners.PagedAsync(o => !o.IsDeleted, query.Page, query.PageSize, ct);
        return Map(page, _mapper.Map<OwnerDto>);
    }

    public async Task<ProjectDto> CreateProjectAsync(CreateProjectRequest request, CancellationToken ct = default)
    {
        await _permissions.EnsurePermissionAsync("master.write", ct);
        await _permissions.EnsureOwnerAccessAsync(request.OwnerId, ct);
        if (await _projects.AnyAsync(p => p.OwnerId == request.OwnerId && p.ProjectCode == request.ProjectCode, ct))
        {
            throw AppException.Conflict(ErrorCodes.PlatformConflict, "Project code already exists for this owner.");
        }

        var entity = _mapper.Map<Project>(request);
        await _projects.InsertAsync(entity, ct);
        return _mapper.Map<ProjectDto>(entity);
    }

    public async Task<PagedResult<ProjectDto>> QueryProjectsAsync(PagedQuery query, CancellationToken ct = default)
    {
        var page = await _projects.PagedAsync(p => !p.IsDeleted, query.Page, query.PageSize, ct);
        return Map(page, _mapper.Map<ProjectDto>);
    }

    public async Task<SkuDto> CreateSkuAsync(CreateSkuRequest request, CancellationToken ct = default)
    {
        await _permissions.EnsurePermissionAsync("master.write", ct);
        await _permissions.EnsureOwnerAccessAsync(request.OwnerId, ct);
        if (await _skus.AnyAsync(s => s.OwnerId == request.OwnerId && s.SkuCode == request.SkuCode, ct))
        {
            throw AppException.Conflict(ErrorCodes.PlatformConflict, "SKU code already exists for this owner.");
        }

        var entity = _mapper.Map<Sku>(request);
        await _skus.InsertAsync(entity, ct);
        return _mapper.Map<SkuDto>(entity);
    }

    public async Task<PagedResult<SkuDto>> QuerySkusAsync(PagedQuery query, CancellationToken ct = default)
    {
        var page = await _skus.PagedAsync(s => !s.IsDeleted, query.Page, query.PageSize, ct);
        return Map(page, _mapper.Map<SkuDto>);
    }

    private static PagedResult<TDto> Map<TEntity, TDto>(PagedResult<TEntity> page, Func<TEntity, TDto> map)
        => new()
        {
            Page = page.Page,
            PageSize = page.PageSize,
            Total = page.Total,
            Items = page.Items.Select(map).ToArray()
        };
}
