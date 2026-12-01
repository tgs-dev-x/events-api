using EventsApi.BackgroundServices;
using EventsApi.Data.Repositories;
using EventsApi.Mappers;
using EventsApi.Services;
using FluentValidation;

namespace EventsApi.Extensions;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddApplicationService(this IServiceCollection services)
    {
        services.AddHostedService<BookingProcessingBackgroundService>();

        services.AddSingleton<BookingSynchronization>();

        services.AddSingleton<EventMapper>();
        services.AddSingleton<BookingMapper>();

        services.AddSingleton<IEventRepository, InMemoryEventRepository>();
        services.AddSingleton<IBookingRepository, InMemoryBookingRepository>();

        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<IEventService, EventService>();
        return services;
    }

    public static IServiceCollection AddModelValidation(this IServiceCollection services)
    {
        //services.AddScoped<IModelValidator, DataAnnotationsModelValidator>();
        services.AddValidatorsFromAssembly(
            typeof(ServiceCollectionExtensions).Assembly,
            includeInternalTypes: true
        );
        return services;
    }
}
