using EventsApi.Common.Pagination;
using EventsApi.Common.Sorting;
using EventsApi.Data;
using EventsApi.Dtos;
using EventsApi.Exceptions;
using EventsApi.Filtering;
using EventsApi.Models;
using EventsApi.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EventsApi.Tests.Services;

public class EventServiceTests : IDisposable
{
    private static CancellationToken TestToken =>
    TestContext.Current.CancellationToken;

    private static readonly DateTime DefaultStart = new(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DefaultEnd = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
    private const int DefaultTotalSeats = 10;

    private readonly ServiceProvider _serviceProvider = TestServiceProviderFactory.Create();

    [Fact]
    public async Task CreateAsync_ValidDto_CallsAddAndReturnsMappedResult()
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IEventService>();


        var result = await service.CreateAsync(GetValidDto(), TestToken);


        result.Id.Should().NotBeEmpty();
        result.Title.Should().Be("Концерт");
        result.StartAt.Should().Be(DefaultStart);
        result.EndAt.Should().Be(DefaultEnd);
        result.TotalSeats.Should().Be(DefaultTotalSeats);
        result.AvailableSeats.Should().Be(DefaultTotalSeats);

        var stored = await GetStoredEventAsync(result.Id);

        stored.Should().NotBeNull();
        stored!.Title.Should().Be("Концерт");
        stored.StartAt.Should().Be(DefaultStart);
        stored.EndAt.Should().Be(DefaultEnd);
        stored.TotalSeats.Should().Be(DefaultTotalSeats);
        stored.AvailableSeats.Should().Be(DefaultTotalSeats);
    }

    [Fact]
    public async Task CreateAsync_NullDto_ThrowsDataValidationExAndDoesntSave()
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IEventService>();

        var act = () => service.CreateAsync(null);

        await act.Should().ThrowAsync<DataValidationException>();

