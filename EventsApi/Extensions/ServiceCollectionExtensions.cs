using EventsApi.Application.Data;
using EventsApi.Application.Data.Repositories;
using EventsApi.Data;
using EventsApi.Data.Repositories;
using Microsoft.EntityFrameworkCore;

namespace EventsApi.Extensions;

internal static class ServiceCollectionExtensions
{
    //public static IServiceCollection AddApplicationService(this IServiceCollection services)
    //{
    //    services.AddHostedService<BookingProcessingBackgroundService>();

    //    services.AddSingleton<BookingSynchronization>();

    //    services.AddSingleton<EventMapper>();
    //    services.AddSingleton<BookingMapper>();

    //    services.AddScoped<IBookingService, BookingService>();
    //    services.AddScoped<IEventService, EventService>();
    //    return services;
    //}

    //public static IServiceCollection AddModelValidation(this IServiceCollection services)
    //{
    //    services.AddValidatorsFromAssembly(
    //        typeof(ServiceCollectionExtensions).Assembly,
    //        includeInternalTypes: true
    //    );
    //    return services;
    //}

    public static IServiceCollection AddDataAccess(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(
                configuration.GetConnectionString("DefaultConnection")));

        services.AddScoped<IUnitOfWork>(sp =>
            sp.GetRequiredService<AppDbContext>());

        services.AddScoped<IEventRepository, EventRepository>();
        services.AddScoped<IBookingRepository, BookingRepository>();

        return services;
    }
}
