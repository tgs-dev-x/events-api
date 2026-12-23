using EventsApi.Application.Common.Pagination;
using EventsApi.Application.Common.Sorting;
using EventsApi.Application.Filtering;
using EventsApi.Domain.Entities;
using EventsApi.Infrastructure.Data.Repositories;
using EventsApi.IntegrationTests.Fixtures;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace EventsApi.IntegrationTests.Data.Repositories;

[Collection("PostgreSQL")]
public class EventRepositoryTests : IAsyncLifetime
{
    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    private static readonly DateTime DefaultStart = new(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DefaultEnd = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
    private const int DefaultTotalSeats = 10;

    private readonly PostgreSqlFixture _fixture;

    public EventRepositoryTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
    }

    public async ValueTask InitializeAsync()
    {
        await _fixture.ResetAsync(TestToken);
    }

    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Описание мероприятия")]
    public async Task Add_ValidEvent_PersistsEvent(string? description)
    {
        var eventData = CreateEvent();
        eventData.Description = description;
        eventData.TryReserveSeats(2);

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        repository.Add(eventData);
        await dbContext.SaveChangesAsync(TestToken);

        var stored = await GetStoredEventAsync(eventData.Id);

        stored.Should().NotBeNull();
        stored!.Id.Should().Be(eventData.Id);
        stored.Title.Should().Be(eventData.Title);
        stored.Description.Should().Be(description);
        stored.StartAt.Should().Be(DefaultStart);
        stored.EndAt.Should().Be(DefaultEnd);
        stored.TotalSeats.Should().Be(DefaultTotalSeats);
        stored.AvailableSeats.Should().Be(DefaultTotalSeats - 2);
    }

    [Fact]
    public async Task DeleteAsync_ExistingEvent_DeletesEvent()
    {
        var eventData = CreateEvent();
        var anotherEvent = CreateEvent(title: "Выставка");

        await SeedEventsAsync(eventData, anotherEvent);

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.DeleteAsync(eventData.Id, TestToken);

        var deleted = await GetStoredEventAsync(eventData.Id);
        var remaining = await GetStoredEventAsync(anotherEvent.Id);

        result.Should().BeTrue();
        deleted.Should().BeNull();
        remaining.Should().NotBeNull();
    }

    [Fact]
    public async Task DeleteAsync_NonExistingEvent_ReturnsFalse()
    {
        var eventData = CreateEvent();

        await SeedEventsAsync(eventData);

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.DeleteAsync(Guid.NewGuid(), TestToken);

        result.Should().BeFalse();
        (await GetStoredEventAsync(eventData.Id)).Should().NotBeNull();
    }

    [Fact]
    public async Task DeleteAsync_EventWithBookings_DeletesRelatedBookings()
    {
        var eventData = CreateEvent();
        var anotherEvent = CreateEvent(title: "Выставка");

        eventData.TryReserveSeats(2);
        anotherEvent.TryReserveSeats();

        var booking1 = Booking.CreatePending(eventData.Id, DefaultStart.AddDays(-1));
        var booking2 = Booking.CreatePending(eventData.Id, DefaultStart.AddDays(-1));
        var anotherBooking = Booking.CreatePending(anotherEvent.Id, DefaultStart.AddDays(-1));

        await using (var seedContext = _fixture.CreateDbContext())
        {
            seedContext.Events.AddRange(eventData, anotherEvent);
            seedContext.Bookings.AddRange(booking1, booking2, anotherBooking);

            await seedContext.SaveChangesAsync(TestToken);
        }

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.DeleteAsync(eventData.Id, TestToken);

        await using var verificationContext = _fixture.CreateDbContext();

        var remainingBookings = await verificationContext.Bookings
            .AsNoTracking()
            .ToListAsync(TestToken);

        result.Should().BeTrue();
        (await GetStoredEventAsync(eventData.Id)).Should().BeNull();
        (await GetStoredEventAsync(anotherEvent.Id)).Should().NotBeNull();

        remainingBookings.Should().ContainSingle()
            .Which.Id.Should().Be(anotherBooking.Id);
    }

