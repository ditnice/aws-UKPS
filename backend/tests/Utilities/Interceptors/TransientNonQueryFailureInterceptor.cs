using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace UKPS.Api.Tests.Utilities.Interceptors;

/// <summary>
/// Fails one ExecuteUpdate or ExecuteDelete with an error that is safe to retry.
/// </summary>
internal sealed class TransientNonQueryFailureInterceptor(int failOnAttempt) : DbCommandInterceptor
{
    public int Attempts { get; private set; }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        Attempts++;
        return Attempts == failOnAttempt
            ? throw new TimeoutException("Simulated transient failure.")
            : ValueTask.FromResult(result);
    }
}
