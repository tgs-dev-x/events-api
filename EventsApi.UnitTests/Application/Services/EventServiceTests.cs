using EventsApi.Application.Common.Pagination;
using EventsApi.Application.Common.Sorting;
using EventsApi.Application.Data;
using EventsApi.Application.Data.Repositories;
using EventsApi.Application.Dtos;
using EventsApi.Application.Filtering;
using EventsApi.Application.Mappers;
using EventsApi.Application.Services;
using EventsApi.Application.Validation;
using EventsApi.Domain.Entities;
using EventsApi.Domain.Exceptions;
using NSubstitute;

namespace EventsApi.UnitTests.Application.Services;

public class EventServiceTests
{
    private static CancellationToken TestToken =>
    TestContext.Current.CancellationToken;

    private static readonly DateTime DefaultStart = new(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DefaultEnd = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
    private const int DefaultTotalSeats = 10;

    private readonly IEventRepository _eventRepository = Substitute.For<IEventRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly EventService _service;

    public EventServiceTests()
    {
        _service = new EventService(
            new EventMapper(),
            _eventRepository,
            _unitOfWork,
            new EventSaveDtoValidator(),
            new BookingSynchronization());
    }

    [Fact]
    public async Task CreateAsync_ValidDto_CallsAddAndReturnsMappedResult()
    {
        Event? addedEvent = null;

        _eventRepository
            .When(r => r.Add(Arg.Any<Event>()))
            .Do(call => addedEvent = call.Arg<Event>());

        var result = await _service.CreateAsync(GetValidDto(), TestToken);

        addedEvent.Should().NotBeNull();
        addedEvent!.Id.Should().NotBeEmpty();
        addedEvent.Title.Should().Be("Концерт");
        addedEvent.StartAt.Should().Be(DefaultStart);
        addedEvent.EndAt.Should().Be(DefaultEnd);
        addedEvent.TotalSeats.Should().Be(DefaultTotalSeats);
        addedEvent.AvailableSeats.Should().Be(DefaultTotalSeats);

        result.Id.Should().Be(addedEvent.Id);
        result.Title.Should().Be("Концерт");
        result.StartAt.Should().Be(DefaultStart);
        result.EndAt.Should().Be(DefaultEnd);
        result.TotalSeats.Should().Be(DefaultTotalSeats);
        result.AvailableSeats.Should().Be(DefaultTotalSeats);

        _eventRepository.Received(1).Add(Arg.Any<Event>());
        await _unitOfWork.Received(1).SaveChangesAsync(TestToken);
    }

    [Fact]
    public async Task CreateAsync_NullDto_ThrowsDataValidationExAndDoesNotSave()
    {
        var act = () => _service.CreateAsync(null, TestToken);

        await act.Should().ThrowAsync<DataValidationException>();

        _eventRepository.DidNotReceive().Add(Arg.Any<Event>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_EndBeforeStart_ThrowsDataValidationExAndDoesNotSave()
    {
        var dto = new EventSaveDto
        {
            Title = "Концерт",
            StartAt = DefaultEnd,
            EndAt = DefaultStart,
            TotalSeats = DefaultTotalSeats
        };

        var act = () => _service.CreateAsync(dto, TestToken);

        await act.Should().ThrowAsync<DataValidationException>();

        _eventRepository.DidNotReceive().Add(Arg.Any<Event>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_EndEqualsStart_ThrowsDataValidationEx()
    {
        var dto = new EventSaveDto
        {
            Title = "Концерт",
            StartAt = DefaultStart,
            EndAt = DefaultStart,
            TotalSeats = DefaultTotalSeats
        };

        var act = () => _service.CreateAsync(dto, TestToken);

        await act.Should().ThrowAsync<DataValidationException>();

        _eventRepository.DidNotReceive().Add(Arg.Any<Event>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_MissingTitle_ThrowsDataValidationEx()
    {
        var dto = new EventSaveDto
        {
            Title = null,
            StartAt = DefaultStart,
            EndAt = DefaultEnd,
            TotalSeats = DefaultTotalSeats
        };

        var act = () => _service.CreateAsync(dto, TestToken);

        await act.Should().ThrowAsync<DataValidationException>();

        _eventRepository.DidNotReceive().Add(Arg.Any<Event>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetByIdAsync_ExistingById_ReturnsMappedDto()
    {
        var stored = GetStoredEvent(title: "X");

        _eventRepository.FindByIdAsync(stored.Id, false, TestToken)
            .Returns(stored);

        var result = await _service.GetByIdAsync(stored.Id, TestToken);

        result.Id.Should().Be(stored.Id);
        result.Title.Should().Be("X");
        result.StartAt.Should().Be(stored.StartAt);
        result.EndAt.Should().Be(stored.EndAt);
        result.TotalSeats.Should().Be(stored.TotalSeats);
        result.AvailableSeats.Should().Be(stored.AvailableSeats);
    }

    [Fact]
    public async Task GetByIdAsync_NonExistingById_ThrowsNotFoundEx()
    {
        var notExistingId = Guid.NewGuid();

        _eventRepository.FindByIdAsync(notExistingId, trackChanges: false, TestToken)
             .Returns((Event?)null);

        var act = () => _service.GetByIdAsync(notExistingId, TestToken);

        await act.Should().ThrowAsync<NotFoundException>();

        await _eventRepository.Received(1).FindByIdAsync(notExistingId, trackChanges: false, TestToken);
    }

    [Fact]
    public async Task UpdateAsync_ExistingById_UpdatesStoredEventAndSavesChanges()
    {
        var stored = GetStoredEvent(
            title: "Old",
            startAt: DefaultStart.AddDays(-1),
            endAt: DefaultEnd.AddDays(-1));
        var existingId = stored.Id;
        var newTitle = "New";
        var newTotalSeats = 15;

        stored.TryReserveSeats(3);

        var dto = GetValidDto(newTitle, newTotalSeats);

        _eventRepository.FindByIdAsync(existingId, trackChanges: true, TestToken)
            .Returns(stored);

        await _service.UpdateAsync(existingId, dto, TestToken);

        stored.Id.Should().Be(existingId);
        stored.Title.Should().Be(newTitle);
        stored.StartAt.Should().Be(DefaultStart);
        stored.EndAt.Should().Be(DefaultEnd);
        stored.TotalSeats.Should().Be(newTotalSeats);
        stored.AvailableSeats.Should().Be(12);

        await _unitOfWork.Received(1).SaveChangesAsync(TestToken);
    }

    [Fact]
    public async Task UpdateAsync_NonExistingById_ThrowsNotFoundExAndDoesNotSave()
    {
        var notExistingId = Guid.NewGuid();

        _eventRepository.FindByIdAsync(notExistingId, true, TestToken)
            .Returns((Event?)null);

        var act = () => _service.UpdateAsync(notExistingId, GetValidDto(), TestToken);

        await act.Should().ThrowAsync<NotFoundException>();

        await _eventRepository.Received(1).FindByIdAsync(notExistingId, true, TestToken);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_EndBeforeStart_ThrowsDataValidationExAndDoesNotSave()
    {
        var dto = new EventSaveDto
        {
            Title = "New",
            StartAt = DefaultEnd,
            EndAt = DefaultStart,
            TotalSeats = DefaultTotalSeats
        };

        var act = () => _service.UpdateAsync(Guid.NewGuid(), dto, TestToken);

        await act.Should().ThrowAsync<DataValidationException>();

        await _eventRepository.DidNotReceive()
            .FindByIdAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());

        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_EndEqualsStart_ThrowsDataValidationEx()
    {
        var dto = new EventSaveDto
        {
            Title = "Концерт",
            StartAt = DefaultStart,
            EndAt = DefaultStart,
            TotalSeats = DefaultTotalSeats
        };

        var act = () => _service.UpdateAsync(Guid.NewGuid(), dto, TestToken);

        await act.Should().ThrowAsync<DataValidationException>();

        await _eventRepository.DidNotReceive()
            .FindByIdAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());

        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetByFilterAsync_MapsResultToDto()
    {
        var events = Enumerable.Range(10, 5)
            .Select(i => GetStoredEvent(
                title: $"Event {i}",
                startAt: DefaultStart.AddDays(i),
                endAt: DefaultEnd.AddDays(i)))
            .ToArray();

        var criteria = new EventSearchCriteria
        {
            Title = "Event"
        };

        IReadOnlyList<SortOrder<EventSortField>> sorts =
            [new SortOrder<EventSortField> { Field = EventSortField.StartAt }];

        var pageParameters = new PageParameters
        {
            Page = 2,
            PageSize = 10
        };

        _eventRepository
            .FindByFilterAsync(criteria, sorts, pageParameters, TestToken)
            .Returns(new PaginatedResult<Event>
            {
                Items = events.ToList(),
                Page = 2,
                PageSize = 10,
                TotalCount = 15
            });

        var result = await _service.GetByFilterAsync(criteria, sorts, pageParameters, TestToken);

        result.Items.Should().HaveCount(5);

        result.Items.Select(e => e.Id)
            .Should().Equal(events.Select(e => e.Id));

        result.Items.Select(e => e.Title)
            .Should().Equal(events.Select(e => e.Title));

        result.Page.Should().Be(2);
        result.PageSize.Should().Be(10);
        result.TotalCount.Should().Be(15);
    }

    [Fact]
    public async Task GetByFilterAsync_EmptyResult_ReturnsEmptyPaginated()
    {
        var criteria = new EventSearchCriteria();
        IReadOnlyList<SortOrder<EventSortField>> sorts = [];

        var pageParameters = new PageParameters
        {
            Page = 1,
            PageSize = 10
        };

        _eventRepository
            .FindByFilterAsync(criteria, sorts, pageParameters, TestToken)
            .Returns(new PaginatedResult<Event>
            {
                Items = [],
                Page = 1,
                PageSize = 10,
                TotalCount = 0
            });

        var result = await _service.GetByFilterAsync(criteria, sorts, pageParameters, TestToken);

        result.Items.Should().BeEmpty();
        result.Page.Should().Be(1);
        result.PageSize.Should().Be(10);
        result.TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task DeleteAsync_NonExistingById_ThrowsNotFoundEx()
    {
        var notExistingId = Guid.NewGuid();

        _eventRepository.DeleteAsync(notExistingId, TestToken)
            .Returns(false);

        var act = () => _service.DeleteAsync(notExistingId, TestToken);

        await act.Should().ThrowAsync<NotFoundException>();

        await _eventRepository.Received(1).DeleteAsync(notExistingId, TestToken);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteAsync_ExistingById_CallsRepositoryDelete()
    {
        var existingId = Guid.NewGuid();

        _eventRepository.DeleteAsync(existingId, TestToken)
            .Returns(true);

        await _service.DeleteAsync(existingId, TestToken);

        await _eventRepository.Received(1).DeleteAsync(existingId, TestToken);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }


    private static EventSaveDto GetValidDto(string title = "Концерт", int totalSeats = DefaultTotalSeats) => new()
    {
        Title = title,
        StartAt = DefaultStart,
        EndAt = DefaultEnd,
        TotalSeats = totalSeats
    };

    private static Event GetStoredEvent(
        string title = "Концерт",
        DateTime? startAt = null,
        DateTime? endAt = null,
        int totalSeats = DefaultTotalSeats) => new(
            title,
            startAt ?? DefaultStart,
            endAt ?? DefaultEnd,
            totalSeats);
}