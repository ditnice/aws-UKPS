using Npgsql.EntityFrameworkCore.PostgreSQL;

namespace UKPS.Api.Persistence;

/// <summary>
/// Retries transient failures. The context's default strategy wraps them in an
/// <see cref="InvalidOperationException"/>, which the Npgsql strategy does not recognise.
/// </summary>
internal sealed class PasswordChangeRetryStrategy(AppDbContext context)
    : NpgsqlRetryingExecutionStrategy(
        context,
        maxRetryCount: 3,
        maxRetryDelay: TimeSpan.FromSeconds(1),
        errorCodesToAdd: null
    )
{
    protected override bool ShouldRetryOn(Exception? exception) =>
        base.ShouldRetryOn(
            exception is InvalidOperationException { InnerException: { } inner } ? inner : exception
        );
}
