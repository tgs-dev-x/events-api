using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace EventsApi.Dtos;

[ValidateNever]
public record EventSaveDto
{
    public string? Title { get; init; }
    public string? Description { get; init; }
    public DateTime? StartAt { get; init; }
    public DateTime? EndAt { get; init; }
    public int? TotalSeats { get; init; }
}
