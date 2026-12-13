namespace ShambleLog.Core.Logger;

public interface IDbFactory
{
    ILoggingDbContext CreateDbContext();
}
