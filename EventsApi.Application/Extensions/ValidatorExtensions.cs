using EventsApi.Domain.Exceptions;
using FluentValidation;
using System.Diagnostics.CodeAnalysis;

namespace EventsApi.Application.Extensions;

internal static class ValidatorExtensions
{
    public static void ValidateOrThrow<T>(this IValidator<T> validator,
                                          [NotNull] T? model)
    {
        {
            if (model is null)
                throw new DataValidationException("Модель не должна быть null");

            var result = validator.Validate(model);

            if (!result.IsValid)
                throw new DataValidationException(result.ToDictionary());
        }
    }
}
