using EventsApi.Application.Common.Pagination;
using EventsApi.Application.Common.Sorting;
using EventsApi.Application.Data;
using EventsApi.Application.Data.Repositories;
using EventsApi.Application.Dtos;
using EventsApi.Application.Extensions;
using EventsApi.Application.Filtering;
using EventsApi.Application.Mappers;
using EventsApi.Domain.Entities;
using EventsApi.Domain.Exceptions;
using FluentValidation;

namespace EventsApi.Application.Services;

internal sealed class EventService : IEventService
{
    private readonly EventMapper _eventMapper;
    private readonly IEventRepository _eventRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IValidator<EventSaveDto> _saveDtoValidator;
    private readonly BookingSynchronization _synchronization;

    public EventService(EventMapper eventMapper, IEventRepository eventRepository, IUnitOfWork unitOfWork, IValidator<EventSaveDto> saveDtoValidator, BookingSynchronization synchronization)
    {
        _eventMapper = eventMapper;
        _eventRepository = eventRepository;
        _unitOfWork = unitOfWork;
        _saveDtoValidator = saveDtoValidator;
        _synchronization = synchronization;
    }

    public async Task<EventDto> CreateAsync(EventSaveDto? saveDto, CancellationToken cancellationToken)
    {
        _saveDtoValidator.ValidateOrThrow(saveDto);

        var model = _eventMapper.SaveDtoToModel(saveDto);

        _eventRepository.Add(model);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return _eventMapper.ToDto(model);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await _synchronization.Gate.WaitAsync(cancellationToken);
        try
        {
            if (!await _eventRepository.DeleteAsync(id, cancellationToken))
                throw new NotFoundException(nameof(Event), id);
        }
        finally
        {
            _synchronization.Gate.Release();
        }
    }

    public async Task<PaginatedResult<EventDto>> GetByFilterAsync(EventSearchCriteria criteria,
        IReadOnlyList<SortOrder<EventSortField>> sorts,
        PageParameters pageParameters,
        CancellationToken cancellationToken)
    {
        var pagedItems = await _eventRepository.FindByFilterAsync(
            criteria,
            sorts,
            pageParameters,
            cancellationToken);

        return new PaginatedResult<EventDto>
        {
            Items = pagedItems.Items.Select(_eventMapper.ToDto).ToList(),
            Page = pagedItems.Page,
            PageSize = pagedItems.PageSize,
            TotalCount = pagedItems.TotalCount
        };
    }

    public async Task<EventDto> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var model = await _eventRepository.FindByIdAsync(id, trackChanges: false, cancellationToken)
        ?? throw new NotFoundException(nameof(Event), id);

        return _eventMapper.ToDto(model);
    }

    public async Task UpdateAsync(Guid id, EventSaveDto? saveDto, CancellationToken cancellationToken)
    {
        _saveDtoValidator.ValidateOrThrow(saveDto);

        await _synchronization.Gate.WaitAsync(cancellationToken);
        try
        {
            var model = await _eventRepository.FindByIdAsync(id, trackChanges: true, cancellationToken)
                ?? throw new NotFoundException(nameof(Event), id);

            model.ChangeTotalSeats(saveDto.TotalSeats!.Value);
            _eventMapper.SaveDtoToModel(saveDto, model);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            _synchronization.Gate.Release();
        }
    }
}
