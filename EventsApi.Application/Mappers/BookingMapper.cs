using EventsApi.Application.Dtos;
using EventsApi.Application.Extensions;
using EventsApi.Domain.Entities;
using EventsApi.Domain.Entities.Enums;
using Riok.Mapperly.Abstractions;

namespace EventsApi.Application.Mappers;

[Mapper]
internal sealed partial class BookingMapper
{
    [MapProperty(nameof(Booking.Status), nameof(BookingDto.StatusDescription))]
    [MapperIgnoreSource(nameof(Booking.Event))]
    public partial BookingDto ToDto(Booking model);

    private string MapStatusDescription(BookingStatus status)
        => status.GetDescription();
}
