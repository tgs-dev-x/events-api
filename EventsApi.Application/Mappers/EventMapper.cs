using EventsApi.Application.Dtos;
using EventsApi.Domain.Entities;
using Riok.Mapperly.Abstractions;

namespace EventsApi.Application.Mappers;

[Mapper]
internal sealed partial class EventMapper
{
    [MapperIgnoreSource(nameof(Event.Bookings))]
    public partial EventDto ToDto(Event model);

    [MapperIgnoreTarget(nameof(Event.Id))]
    [MapperIgnoreTarget(nameof(Event.AvailableSeats))]
    [MapperIgnoreTarget(nameof(Event.Bookings))]
    public partial Event SaveDtoToModel(EventSaveDto? saveDto);

    [MapperIgnoreTarget(nameof(Event.Id))]
    [MapperIgnoreTarget(nameof(Event.TotalSeats))]
    [MapperIgnoreTarget(nameof(Event.AvailableSeats))]
    [MapperIgnoreTarget(nameof(Event.Bookings))]
    [MapperIgnoreSource(nameof(EventSaveDto.TotalSeats))]
    public partial void SaveDtoToModel(EventSaveDto? saveDto, Event model);

}
