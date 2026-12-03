using EventsApi.Data;
using EventsApi.Dtos;
using EventsApi.Mappers;
using EventsApi.Services;
using EventsApi.Validation;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace EventsApi.Tests;

internal static class TestServiceProviderFactory
{
    public static ServiceProvider Create(IInterceptor? interceptor = null)
    {
        var dbName = Guid.NewGuid().ToString();

        var services = new ServiceCollection();

        services.AddDbContext<AppDbContext>(options =>
        {
            options.UseInMemoryDatabase(dbName);

            if (interceptor is not null)
                options.AddInterceptors(interceptor);
        });

        services.AddSingleton<EventMapper>();
        services.AddSingleton<BookingMapper>();
        services.AddSingleton<BookingSynchronization>();

        services.AddScoped<IValidator<EventSaveDto>,
            EventSaveDtoValidator>();

        services.AddScoped<IEventService, EventService>();
        services.AddScoped<IBookingService, BookingService>();

        return services.BuildServiceProvider(
            new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });
    }
}
