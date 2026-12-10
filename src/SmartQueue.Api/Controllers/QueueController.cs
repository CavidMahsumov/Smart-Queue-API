using Microsoft.AspNetCore.Mvc;
using SmartQueue.Api.Dtos;
using SmartQueue.Api.Services;

namespace SmartQueue.Api.Controllers;

[ApiController]
[Route("api/queue")]
[Produces("application/json")]
public class QueueController : ControllerBase
{
    private readonly IQueueService _queue;

    public QueueController(IQueueService queue) => _queue = queue;

    /// Müştərini növbəyə əlavə edir.
    [HttpPost]
    [ProducesResponseType(typeof(CustomerResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Add(CreateCustomerRequest request)
    {
        var created = await _queue.AddAsync(request.Name);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// Gözləyən müştəriləri sıra ilə qaytarır.
    [HttpGet]
    [ProducesResponseType(typeof(List<CustomerResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetWaiting() => Ok(await _queue.GetWaitingAsync());

    /// Müştərini və növbədəki yerini qaytarır.
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(CustomerResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id)
    {
        var customer = await _queue.GetByIdAsync(id);
        return customer is null
            ? Problem(statusCode: 404, title: "Müştəri tapılmadı")
            : Ok(customer);
    }

    /// Növbəti müştərini çağırır: hazırkı Serving → Completed, sıradakı Waiting → Serving.
    [HttpPost("next")]
    [ProducesResponseType(typeof(CustomerResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Next()
    {
        var next = await _queue.CallNextAsync();
        return next is null
            ? Problem(statusCode: 404, title: "Növbədə gözləyən müştəri yoxdur")
            : Ok(next);
    }

    /// Gözləyən müştərini növbədən silir.
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Remove(int id)
    {
        return await _queue.RemoveAsync(id) switch
        {
            DeleteResult.Deleted => NoContent(),
            DeleteResult.NotFound => Problem(statusCode: 404, title: "Müştəri tapılmadı"),
            _ => Problem(statusCode: 409, title: "Yalnız gözləyən (Waiting) müştəri silinə bilər")
        };
    }
}
