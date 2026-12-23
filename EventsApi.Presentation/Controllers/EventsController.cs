using EventsApi.Application.Common.Pagination;
using EventsApi.Application.Dtos;
using EventsApi.Application.Filtering;
using EventsApi.Application.Services;
using EventsApi.Presentation.Common.Sorting;
using Microsoft.AspNetCore.Mvc;

namespace EventsApi.Presentation.Controllers;

[ApiController]
[Route("events")]
[Tags("Мероприятия")]
[Produces("application/json")]
public class EventsController : ControllerBase
{
    private readonly IEventService _eventService;

    public EventsController(IEventService eventService)
    {
        _eventService = eventService;
    }

    /// <summary>
    /// Создать мероприятие
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(EventDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<EventDto>> CreateAsync([FromBody] EventSaveDto saveDto, CancellationToken cancellationToken)
    {
        var created = await _eventService.CreateAsync(saveDto, cancellationToken);

        return CreatedAtAction(
            actionName: "GetById",
            routeValues: new { id = created.Id },
            value: created);
    }

    /// <summary>
    /// Получить мероприятие по идентификатору
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(EventDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EventDto>> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return Ok(await _eventService.GetByIdAsync(id, cancellationToken));
    }

    /// <summary>
    /// Обновить мероприятие
    /// </summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateAsync(Guid id, [FromBody] EventSaveDto saveDto, CancellationToken cancellationToken)
    {
        await _eventService.UpdateAsync(id, saveDto, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Удалить мероприятие
    /// </summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await _eventService.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Получить список мероприятий с фильтрацией, сортировкой и пагинацией.
    /// Пагинация: page (>=1, default 1), pageSize (1..100, default 10).
    /// </summary>
    /// <param name="criteria">Критерии фильтрации: title, from, to.</param>
    /// <param name="sort">
    /// Сортировка. Формат: <c>field:direction</c>.
    /// Допустимые поля: <c>Title</c>, <c>StartAt</c>, <c>EndAt</c>.
    /// Направление: <c>asc</c> (по умолчанию), <c>desc</c>.
    /// Можно передавать несколько раз: <c>?sort=Title:asc&amp;sort=StartAt:desc</c>.
    /// Если не указано — сортировка по StartAt asc.
    /// </param>
    /// <param name="pageParameters">Параметры пагинации: page, pageSize.</param>
    /// <param name="cancellationToken"></param>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PaginatedResult<EventDto>>> GetByFilterAsync(
        [FromQuery] EventSearchCriteria criteria,
        [FromQuery] string[]? sort,
        [FromQuery] PageParameters pageParameters,
        CancellationToken cancellationToken)
    {

        var sortOrder = SortOrderParser.Parse<EventSortField>(sort);
        return Ok(await _eventService.GetByFilterAsync(criteria, sortOrder, pageParameters, cancellationToken));
    }
}
