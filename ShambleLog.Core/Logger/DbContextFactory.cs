using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ShambleLog.Core.Logger;

public class DbContextFactory<TContext>(IServiceProvider serviceProvider) : IDbFactory
    where TContext : DbContext, ILoggingDbContext
{
    private readonly IServiceProvider _serviceProvider = serviceProvider;

    public ILoggingDbContext CreateDbContext()
    {
        var scope = _serviceProvider.CreateScope();
        return scope.ServiceProvider.GetRequiredService<TContext>();
    }
}

