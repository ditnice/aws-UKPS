using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace UKPS.Api.Tests.Utilities;

internal sealed class TransactionInterceptor : DbTransactionInterceptor
{
    public Func<Task>? BeforeStart { get; init; }
    public CancellationToken? CommitToken { get; private set; }

    public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
        DbConnection connection,
        TransactionStartingEventData eventData,
        InterceptionResult<DbTransaction> result,
        CancellationToken cancellationToken = default
    )
    {
        if (BeforeStart is not null)
        {
            await BeforeStart();
        }
        return result;
    }

    public override ValueTask<InterceptionResult> TransactionCommittingAsync(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default
    )
    {
        CommitToken = cancellationToken;
        return ValueTask.FromResult(result);
    }
}
