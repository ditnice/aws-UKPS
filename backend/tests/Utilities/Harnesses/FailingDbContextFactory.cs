using Microsoft.EntityFrameworkCore;
using UKPS.Api.Persistence;

namespace UKPS.Api.Tests.Utilities.Harnesses;

internal sealed class FailingDbContextFactory : IDbContextFactory<AppDbContext>
{
    public int CallCount { get; private set; }

    public AppDbContext CreateDbContext()
    {
        CallCount++;
        throw new InvalidOperationException("Database unavailable");
    }
}
