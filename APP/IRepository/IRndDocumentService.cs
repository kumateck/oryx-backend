using APP.Utils;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndTrialBatches;
using SHARED;

namespace APP.IRepository;

/// <summary>
/// Writing, reviewing and approving R&amp;D documents. The permission for each task depends on the kind of document, which
/// is read from the stored record and never taken from the caller.
/// </summary>
public interface IRndDocumentService
{
    Task<Result<Paginateable<IEnumerable<RndDocumentSummaryDto>>>> GetDocuments(
        int page, int pageSize, string searchQuery, RndDocumentKind kind, RndDocumentStatus? status, Guid? projectId, Guid userId);
    Task<Result<RndDocumentDto>> GetDocument(Guid id, Guid userId);
    Task<Result<Guid>> Create(CreateRndDocumentRequest request, Guid userId);
    Task<Result> Save(Guid id, SaveRndDocumentRequest request, Guid userId);
    Task<Result> Submit(Guid id, Guid userId);
    Task<Result> SendBack(Guid id, RndTrialReasonRequest request, Guid userId);
    Task<Result> Review(Guid id, SignRndRequest request, Guid userId);
    Task<Result> Approve(Guid id, SignRndRequest request, Guid userId);
    Task<Result<Guid>> NewVersion(Guid id, RndTrialReasonRequest request, Guid userId);
    Task<Result> Withdraw(Guid id, RndTrialReasonRequest request, Guid userId);
}
