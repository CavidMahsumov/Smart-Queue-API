namespace SmartQueue.Api.Models;

public class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public QueueStatus Status { get; set; } = QueueStatus.Waiting;
}
