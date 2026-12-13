using APP.Utils;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndTechnologyTransfers;
using DOMAIN.Entities.RndTrialBatches;
using SHARED;

namespace APP.IRepository;

/// <summary>Technology transfer, and the drafts it hands to Production and Quality.</summary>
public interface IRndTransferService
{
    Task<Result<Paginateable<IEnumerable<RndTechnologyTransferSummaryDto>>>> GetTransfers(int page, int pageSize, Guid? projectId, RndTechnologyTransferStatus? status);
    Task<Result<RndTechnologyTransferDto>> GetTransfer(Guid id);
    Task<Result<Guid>> Create(CreateRndTechnologyTransferRequest request, Guid userId);
    Task<Result> Start(Guid id, Guid userId);
    Task<Result> Complete(Guid id, SignRndRequest request, Guid userId);
    Task<Result> Cancel(Guid id, RndTrialReasonRequest request, Guid userId);
    Task<Result<Paginateable<IEnumerable<RndProductionDraftSummaryDto>>>> GetDrafts(int page, int pageSize, string searchQuery, RndProductionDraftStatus? status, RndProductionDraftKind? kind);
    Task<Result<RndProductionDraftDto>> GetDraft(Guid id);
    Task<Result> ApproveForProduction(Guid draftId, SignRndRequest request, Guid userId);
    Task<Result> Release(Guid draftId, SignRndRequest request, Guid userId);
    Task<Result> Reject(Guid draftId, RndProductionDraftStatus waiting, RejectRndProductionDraftRequest request, Guid userId);
}
