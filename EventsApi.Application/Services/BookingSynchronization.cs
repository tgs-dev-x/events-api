namespace EventsApi.Application.Services;

internal sealed class BookingSynchronization
{
    public SemaphoreSlim Gate { get; } = new(1, 1);
}
