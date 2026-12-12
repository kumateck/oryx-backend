using APP.Utils;
using DOMAIN.Entities.ShiftSwaps;
using SHARED;

namespace APP.IRepository;

public interface IShiftSwapRepository
{
    Task<Result<MyShiftsDto>> GetMyShifts(DateTime? from, DateTime? to);
    Task<Result<List<ShiftSwapDto>>> GetMySwaps();
    Task<Result<List<SwapColleagueDto>>> GetColleagues(Guid assignmentId);
    Task<Result<List<MyShiftDto>>> GetColleagueShifts(Guid assignmentId, Guid employeeId);
    Task<Result<Guid>> RequestSwap(CreateShiftSwapRequest request);
    Task<Result> AcceptSwap(Guid id);
    Task<Result> DeclineSwap(Guid id);
    Task<Result> CancelSwap(Guid id);

    Task<Result<Paginateable<IEnumerable<ShiftSwapDto>>>> GetSwaps(int page, int pageSize, ShiftSwapStatus? status);
    Task<Result> ApproveSwap(Guid id, string comment);
    Task<Result> RejectSwap(Guid id, string comment);
}
