namespace EventsApi.Domain.Exceptions;

public class NoAvailableSeatsException : AppException
{
    public NoAvailableSeatsException(string message)
        : base(message)
    {
    }
}
