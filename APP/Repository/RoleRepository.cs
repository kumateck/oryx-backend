using APP.Extensions;
using APP.IRepository;
using APP.Services.Authorization;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public class RoleRepository(ApplicationDbContext context, IMapper mapper, UserManager<User> userManager, RoleManager<Role> roleManager, IPermissionRepository permissionRepository)
    : IRoleRepository
{
    public async Task<Result<List<RoleDto>>> GetRoles()
    {
        var roles = await context.Roles.ToListAsync();
        return roles.Select(mapper.Map<RoleDto>).ToList();
    }

    public async Task<Result<Paginateable<IEnumerable<RoleDto>>>> GetRoles(int page, int pageSize, string searchQuery)
    {
        var roles = context.Roles.AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            roles = roles.WhereSearch(searchQuery, q => q.Name, q => q.DisplayName);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            roles,
            page,
            pageSize,
            mapper.Map<RoleDto>
        );
    }

    public async Task<Result<Paginateable<List<RolePermissionDto>>>> GetRolesWithPermissions(int page, int pageSize,
        string searchQuery)
    {
        var result = await GetRoles(page, pageSize, searchQuery);
        var roles = mapper.Map<Paginateable<List<RolePermissionDto>>>(result.Value);
        foreach (var role in roles.Data)
        {
            role.Permissions = await permissionRepository.GetPermissionByRole(role.Id);
        }

        return roles;
    }

    public async Task<Result<RolePermissionDto>> GetRole(Guid id)
    {
        var entity = await context.Roles.FirstOrDefaultAsync(item => item.Id == id);
        if (entity is null) return RoleErrors.NotFound(id);
        var role = mapper.Map<RolePermissionDto>(entity);
        role.Permissions = await permissionRepository.GetPermissionByRole(role.Id);
        return role;
    }

    public async Task<Result> CreateRole(CreateRoleRequest request, Guid userId)
    {
        var newRole = new Role
        {
            Name = request.Name.Trim(),
            DisplayName = request.Name.Trim().Capitalize(),
            CreatedById = userId,
            Type = request.Type,
            CreatedAt = DateTime.UtcNow
        };

        if (!await IsValidRoleName(request.Name))
            return RoleErrors.InvalidRoleName(request.Name);

        await using var transaction = await context.Database.BeginTransactionAsync();
        var result = await roleManager.CreateAsync(newRole);

        if (!result.Succeeded)
        {
            return Error.Failure("Role.Create", $"{result.Errors.First()}");
        }

        var permissionResult = await permissionRepository.UpdateRolePermissions(request.Permissions, newRole.Id, userId, PermissionKeys.CanCreateRole);
        if (permissionResult.IsFailure) return permissionResult;
        await transaction.CommitAsync();
        return Result.Success();
    }

    public async Task<Result> UpdateRole(UpdateRoleRequest request, Guid id, Guid userid)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();
        var role = await context.Roles.FirstOrDefaultAsync(r => r.Id == id);
        if (role == null) return RoleErrors.NotFound(id);
        if (role.IsManager) return RoleErrors.IsManager;

        var name = request.Name.Trim();
        var normalized = roleManager.NormalizeKey(name);
        if (await context.Roles.IgnoreQueryFilters().AnyAsync(other =>
                other.Id != id && (other.NormalizedName == normalized || other.Name == name)))
            return RoleErrors.InvalidRoleName(name);

        var actor = await CurrentPermissionSet.Load(context, userid);
        if (AccessGuard.Missing(actor, PermissionKeys.CanEditRole, "edit roles") is { } denied) return denied;

        role.Name = name;
        role.DisplayName = request.DisplayName;
        role.NormalizedName = normalized;
        role.Type = request.Type;
        role.LastUpdatedById = userid;
        role.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        await transaction.CommitAsync();

        return Result.Success();
    }

    public async Task<Result<RoleUsageDto>> CheckRole(Guid id)
    {
        var role = await context.Roles.FirstOrDefaultAsync(item => item.Id == id);
        if (role is null) return RoleErrors.NotFound(id);

        var usersWithRole = await userManager.GetUsersInRoleAsync(role.Name);
        return new RoleUsageDto(usersWithRole.Count != 0);
    }

    public async Task<Result> DeleteRole(Guid id, Guid userId)
    {
        var role = await context.Roles.FirstOrDefaultAsync(item => item.Id == id);
        if (role == null) return RoleErrors.NotFound(id);

        if (role.IsManager) return RoleErrors.IsManager;
        
        if(await context.UserRoles.AnyAsync(r => r.RoleId == role.Id))
            return Error.Validation("Role.Delete", 
                "This role cannot be deleted as it is currently assigned to users." +
                " Kindly unassign this roles from users before deleting");

        role.DeletedAt = DateTime.UtcNow;
        role.LastUpdatedById = userId;
        context.Roles.Update(role);
        await context.SaveChangesAsync();

        return Result.Success();
    }

    private async Task<bool> IsValidRoleName(string roleName)
    {
        var role = await context.Roles.FirstOrDefaultAsync(r => r.Name == roleName);
        return role == null;
    }
}
