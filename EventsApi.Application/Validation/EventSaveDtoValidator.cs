using EventsApi.Application.Dtos;
using FluentValidation;

namespace EventsApi.Application.Validation;

internal sealed class EventSaveDtoValidator : AbstractValidator<EventSaveDto>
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
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .WithMessage("StartAt обязателен")
            .Must(value => value is { Kind: DateTimeKind.Utc })
            .WithMessage("StartAt должен быть в UTC");

        RuleFor(dto => dto.EndAt)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .WithMessage("EndAt обязателен")
            .Must(value => value is { Kind: DateTimeKind.Utc })
            .WithMessage("EndAt должен быть в UTC");

        RuleFor(dto => dto.EndAt)
            .GreaterThan(dto => dto.StartAt)
            .WithMessage("EndAt должен быть позже StartAt")
            .When(dto => dto.StartAt is { Kind: DateTimeKind.Utc }
                && dto.EndAt is { Kind: DateTimeKind.Utc });

        RuleFor(dto => dto.TotalSeats)
            .NotNull()
            .WithMessage("TotalSeats обязателен")
            .GreaterThan(0)
            .WithMessage("TotalSeats должен быть больше 0");
    }
}
