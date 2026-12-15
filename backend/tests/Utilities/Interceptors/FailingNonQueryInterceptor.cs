using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace UKPS.Api.Tests.Utilities.Interceptors;

/// <summary>
/// Fails ExecuteUpdate and ExecuteDelete, which bypass SaveChanges interceptors.
/// </summary>
internal sealed class FailingNonQueryInterceptor(int succeedFirst = 0) : DbCommandInterceptor
{
    private int _attempts;

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    ) =>
        _attempts++ < succeedFirst
            ? ValueTask.FromResult(result)
            : throw new DbUpdateException("Simulated write failure.");
}
