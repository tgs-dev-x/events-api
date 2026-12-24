namespace EventsApi.Domain.Exceptions;

public sealed class NotFoundException : AppException
{
    public NotFoundException(string message)
        : base(message)
    {
    }

    public NotFoundException(string entityName, object id)
        : this($"{entityName} с id '{id}' не найден.")
    {
    }
}
