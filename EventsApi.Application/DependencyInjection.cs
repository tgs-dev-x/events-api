using EventsApi.Application.BackgroundServices;
using EventsApi.Application.Mappers;
using EventsApi.Application.Services;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace EventsApi.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        IServiceCollection serviceCollection = services.AddHostedService<BookingProcessingBackgroundService>();
        services.AddSingleton<BookingSynchronization>();

        services.AddSingleton<EventMapper>();
        services.AddSingleton<BookingMapper>();

        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<IEventService, EventService>();

        services.AddValidatorsFromAssembly(
            typeof(DependencyInjection).Assembly,
            includeInternalTypes: true);

        return services;
    }
}
