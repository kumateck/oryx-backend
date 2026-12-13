using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndMaterials;
using DOMAIN.Entities.RndTrialBatches;
using SHARED;

namespace APP.IRepository;

/// <summary>Stock lots on a trial: asked for, issued by the store, weighed, checked by a second person and accounted for.</summary>
public interface IRndMaterialService
{
    /// <summary>What the trial needs and what its department's store has free.</summary>
    Task<Result<List<RndTrialStockDto>>> GetStock(Guid trialId);
    /// <summary>Raises ordinary stock requisitions to the trial's department and sets the stock aside.</summary>
    Task<Result> Request(Guid trialId, RequestRndMaterialsRequest request, Guid userId);
    Task<Result> Cancel(Guid trialId, Guid requisitionId, RndTrialReasonRequest request, Guid userId);
    Task<Result<Guid>> Weigh(Guid lotId, WeighRndMaterialRequest request, Guid userId);
    Task<Result> CheckWeighing(Guid lotId, Guid weighingId, SignRndRequest request, Guid userId);
    Task<Result> Reconcile(Guid lotId, ReconcileRndMaterialRequest request, Guid userId);
}
