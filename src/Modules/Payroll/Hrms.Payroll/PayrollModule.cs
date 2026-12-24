using Hrms.Payroll.Application.Services;
using Hrms.Payroll.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Hrms.Payroll;

public static class PayrollModule
{
    public static IServiceCollection AddPayrollModule(this IServiceCollection services)
    {
        services.AddScoped<IPayrollService, PayrollService>();
        return services;
    }
}
