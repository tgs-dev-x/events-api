namespace EventsApi.Domain.Exceptions;

public sealed class DataValidationException : AppException
{
    private const string DefaultMessage = "Ошибка валидации входных данных";

    public IDictionary<string, string[]> Errors { get; }

    public DataValidationException(IDictionary<string, string[]> errors)
        : base(DefaultMessage)
    {
        Errors = errors;
    }

    public DataValidationException(string message)
        : base(message)
    {
        Errors = new Dictionary<string, string[]>();
    }
}
