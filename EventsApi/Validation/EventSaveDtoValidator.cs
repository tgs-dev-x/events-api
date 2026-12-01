using EventsApi.Dtos;
using FluentValidation;

namespace EventsApi.Validation;

public sealed class EventSaveDtoValidator : AbstractValidator<EventSaveDto>
{
    public EventSaveDtoValidator()
    {
        RuleFor(dto => dto.Title)
            .NotEmpty()
            .WithMessage("Title обязателен")
            .MaximumLength(100)
            .WithMessage("Title не должен превышать 100 символов");

        RuleFor(dto => dto.Description)
            .MaximumLength(100)
            .WithMessage("Description не должен превышать 100 символов");

        RuleFor(dto => dto.StartAt)
            .NotNull()
            .WithMessage("StartAt обязателен");

        RuleFor(dto => dto.EndAt)
            .NotNull()
            .WithMessage("EndAt обязателен");

        RuleFor(dto => dto.EndAt)
            .GreaterThan(dto => dto.StartAt)
            .WithMessage("EndAt должен быть позже StartAt")
            .When(dto => dto.StartAt.HasValue && dto.EndAt.HasValue);

        RuleFor(dto => dto.TotalSeats)
            .NotNull()
            .WithMessage("TotalSeats обязателен")
            .GreaterThan(0)
            .WithMessage("TotalSeats должен быть больше 0");
    }
}
