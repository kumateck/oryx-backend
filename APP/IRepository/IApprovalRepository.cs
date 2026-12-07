using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Users;
using SHARED;

namespace APP.IRepository;

public interface IApprovalRepository
{
    Task<Result<Guid>> CreateApproval(CreateApprovalRequest request, Guid userId);

    Task<Result<ApprovalDto>> GetApproval(Guid approvalId);

    Task<Result<Paginateable<IEnumerable<ApprovalDto>>>> GetApprovals(
        int page,
        int pageSize,
        string searchQuery
    );

    Task<Result> UpdateApproval(CreateApprovalRequest request, Guid approvalId, Guid userId);

    Task<Result> DeleteApproval(Guid approvalId, Guid userId);
    Task<Result> ApproveItem(
        string modelType,
        Guid modelId,
        Guid userId,
        List<Guid> roleIds,
        string comments = null,
        int? contentRevision = null
    );
    Task<Result> RejectItem(
        string modelType,
        Guid modelId,
        Guid userId,
        List<Guid> roleIds,
        string comments = null,
        ResponseRejectionOutcome? responseOutcome = null,
        int? contentRevision = null
    );
    Task<List<ApprovalEntity>> GetEntitiesRequiringApproval(
        Guid userId,
        List<Guid> roleIds,
        string modelType,
        Guid? viewerId = null
    );

    Task<List<UserDto>> GetUsersWithPendingApprovals();

    Task<List<PendingApprovalKey>> GetPendingApprovalKeys(Guid userId, List<Guid> roleIds, Guid? viewerId = null);

    Task<Dictionary<string, int>> GetStatisticsOfEntitiesRequiringApproval(
        Guid userId,
        List<Guid> roleIds
    );

    Task<Result<ApprovalEntity>> GetEntityRequiringApproval(string modelType, Guid modelId);
    List<ResponsibleApprovalStage> GetCurrentApprovalStage(
        List<ResponsibleApprovalStage> stages,
        Guid userId,
        Guid roleId
    );
    Task CreateInitialApprovalsAsync(string modelType, Guid modelId, Guid? triggeringActorId = null);
    Task ProcessApprovalEscalations(Guid userId, Guid roleId);
    Task<Result> TransferApprovalRights(TransferApprovalRequest request, Guid actor);
    Task<List<UserDto>> GetUsersOnApprovalRecord();
}
