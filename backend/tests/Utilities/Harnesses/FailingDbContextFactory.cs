using Microsoft.EntityFrameworkCore;
using UKPS.Api.Persistence;

namespace UKPS.Api.Tests.Utilities.Harnesses;

internal sealed class FailingDbContextFactory(
    IDbContextFactory<AppDbContext>? inner = null,
    int successfulCalls = 0
) : IDbContextFactory<AppDbContext>
{
    public int CallCount { get; private set; }

    public AppDbContext CreateDbContext()
    {
        CallCount++;
        if (inner is not null && CallCount <= successfulCalls)
        {
            return inner.CreateDbContext();
        }
        throw new InvalidOperationException("Database unavailable");
    }
}
