using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Data;

public static class DataServiceCollectionExtensions
{
    public static IServiceCollection AddBudgetData(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<BudgetDbContext>(o => o.UseSqlite(connectionString));
        services.AddScoped<BudgetRepository>();
        return services;
    }
}
