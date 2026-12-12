using APP.Utils;
using DOMAIN.Entities.ShiftHandovers;
using SHARED;

namespace APP.IRepository;

public interface IShiftHandoverRepository
{
    Task<Result<Paginateable<IEnumerable<ShiftHandoverListDto>>>> GetHandovers(int page, int pageSize, ShiftHandoverStatus? status);
    Task<Result<ShiftHandoverDto>> GetHandover(Guid id);
    Task<Result<HandoverOptionsDto>> GetOptions();
    Task<Result<Guid>> CreateHandover(SaveShiftHandoverRequest request);
    Task<Result> UpdateHandover(Guid id, SaveShiftHandoverRequest request);
    Task<Result> DeleteHandover(Guid id, Guid userId);
    Task<Result> HandOver(Guid id);
    Task<Result> Receive(Guid id, ReceiveShiftHandoverRequest request);
}
