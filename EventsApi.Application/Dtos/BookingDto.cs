using EventsApi.Domain.Entities.Enums;

namespace EventsApi.Application.Dtos;

public record BookingDto(
    Guid Id,
    Guid EventId,
    BookingStatus Status,
    string StatusDescription,
    DateTime CreatedAt,
    DateTime? ProcessedAt);