        (await GetEventCountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task CreateAsync_EndBeforeStart_ThrowsDataValidationExAndDoesntSave()
    {
        var dto = new EventSaveDto
        {
            Title = "Концерт",
            StartAt = DefaultEnd,
            EndAt = DefaultStart,
            TotalSeats = DefaultTotalSeats
        };

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IEventService>();

        var act = () => service.CreateAsync(dto);

        await act.Should().ThrowAsync<DataValidationException>();

        (await GetEventCountAsync()).Should().Be(0);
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

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IEventService>();

        var act = () => service.CreateAsync(dto);

        await act.Should().ThrowAsync<DataValidationException>();
    }

    [Fact]
    public async Task CreateTask_MissingTitle_ThrowsDataValidationEx()
    {
        var dto = new EventSaveDto
        {
            Title = null,
            StartAt = DefaultStart,
            EndAt = DefaultEnd,
            TotalSeats = DefaultTotalSeats
        };

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IEventService>();

        var act = () => service.CreateAsync(dto);

        await act.Should().ThrowAsync<DataValidationException>();
    }

    [Fact]
    public async Task GetByIdAsync_ExistingById_ReturnsMappedDto()
    {
        var stored = await SeedEventAsync(title: "X");

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IEventService>();

        var result = await service.GetByIdAsync(stored.Id, TestToken);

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

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IEventService>();

        var act = () => service.GetByIdAsync(notExistingId);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task UpdateAsync_ExistingById_UpdatesStoredEvent()
    {
        var stored = await SeedEventAsync(title: "Old");
        var newTitle = "New";

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IEventService>();

        await service.UpdateAsync(stored.Id, GetValidDto(newTitle), TestToken);

        var updated = await GetStoredEventAsync(stored.Id);

        updated.Should().NotBeNull();
        updated!.Id.Should().Be(stored.Id);
        updated.Title.Should().Be(newTitle);
    }

    [Fact]
    public async Task UpdateAsync_NonExistingById_ThrowsNotFoundExAndDoesntSave()
    {
        var notExistingId = Guid.NewGuid();

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IEventService>();

        var act = () => service.UpdateAsync(notExistingId, GetValidDto());

        await act.Should().ThrowAsync<NotFoundException>();

        (await GetEventCountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task UpdateAsync_EndBeforeStart_ThrowsDataValidationExAndDoesntSave()
    {
        var stored = await SeedEventAsync();

        var dto = new EventSaveDto
        {
            Title = "New",
            StartAt = DefaultEnd,
            EndAt = DefaultStart,
            TotalSeats = DefaultTotalSeats
        };

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IEventService>();

        var act = () => service.UpdateAsync(stored.Id, dto);

        await act.Should().ThrowAsync<DataValidationException>();

        var unchanged = await GetStoredEventAsync(stored.Id);

        unchanged.Should().NotBeNull();
        unchanged!.Title.Should().Be(stored.Title);
        unchanged.StartAt.Should().Be(stored.StartAt);
        unchanged.EndAt.Should().Be(stored.EndAt);
    }

    [Fact]
    public async Task UpdateAsync_EndEqualsStart_ThrowsDataValidationEx()
    {
        var stored = await SeedEventAsync();

        var dto = new EventSaveDto
        {
            Title = "Концерт",
            StartAt = DefaultStart,
            EndAt = DefaultStart,
            TotalSeats = DefaultTotalSeats
        };

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IEventService>();

        var act = () => service.UpdateAsync(stored.Id, dto);

        await act.Should().ThrowAsync<DataValidationException>();
    }

    [Fact]
    public async Task GetByFilterAsync_MapsResultToDto()
    {
        var events = Enumerable.Range(0, 15)
            .Select(i => new Event(
                $"Event {i}",
                DefaultStart.AddDays(i),
                DefaultEnd.AddDays(i),
                DefaultTotalSeats))
            .ToArray();

        await using (var seedScope = _serviceProvider.CreateAsyncScope())
        {
            var dbContext = seedScope.ServiceProvider
                .GetRequiredService<AppDbContext>();

            dbContext.Events.AddRange(events);

            await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IEventService>();

        var result = await service.GetByFilterAsync(
            new EventSearchCriteria(),
            [],
            new PageParameters
            {
                Page = 2,
                PageSize = 10
            },
            TestToken);

        result.Items.Should().HaveCount(5);

        result.Items.Select(e => e.Id)
            .Should().Equal(events.Skip(10).Select(e => e.Id));

        result.Items.Select(e => e.Title)
            .Should().Equal(events.Skip(10).Select(e => e.Title));

        result.Page.Should().Be(2);
        result.PageSize.Should().Be(10);
        result.TotalCount.Should().Be(15);
    }

    [Fact]
    public async Task GetByFilterAsync_EmptyResult_ReturnsEmptyPaginated()
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IEventService>();

        var result = await service.GetByFilterAsync(
            new EventSearchCriteria(),
            [],
            new PageParameters
            {
                Page = 1,
                PageSize = 10
            },
            TestToken);

        result.Items.Should().BeEmpty();
        result.Page.Should().Be(1);
        result.PageSize.Should().Be(10);
        result.TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task GetByFilterAsync_WithCriteria_ReturnsMatchingEvents()
    {
        var expected = await SeedEventAsync(title: "Концерт");

        await SeedEventAsync(title: "Выставка");

        await SeedEventAsync(
            title: "Концерт",
            startAt: DefaultStart.AddDays(-1),
            endAt: DefaultEnd.AddDays(-1));

        await SeedEventAsync(
            title: "Концерт",
            startAt: DefaultStart.AddDays(1),
            endAt: DefaultEnd.AddDays(1));

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IEventService>();

        var result = await service.GetByFilterAsync(
            new EventSearchCriteria
            {
                Title = "КОНЦ",
                From = DefaultStart,
                To = DefaultEnd
            },
            [],
            new PageParameters(),
            TestToken);

        result.Items.Should().ContainSingle()
            .Which.Id.Should().Be(expected.Id);

        result.TotalCount.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetByFilterAsync_SortByTitle_ReturnsOrderedEvents(
    bool descending)
    {
        await SeedEventAsync(title: "B");
        await SeedEventAsync(title: "C");
        await SeedEventAsync(title: "A");

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IEventService>();

        var result = await service.GetByFilterAsync(
            new EventSearchCriteria(),
            [new SortOrder<EventSortField> { Field = EventSortField.Title, Descending = descending }],
            new PageParameters(),
            TestToken);

        var expected = descending
            ? new[] { "C", "B", "A" }
            : new[] { "A", "B", "C" };

        result.Items.Select(e => e.Title)
            .Should().Equal(expected);
    }

    private static EventSaveDto GetValidDto(string title = "Концерт") => new()
    {
        Title = title,
        StartAt = DefaultStart,
        EndAt = DefaultEnd,
        TotalSeats = DefaultTotalSeats
    };

    private async Task<Event> SeedEventAsync(
        string title = "Концерт",
        DateTime? startAt = null,
        DateTime? endAt = null,
        int totalSeats = DefaultTotalSeats)
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var model = new Event(
            title,
            startAt ?? DefaultStart,
            endAt ?? DefaultEnd,
            totalSeats);

        dbContext.Events.Add(model);

        await dbContext.SaveChangesAsync();

        return model;
    }

    private async Task<Event?> GetStoredEventAsync(Guid id)
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await dbContext.Events
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id);
    }

    private async Task<int> GetEventCountAsync()
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await dbContext.Events.CountAsync();
    }

    public void Dispose()
    {
        _serviceProvider.Dispose();
    }
}