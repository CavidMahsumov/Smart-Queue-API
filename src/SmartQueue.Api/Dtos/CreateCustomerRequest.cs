using System.ComponentModel.DataAnnotations;

namespace SmartQueue.Api.Dtos;

public class CreateCustomerRequest
{
    [Required(ErrorMessage = "Ad boş ola bilməz")]
    [MaxLength(100, ErrorMessage = "Ad 100 simvoldan uzun ola bilməz")]
    public string Name { get; set; } = string.Empty;
}
