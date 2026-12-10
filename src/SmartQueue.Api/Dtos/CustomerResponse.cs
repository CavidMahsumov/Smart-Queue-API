namespace SmartQueue.Api.Dtos;

/// <param name="Id">Müştərinin ID-si</param>
/// <param name="Name">Müştərinin adı</param>
/// <param name="Status">Waiting, Serving və ya Completed</param>
/// <param name="CreatedAt">Növbəyə yazıldığı vaxt (UTC)</param>
/// <param name="Position">Növbədəki yer (1-ci, 2-ci...). Yalnız Waiting üçün dolu, qalanlarda null.</param>
public record CustomerResponse(int Id, string Name, string Status, DateTime CreatedAt, int? Position);
