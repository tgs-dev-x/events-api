using EventsApi.Domain.Entities;
using EventsApi.Domain.Entities.Enums;
using EventsApi.Dtos;
using Riok.Mapperly.Abstractions;

namespace EventsApi.Mappers;

[Mapper]
public partial class BookingMapper
{
    [MapProperty(nameof(Booking.Status), nameof(BookingDto.StatusDescription))]
    [MapperIgnoreSource(nameof(Booking.Event))]
    public partial BookingDto ToDto(Booking model);

    private string MapStatusDescription(BookingStatus status)
        => status.GetDescription();
}