    [Fact]
    public async Task FindByIdAsync_ExistingEvent_ReturnsEvent()
    {
        var eventData = CreateEvent();
        eventData.Description = "Описание мероприятия";
        eventData.TryReserveSeats(3);

        await SeedEventsAsync(eventData, CreateEvent(title: "Выставка"));

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByIdAsync(
            eventData.Id, cancellationToken: TestToken);

        result.Should().NotBeNull();
        result!.Id.Should().Be(eventData.Id);
        result.Title.Should().Be(eventData.Title);
        result.Description.Should().Be(eventData.Description);
        result.StartAt.Should().Be(eventData.StartAt);
        result.EndAt.Should().Be(eventData.EndAt);
        result.TotalSeats.Should().Be(eventData.TotalSeats);
        result.AvailableSeats.Should().Be(eventData.AvailableSeats);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FindByIdAsync_NonExistingEvent_ReturnsNull(bool trackChanges)
    {
        await SeedEventsAsync(CreateEvent());

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByIdAsync(
            Guid.NewGuid(), trackChanges, TestToken);

        result.Should().BeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FindByIdAsync_ModifiedEntity_PersistsChangesOnlyWhenTracked(bool trackChanges)
    {
        var eventData = CreateEvent();
        const string newTitle = "Новое название";

        await SeedEventsAsync(eventData);

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByIdAsync(
            eventData.Id, trackChanges, TestToken);

        result!.Title = newTitle;

        await dbContext.SaveChangesAsync(TestToken);

        var stored = await GetStoredEventAsync(eventData.Id);

        stored.Should().NotBeNull();
        stored!.Title.Should().Be(
            trackChanges ? newTitle : eventData.Title);
    }

    [Fact]
    public async Task FindByFilterAsync_EmptyDatabase_ReturnsEmptyResult()
    {
        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByFilterAsync(
            new EventSearchCriteria(),
            [],
            new PageParameters { Page = 1, PageSize = 10 },
            TestToken);

        result.Items.Should().BeEmpty();
        result.Page.Should().Be(1);
        result.PageSize.Should().Be(10);
        result.TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task FindByFilterAsync_NoFilters_ReturnsAllEventsWithoutTracking()
    {
        var events = new[]
        {
            CreateEvent(title: "Концерт"),
            CreateEvent(title: "Выставка"),
            CreateEvent(title: "Фестиваль")
        };

        await SeedEventsAsync(events);

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByFilterAsync(
            new EventSearchCriteria(),
            [],
            new PageParameters { Page = 1, PageSize = 10 },
            TestToken);

        result.Items.Select(e => e.Id)
            .Should().BeEquivalentTo(events.Select(e => e.Id));

        result.TotalCount.Should().Be(events.Length);

        dbContext.ChangeTracker.Entries<Event>().Should().BeEmpty();
    }

    [Theory]
    [InlineData("concert")]
    [InlineData("CONCERT")]
    [InlineData("CoNcErT")]
    [InlineData("ncer")]
    public async Task FindByFilterAsync_TitleFilter_ReturnsMatchingEvents(string title)
    {
        var first = CreateEvent(title: "Rock Concert");
        var second = CreateEvent(title: "Jazz Concert");
        var unrelated = CreateEvent(title: "Nothing");

        await SeedEventsAsync(first, second, unrelated);

        var criteria = new EventSearchCriteria
        {
            Title = title
        };

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByFilterAsync(
            criteria, [], new PageParameters(), TestToken);

        result.Items.Select(e => e.Id)
            .Should().BeEquivalentTo([first.Id, second.Id]);

        result.TotalCount.Should().Be(2);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task FindByFilterAsync_EmptyTitle_IgnoresTitleFilter(string? title)
    {
        var first = CreateEvent(title: "Концерт");
        var second = CreateEvent(title: "Выставка");

        await SeedEventsAsync(first, second);

        var criteria = new EventSearchCriteria
        {
            Title = title
        };

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByFilterAsync(
            criteria, [], new PageParameters(), TestToken);

        result.Items.Select(e => e.Id)
            .Should().BeEquivalentTo(new[] { first.Id, second.Id });

        result.TotalCount.Should().Be(2);
    }

    [Fact]
    public async Task FindByFilterAsync_FromFilter_ReturnsEventsStartingAtOrAfterFrom()
    {
        var before = CreateEvent(startAt: DefaultStart.AddHours(-1));
        var boundary = CreateEvent(startAt: DefaultStart);
        var after = CreateEvent(startAt: DefaultStart.AddHours(1));

        await SeedEventsAsync(before, boundary, after);

        var criteria = new EventSearchCriteria
        {
            From = DefaultStart
        };

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByFilterAsync(
            criteria, [], new PageParameters(), TestToken);

        result.Items.Select(e => e.Id)
            .Should().Equal(boundary.Id, after.Id);

        result.TotalCount.Should().Be(2);
    }

    [Fact]
    public async Task FindByFilterAsync_ToFilter_ReturnsEventsEndingAtOrBeforeTo()
    {
        var before = CreateEvent(endAt: DefaultEnd.AddHours(-1));
        var boundary = CreateEvent(endAt: DefaultEnd);
        var after = CreateEvent(endAt: DefaultEnd.AddHours(1));

        await SeedEventsAsync(before, boundary, after);

        var criteria = new EventSearchCriteria
        {
            To = DefaultEnd
        };

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByFilterAsync(
            criteria, [], new PageParameters(), TestToken);

        result.Items.Select(e => e.Id)
            .Should().BeEquivalentTo(new[] { before.Id, boundary.Id });

        result.TotalCount.Should().Be(2);
    }

    [Fact]
    public async Task FindByFilterAsync_DateRangeFilter_ReturnsEventsWithinRange()
    {
        var boundary = CreateEvent();

        var inside = CreateEvent(
            startAt: DefaultStart.AddMinutes(30),
            endAt: DefaultEnd.AddMinutes(-30));

        var startsTooEarly = CreateEvent(startAt: DefaultStart.AddHours(-1));

        var endsTooLate = CreateEvent(endAt: DefaultEnd.AddHours(1));

        await SeedEventsAsync(boundary, inside, startsTooEarly, endsTooLate);

        var criteria = new EventSearchCriteria
        {
            From = DefaultStart,
            To = DefaultEnd
        };

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByFilterAsync(
            criteria, [], new PageParameters(), TestToken);

        result.Items.Select(e => e.Id)
            .Should().Equal(boundary.Id, inside.Id);

        result.TotalCount.Should().Be(2);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task FindByFilterAsync_CombinedFilters_ReturnsMatchingEvents(bool useFrom, bool useTo)
    {
        var expected = CreateEvent(title: "Rock Concert");

        var wrongTitle = CreateEvent(title: "Nothing");

        var startsTooEarly = CreateEvent(
            title: "Jazz Concert",
            startAt: DefaultStart.AddHours(-1));

        var endsTooLate = CreateEvent(
            title: "Music Concert",
            endAt: DefaultEnd.AddHours(1));

        await SeedEventsAsync(expected, wrongTitle, startsTooEarly, endsTooLate);

        var criteria = new EventSearchCriteria
        {
            Title = "CONCERT",
            From = useFrom ? DefaultStart : null,
            To = useTo ? DefaultEnd : null
        };

        var expectedIds = new List<Guid> { expected.Id };

        if (!useFrom)
            expectedIds.Add(startsTooEarly.Id);

        if (!useTo)
            expectedIds.Add(endsTooLate.Id);

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByFilterAsync(
            criteria, [], new PageParameters(), TestToken);

        result.Items.Select(e => e.Id)
            .Should().BeEquivalentTo(expectedIds);

        result.TotalCount.Should().Be(expectedIds.Count);
    }

    [Fact]
    public async Task FindByFilterAsync_NoMatchingEvents_ReturnsEmptyResult()
    {
        await SeedEventsAsync(
            CreateEvent(title: "Концерт"),
            CreateEvent(title: "Выставка"));

        var criteria = new EventSearchCriteria
        {
            Title = "Фестиваль"
        };

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByFilterAsync(
            criteria,
            [],
            new PageParameters { Page = 1, PageSize = 10 },
            TestToken);

        result.Items.Should().BeEmpty();
        result.Page.Should().Be(1);
        result.PageSize.Should().Be(10);
        result.TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task FindByFilterAsync_NoSorts_OrdersByStartAtAndId()
    {
        var first = CreateEvent(
            startAt: DefaultStart.AddDays(-1),
            endAt: DefaultEnd.AddDays(-1));

        var second = CreateEvent();
        var third = CreateEvent();

        var last = CreateEvent(
            startAt: DefaultStart.AddDays(1),
            endAt: DefaultEnd.AddDays(1));

        await SeedEventsAsync(last, third, second, first);

        var expected = new[] { first, second, third, last }
            .OrderBy(e => e.StartAt)
            .ThenBy(e => e.Id)
            .Select(e => e.Id)
            .ToArray();

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByFilterAsync(
            new EventSearchCriteria(), [], new PageParameters(), TestToken);

        result.Items.Select(e => e.Id).Should().Equal(expected);
        result.TotalCount.Should().Be(4);
    }

    [Theory]
    [InlineData(EventSortField.StartAt, false)]
    [InlineData(EventSortField.StartAt, true)]
    [InlineData(EventSortField.EndAt, false)]
    [InlineData(EventSortField.EndAt, true)]
    [InlineData(EventSortField.Title, false)]
    [InlineData(EventSortField.Title, true)]
    public async Task FindByFilterAsync_SortByField_ReturnsOrderedEvents(EventSortField field, bool descending)
    {
        var first = CreateEvent(
            title: "A",
            startAt: DefaultStart.AddDays(2),
            endAt: DefaultEnd.AddDays(3));

        var second = CreateEvent(
            title: "B",
            startAt: DefaultStart,
            endAt: DefaultEnd.AddDays(5));

        var third = CreateEvent(
            title: "C",
            startAt: DefaultStart.AddDays(1),
            endAt: DefaultEnd.AddDays(2));

        await SeedEventsAsync(third, first, second);

        var sorts = new[]
        {
            new SortOrder<EventSortField>
            {
                Field = field,
                Descending = descending
            }
        };

        var expected = field switch
        {
            EventSortField.StartAt => [second.Id, third.Id, first.Id],
            EventSortField.EndAt => [third.Id, first.Id, second.Id],
            EventSortField.Title => new[] { first.Id, second.Id, third.Id },
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        };

        if (descending)
            Array.Reverse(expected);

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByFilterAsync(
            new EventSearchCriteria(), sorts, new PageParameters(), TestToken);

        result.Items.Select(e => e.Id).Should().Equal(expected);
        result.TotalCount.Should().Be(3);
    }

    [Fact]
    public async Task FindByFilterAsync_MultipleSorts_AppliesSecondarySort()
    {
        var first = CreateEvent(title: "A");
        var second = CreateEvent(title: "B");

        var third = CreateEvent(
            title: "C",
            startAt: DefaultStart.AddDays(1),
            endAt: DefaultEnd.AddDays(1));

        await SeedEventsAsync(first, third, second);

        var sorts = new[]
        {
            new SortOrder<EventSortField>
            {
                Field = EventSortField.StartAt
            },
            new SortOrder<EventSortField>
            {
                Field = EventSortField.Title,
                Descending = true
            }
        };

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByFilterAsync(
            new EventSearchCriteria(), sorts, new PageParameters(), TestToken);

        result.Items.Select(e => e.Id)
            .Should().Equal(second.Id, first.Id, third.Id);
    }

    [Fact]
    public async Task FindByFilterAsync_EqualSortValues_OrdersById()
    {
        var events = Enumerable.Range(0, 5)
            .Select(_ => CreateEvent(title: "Concert"))
            .OrderByDescending(e => e.Id)
            .ToArray();

        await SeedEventsAsync(events);

        var sorts = new[]
        {
            new SortOrder<EventSortField>
            {
                Field = EventSortField.Title,
                Descending = true
            }
        };

        var expectedIds = events.OrderBy(e => e.Id)
            .Select(e => e.Id)
            .ToArray();

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByFilterAsync(
            new EventSearchCriteria(), sorts, new PageParameters(), TestToken);

        result.Items.Select(e => e.Id).Should().Equal(expectedIds);
    }

    [Theory]
    [InlineData(1, 10, 10)]
    [InlineData(2, 10, 10)]
    [InlineData(3, 10, 3)]
    [InlineData(4, 10, 0)]
    [InlineData(2, 5, 5)]
    public async Task FindByFilterAsync_Pagination_ReturnsExpectedPage(int page, int pageSize, int expectedCount)
    {
        var events = Enumerable.Range(0, 23)
            .Select(i => CreateEvent(
                title: $"Event {i}",
                startAt: DefaultStart.AddDays(i),
                endAt: DefaultEnd.AddDays(i)))
            .ToArray();

        await SeedEventsAsync(events.Reverse().ToArray());

        var pageParameters = new PageParameters
        {
            Page = page,
            PageSize = pageSize
        };

        var expectedIds = events
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(e => e.Id)
            .ToArray();

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByFilterAsync(
            new EventSearchCriteria(), [], pageParameters, TestToken);

        result.Items.Should().HaveCount(expectedCount);
        result.Items.Select(e => e.Id).Should().Equal(expectedIds);

        result.Page.Should().Be(page);
        result.PageSize.Should().Be(pageSize);
        result.TotalCount.Should().Be(events.Length);
    }

    [Fact]
    public async Task FindByFilterAsync_FilteringWithPagination_ReturnsCorrectTotalCount()
    {
        var matchingEvents = Enumerable.Range(0, 15)
            .Select(i => CreateEvent(
                title: $"Concert {i}",
                startAt: DefaultStart.AddDays(i),
                endAt: DefaultEnd.AddDays(i)))
            .ToArray();

        var unrelatedEvents = Enumerable.Range(0, 5)
            .Select(i => CreateEvent(
                title: $"Nothing {i}",
                startAt: DefaultStart.AddDays(i),
                endAt: DefaultEnd.AddDays(i)))
            .ToArray();

        await SeedEventsAsync(
            matchingEvents.Concat(unrelatedEvents).Reverse().ToArray());

        var criteria = new EventSearchCriteria
        {
            Title = "Concert"
        };

        var pageParameters = new PageParameters
        {
            Page = 2,
            PageSize = 10
        };

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByFilterAsync(
            criteria, [], pageParameters, TestToken);

        result.Items.Should().HaveCount(5);

        result.Items.Select(e => e.Id)
            .Should().Equal(matchingEvents.Skip(10).Select(e => e.Id));

        result.Page.Should().Be(2);
        result.PageSize.Should().Be(10);
        result.TotalCount.Should().Be(15);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, -1)]
    [InlineData(1, int.MaxValue)]
    public async Task FindByFilterAsync_InvalidPagination_UsesNormalizedParameters(int page, int pageSize)
    {
        var events = Enumerable.Range(0, 15)
            .Select(i => CreateEvent(
                title: $"Event {i}",
                startAt: DefaultStart.AddDays(i),
                endAt: DefaultEnd.AddDays(i)))
            .ToArray();

        await SeedEventsAsync(events);

        var pageParameters = new PageParameters
        {
            Page = page,
            PageSize = pageSize
        };

        var expectedPage = pageParameters.GetNormalizedPage();
        var expectedPageSize = pageParameters.GetNormalizedPageSize();

        var expectedIds = events
            .Skip((expectedPage - 1) * expectedPageSize)
            .Take(expectedPageSize)
            .Select(e => e.Id)
            .ToArray();

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new EventRepository(dbContext);

        var result = await repository.FindByFilterAsync(
            new EventSearchCriteria(), [], pageParameters, TestToken);

        result.Items.Select(e => e.Id).Should().Equal(expectedIds);

        result.Page.Should().Be(expectedPage);
        result.PageSize.Should().Be(expectedPageSize);
        result.TotalCount.Should().Be(events.Length);
    }

    private async Task SeedEventsAsync(params Event[] events)
    {
        await using var dbContext = _fixture.CreateDbContext();

        dbContext.Events.AddRange(events);

        await dbContext.SaveChangesAsync(TestToken);
    }

    private async Task<Event?> GetStoredEventAsync(Guid id)
    {
        await using var dbContext = _fixture.CreateDbContext();

        return await dbContext.Events
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id, TestToken);
    }

    private static Event CreateEvent(
        string title = "Концерт",
        DateTime? startAt = null,
        DateTime? endAt = null,
        int totalSeats = DefaultTotalSeats) => new(
            title,
            startAt ?? DefaultStart,
            endAt ?? DefaultEnd,
            totalSeats);
}
