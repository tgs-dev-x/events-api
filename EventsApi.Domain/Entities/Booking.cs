using EventsApi.Domain.Entities.Enums;

namespace EventsApi.Domain.Entities;

public class Booking
{
    public Guid Id { get; private set; }
    public Guid EventId { get; private set; }
    public BookingStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? ProcessedAt { get; private set; }
    public Event Event { get; private set; }

    private Booking()
    {
        Event = null!;
    }

    public static Booking CreatePending(Guid eventId, DateTime now) => new()
    {
        Id = Guid.NewGuid(),
        EventId = eventId,
        Status = BookingStatus.Pending,
        CreatedAt = now,
        ProcessedAt = null
    };

    public void Confirm(DateTime now)
    {
        if (Status != BookingStatus.Pending)
            throw new InvalidOperationException($"Нельзя подтвердить бронь в статусе {Status}");

        Status = BookingStatus.Confirmed;
        ProcessedAt = now;
    }

    public void Reject(DateTime now)
    {
        if (Status != BookingStatus.Pending)
            throw new InvalidOperationException($"Нельзя отклонить бронь в статусе {Status}");

        Status = BookingStatus.Rejected;
        ProcessedAt = now;
    }
}
