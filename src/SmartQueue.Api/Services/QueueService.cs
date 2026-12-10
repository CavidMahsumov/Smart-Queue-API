using Microsoft.EntityFrameworkCore;
using SmartQueue.Api.Data;
using SmartQueue.Api.Dtos;
using SmartQueue.Api.Models;

namespace SmartQueue.Api.Services;

public class QueueService : IQueueService
{
    private readonly AppDbContext _db;

    public QueueService(AppDbContext db) => _db = db;

    public async Task<CustomerResponse> AddAsync(string name)
    {
        var customer = new Customer { Name = name.Trim() };
        _db.Customers.Add(customer);
        await _db.SaveChangesAsync();

        return ToResponse(customer, await GetPositionAsync(customer));
    }

    public async Task<List<CustomerResponse>> GetWaitingAsync()
    {
        var waiting = await _db.Customers.AsNoTracking()
            .Where(c => c.Status == QueueStatus.Waiting)
            .OrderBy(c => c.CreatedAt).ThenBy(c => c.Id)
            .ToListAsync();

        return waiting.Select((c, i) => ToResponse(c, i + 1)).ToList();
    }

    public async Task<CustomerResponse?> GetByIdAsync(int id)
    {
        var customer = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
        if (customer is null) return null;

        return ToResponse(customer, await GetPositionAsync(customer));
    }

    private const long NextLockKey = 7_001;

    public async Task<CustomerResponse?> CallNextAsync()
    {
        await using var tx = await _db.Database.BeginTransactionAsync();

        // eyni anda gələn /next-lər burda bir-bir gözləyir, commit olanda lock özü açılır
        await _db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({NextLockKey})");

        // indiki müştərinin işi bitdi
        await _db.Customers
            .Where(c => c.Status == QueueStatus.Serving)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, QueueStatus.Completed));

        // ən köhnə gözləyəni götürüb elə burda Serving edirəm, select ilə update arasında boşluq qalmasın
        // SKIP LOCKED: sətri başqası (məs. delete) tutubsa gözləmir, keçir
        var next = (await _db.Customers
            .FromSqlRaw("""
                UPDATE customers SET status = 'Serving'
                WHERE id = (
                    SELECT id FROM customers
                    WHERE status = 'Waiting'
                    ORDER BY created_at, id
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED
                )
                RETURNING *
                """)
            .AsNoTracking()
            .ToListAsync())
            .FirstOrDefault();

        await tx.CommitAsync();

        return next is null ? null : ToResponse(next, null);
    }

    public async Task<DeleteResult> RemoveAsync(int id)
    {
        // yoxlama da silmə də bir sorğuda, yoxsa /next ilə eyni anda gəlsə çağırılmış adamı silə bilər
        var deleted = await _db.Customers
            .Where(c => c.Id == id && c.Status == QueueStatus.Waiting)
            .ExecuteDeleteAsync();

        if (deleted > 0) return DeleteResult.Deleted;

        var exists = await _db.Customers.AnyAsync(c => c.Id == id);
        return exists ? DeleteResult.NotWaiting : DeleteResult.NotFound;
    }

    private async Task<int?> GetPositionAsync(Customer c)
    {
        if (c.Status != QueueStatus.Waiting) return null;

        var ahead = await _db.Customers.CountAsync(x =>
            x.Status == QueueStatus.Waiting &&
            (x.CreatedAt < c.CreatedAt || (x.CreatedAt == c.CreatedAt && x.Id < c.Id)));

        return ahead + 1;
    }

    private static CustomerResponse ToResponse(Customer c, int? position) =>
        new(c.Id, c.Name, c.Status.ToString(), c.CreatedAt, position);
}
