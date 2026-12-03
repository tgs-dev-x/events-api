using EventsApi.Common.Pagination;
using EventsApi.Common.Sorting;
using EventsApi.Data;
using EventsApi.Data.Queries;
using EventsApi.Dtos;
using EventsApi.Exceptions;
using EventsApi.Extensions;
using EventsApi.Filtering;
using EventsApi.Mappers;
using EventsApi.Models;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace EventsApi.Services;

public class EventService : IEventService
{
    private readonly EventMapper _eventMapper;
    private readonly AppDbContext _dbContext;
    private readonly IValidator<EventSaveDto> _saveDtoValidator;
    private readonly BookingSynchronization _synchronization;

    public EventService(EventMapper eventMapper, AppDbContext dbContext, IValidator<EventSaveDto> saveDtoValidator, BookingSynchronization synchronization)
    {
        _eventMapper = eventMapper;
        _dbContext = dbContext;
        _saveDtoValidator = saveDtoValidator;
        _synchronization = synchronization;
    }

    public async Task<EventDto> CreateAsync(EventSaveDto? saveDto, CancellationToken cancellationToken)
    {
        _saveDtoValidator.ValidateOrThrow(saveDto);

        var model = _eventMapper.SaveDtoToModel(saveDto);

        _dbContext.Events.Add(model);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return _eventMapper.ToDto(model);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await _synchronization.Gate.WaitAsync();
        try
        {
            int deletedRows = await _dbContext.Events
                .Where(e => e.Id == id)
                .ExecuteDeleteAsync(cancellationToken);
            if (deletedRows == 0)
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
        var query = _dbContext.Events.AsNoTracking();

        query = EventQueryBuilder.ApplyFilter(query, criteria);

        var totalCount = await query.CountAsync();

        var items = await EventQueryBuilder.ApplySort(query, sorts)
           .ApplyPagination(pageParameters)
           .ToListAsync(cancellationToken);

        return new PaginatedResult<EventDto>
        {
            Items = items.Select(_eventMapper.ToDto).ToList(),
            Page = pageParameters.GetNormalizedPage(),
            PageSize = pageParameters.GetNormalizedPageSize(),
            TotalCount = totalCount
        };
    }

    public async Task<EventDto> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var model = await _dbContext.Events
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

        if (model is null)
            throw new NotFoundException(nameof(Event), id);
        return _eventMapper.ToDto(model);
    }

    public async Task UpdateAsync(Guid id, EventSaveDto? saveDto, CancellationToken cancellationToken)
    {
        _saveDtoValidator.ValidateOrThrow(saveDto);

        await _synchronization.Gate.WaitAsync(cancellationToken);
        try
        {
            var model = await _dbContext.Events
                .FirstOrDefaultAsync(e => e.Id == id, cancellationToken)
                ?? throw new NotFoundException(nameof(Event), id);

            model.ChangeTotalSeats(saveDto.TotalSeats!.Value);
            _eventMapper.SaveDtoToModel(saveDto, model);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            _synchronization.Gate.Release();
        }
    }
}
