using SmartQueue.Api.Dtos;

namespace SmartQueue.Api.Services;

public interface IQueueService
{
    Task<CustomerResponse> AddAsync(string name);
    Task<List<CustomerResponse>> GetWaitingAsync();
    Task<CustomerResponse?> GetByIdAsync(int id);
    Task<CustomerResponse?> CallNextAsync();
    Task<DeleteResult> RemoveAsync(int id);
}

public enum DeleteResult { Deleted, NotFound, NotWaiting }
