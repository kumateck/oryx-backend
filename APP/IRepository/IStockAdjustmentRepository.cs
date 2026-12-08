using APP.Utils;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.StockAdjustments;
using SHARED;

namespace APP.IRepository;

public interface IStockAdjustmentRepository
{
    Task<Result<Paginateable<IEnumerable<CollectionItemDto>>>> GetMaterialOptions(
        Guid userId, MaterialKind kind, int page, int pageSize, string searchQuery);
    Task<Result<StockAdjustmentSummaryDto>> CreateStockAdjustment(
        CreateStockAdjustmentRequest request,
        Guid userId
    );
    Task<Result<Paginateable<IEnumerable<StockAdjustmentSummaryDto>>>> GetStockAdjustments(
        int page,
        int pageSize,
        string searchQuery,
        bool? approved = null,
        StockAdjustmentTarget? targetType = null
    );
    Task<Result<StockAdjustmentDetailDto>> GetStockAdjustment(Guid id);
    Task<Result> ApplyStockAdjustment(Guid adjustmentId, Guid userId);
}
