using AeroFly.Web.Application.Common;
using AeroFly.Web.Infrastructure.Data;
using AeroFly.Web.Infrastructure.Security;
using AeroFly.Web.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AeroFly.Web.Infrastructure.DependencyInjection;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString("DefaultConnection")));

        // Security & Auth
        services.AddSingleton<IPasswordHasher, BCryptPasswordHasher>();
        services.AddSingleton<ITokenSecurityService, TokenSecurityService>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IEmailDomainValidator, EmailDomainValidator>();
        services.AddScoped<IAuditService, AuditService>();

        // Core Infrastructure Services
        services.AddScoped<IRedisCacheService, RedisCacheService>();
        services.AddScoped<ICurrencyService, CurrencyService>();
        services.AddScoped<IEmailService, MailKitEmailService>();
        services.AddScoped<IStripePaymentService, StripeService>();
        services.AddScoped<IBookingFulfillmentService, BookingFulfillmentService>();
        services.AddScoped<IPdfTicketService, QuestPdfTicketService>();

        return services;
    }
}
