using Microsoft.EntityFrameworkCore;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Tests.Utilities.Harnesses;

internal static class ServiceTestHarnessExtensions
{
    public static IServiceTestHarness<TService> UpdateCurrentUser<TService>(
        this IServiceTestHarness<TService> serviceTestHarness,
        User user
    )
        where TService : notnull
    {
        UserOrgMembership membership = user.UserOrgMemberships!.First();
        return serviceTestHarness.UpdateCurrentUser(x =>
            x with
            {
                CognitoUsername = user.CognitoUsername,
                OrganisationId = membership.OrganisationId,
                UserRole = membership.UserRole,
                Email = user.WorkEmail,
            }
        );
    }

    public static Task<PasswordSignInAttempt?> GetPasswordSignInAttempt(
        this IServiceTestHarness serviceTestHarness,
        int userId
    ) =>
        serviceTestHarness
            .GetClearedContext()
            .PasswordSignInAttempts.AsNoTracking()
            .SingleOrDefaultAsync(x => x.UserId == userId, TestContext.Current.CancellationToken);

    public static Task<List<PasswordSignInAttempt>> GetPasswordSignInAttempts(
        this IServiceTestHarness serviceTestHarness,
        int userId
    ) =>
        serviceTestHarness
            .GetClearedContext()
            .PasswordSignInAttempts.AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderBy(x => x.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
}
