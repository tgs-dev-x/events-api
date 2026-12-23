using System.Net;

namespace EventsApi.Domain.Exceptions;

public sealed class DataValidationException : AppException
{
    private const string DefaultTitle = "Ошибка валидации";
    private const string DefaultMessage = "Ошибка валидации входных данных";

    public IDictionary<string, string[]> Errors { get; }

    public DataValidationException(IDictionary<string, string[]> errors)
        : base(DefaultTitle, DefaultMessage, HttpStatusCode.BadRequest)
    {
        Errors = errors;
    }

    public DataValidationException(string message)
        : base(DefaultTitle, message, HttpStatusCode.BadRequest)
    {
        Errors = new Dictionary<string, string[]>();
    }
}
