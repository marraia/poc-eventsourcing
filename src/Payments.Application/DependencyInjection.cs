using Microsoft.Extensions.DependencyInjection;
using Payments.Application.Payments.Commands;
using Payments.Application.Payments.Queries;

namespace Payments.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<RegisterPaymentHandler>();
        services.AddScoped<AmendPaymentHandler>();
        services.AddScoped<DeletePaymentHandler>();
        services.AddScoped<RestorePaymentHandler>();

        services.AddScoped<GetPaymentHandler>();
        services.AddScoped<GetCustomerPaymentsHandler>();
        services.AddScoped<GetPaymentHistoryHandler>();
        services.AddScoped<ComparePaymentVersionsHandler>();
        services.AddScoped<GetCustomerAuditTrailHandler>();
        services.AddScoped<GetPaymentEventsHandler>();
        services.AddScoped<GetDeletedPaymentsHandler>();

        return services;
    }
}
