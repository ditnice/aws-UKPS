using System.Globalization;
using System.Security.Claims;
using Bogus;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.Data;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.WebApi;
using UKPS.Api.WebApi.InternalServices.Identity;

namespace UKPS.Api.Tests.WebApi;

[Collection(DatabaseCollection.Name)]
public sealed class TokenValidationHandlerTests : DatabaseTestBase
{
    private const string ClientId = "test-client-id";

    private readonly User _user;
    private readonly User _userWithMultipleMemberships;
    private UserOrgMembership UserMembership => _user.UserOrgMemberships!.Single();
    private readonly Faker<Organisation> _orgFaker;
    private readonly Faker<UserOrgMembership> _membershipFaker;
    private readonly Faker<User> _userFaker;

    private readonly TokenValidationHandler _handler;

    public TokenValidationHandlerTests(PostgresFixture fixture)
        : base(fixture)
    {
        _orgFaker = new OrganisationFaker().RuleFor(x => x.Status, _ => UserOrgStatus.Active);
        _membershipFaker = new UserOrgMembershipFaker()
            .RuleFor(x => x.Status, _ => UserOrgMembershipStatus.Active)
            .RuleFor(x => x.Organisation, _ => _orgFaker.Generate());
        _userFaker = new UserFaker().RuleFor(
            x => x.UserOrgMemberships,
            _ => _membershipFaker.Generate(1)
        );
        _user = _userFaker.Generate();
        var options = Options.Create(
            new CognitoOptions
            {
                ClientId = "test-client-id",
                ClientSecret = "test-client-secret",
                Region = "eu-west-2",
                UserPoolId = "eu-west-2_test123",
            }
        );
        _userWithMultipleMemberships = _userFaker.RuleFor(
            x => x.UserOrgMemberships,
            _ => _membershipFaker.Generate(3)
        );
        _handler = new TokenValidationHandler(Context, options);
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await AddEntity(_user, TestContext.Current.CancellationToken);
        await AddEntity(_userWithMultipleMemberships, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_ShouldAppendClaims_WhenTokenIsValidAndUserHasSingleMembership()
    {
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _user.CognitoUsername
        );

        await _handler.Handle(context, CancellationToken.None);

        context.Result.ShouldBeNull();

        var identity = context.Principal!.Identity.ShouldBeOfType<ClaimsIdentity>();

        AssertIdentityMatchesUserAndMembership(identity, _user, UserMembership);
        identity.FindFirst(UkpsClaimTypes.ApprovalBody).ShouldBeNull();
    }

    [Fact]
    public async Task Handle_ShouldAppendApprovalBodyClaim_WhenSelectedOrganisationIsAnApprovalBody()
    {
        await Context
            .Organisations.Where(x => x.Id == UserMembership.OrganisationId)
            .ExecuteUpdateAsync(
                x => x.SetProperty(o => o.ApprovalBody, ApprovalBody.Jcvi),
                TestContext.Current.CancellationToken
            );
        Context.ChangeTracker.Clear();
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _user.CognitoUsername
        );

        await _handler.Handle(context, CancellationToken.None);

        context.Result.ShouldBeNull();
        var identity = context.Principal!.Identity.ShouldBeOfType<ClaimsIdentity>();
        identity.FindFirst(UkpsClaimTypes.ApprovalBody)?.Value.ShouldBe(nameof(ApprovalBody.Jcvi));
    }

    [Fact]
    public async Task Handle_ShouldAppendClaimsForSelectedOrganisation_WhenUserHasMultipleMemberships()
    {
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _userWithMultipleMemberships.CognitoUsername
        );

        var selectedMembership = _userWithMultipleMemberships.UserOrgMemberships!.ElementAt(1);

        var user = await Context.Users.FindAsync(
            [_userWithMultipleMemberships.Id],
            TestContext.Current.CancellationToken
        );
        user!.TryUpdateCurrentOrganisation(selectedMembership.OrganisationId).ShouldBeTrue();
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _handler.Handle(context, CancellationToken.None);

        context.Result.ShouldBeNull();

        var identity = context.Principal!.Identity.ShouldBeOfType<ClaimsIdentity>();

        AssertIdentityMatchesUserAndMembership(
            identity,
            _userWithMultipleMemberships,
            selectedMembership
        );
    }

    [Fact]
    public async Task Handle_ShouldAppendSelectableOrganisationIdClaims_WhenUserHasMultipleMemberships()
    {
        UserOrgMembership[] memberships =
            _userWithMultipleMemberships.UserOrgMemberships!.ToArray();
        await Context
            .Organisations.Where(x => x.Id == memberships[2].OrganisationId)
            .ExecuteUpdateAsync(
                x => x.SetProperty(o => o.Status, UserOrgStatus.Inactive),
                TestContext.Current.CancellationToken
            );
        Context.ChangeTracker.Clear();
        var user = await Context
            .Users.Include(x => x.UserOrgMemberships)!
                .ThenInclude(x => x.Organisation)
            .SingleAsync(
                x => x.Id == _userWithMultipleMemberships.Id,
                TestContext.Current.CancellationToken
            );
        user.TryUpdateCurrentOrganisation(memberships[0].OrganisationId).ShouldBeTrue();
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _userWithMultipleMemberships.CognitoUsername
        );

        await _handler.Handle(context, CancellationToken.None);

        context.Result.ShouldBeNull();
        var identity = context.Principal!.Identity.ShouldBeOfType<ClaimsIdentity>();
        identity
            .FindAll(UkpsClaimTypes.SelectableOrganisationId)
            .Select(x => x.Value)
            .ShouldBe(memberships[..2].Select(x => $"{x.OrganisationId}"), ignoreOrder: true);
    }

    [Fact]
    public async Task Handle_ShouldAppendTheOrganisationTypeOfTheSelectedOrganisation_WhenUserHasMultipleMemberships()
    {
        UserOrgMembership[] memberships =
            _userWithMultipleMemberships.UserOrgMemberships!.ToArray();
        int[] organisationIds = memberships.Select(x => x.OrganisationId).ToArray();
        // Every organisation gets the same type except the selected one, so the claim can only
        // match if it comes from the selected membership.
        await Context
            .Organisations.Where(x => organisationIds.Contains(x.Id))
            .ExecuteUpdateAsync(
                x => x.SetProperty(o => o.OrganisationType, OrganisationType.PharmaCompany),
                TestContext.Current.CancellationToken
            );
        await Context
            .Organisations.Where(x => x.Id == memberships[1].OrganisationId)
            .ExecuteUpdateAsync(
                x => x.SetProperty(o => o.OrganisationType, OrganisationType.HorizonScanning),
                TestContext.Current.CancellationToken
            );
        Context.ChangeTracker.Clear();
        var user = await Context
            .Users.Include(x => x.UserOrgMemberships)!
                .ThenInclude(x => x.Organisation)
            .SingleAsync(
                x => x.Id == _userWithMultipleMemberships.Id,
                TestContext.Current.CancellationToken
            );
        user.TryUpdateCurrentOrganisation(memberships[1].OrganisationId).ShouldBeTrue();
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _userWithMultipleMemberships.CognitoUsername
        );

        await _handler.Handle(context, CancellationToken.None);

        context.Result.ShouldBeNull();
        var identity = context.Principal!.Identity.ShouldBeOfType<ClaimsIdentity>();
        identity
            .FindFirst(UkpsClaimTypes.OrganisationType)
            .ShouldNotBeNull()
            .Value.ShouldBe(nameof(OrganisationType.HorizonScanning));
    }

    [Fact]
    public async Task Handle_ShouldRequireRecoveryOrFail_WhenUserDoesNotHaveAuthorisedMembership()
    {
        var invalidStatuses = Enum.GetValues<UserOrgMembershipStatus>()
            .Except([UserOrgMembershipStatus.Active, UserOrgMembershipStatus.Inactive]);
        foreach (UserOrgMembershipStatus status in invalidStatuses)
        {
            Faker<UserOrgMembership> invalidMembershipFaker = _membershipFaker.RuleFor(
                x => x.Status,
                _ => status
            );
            User testUser = _userFaker
                .RuleFor(x => x.UserOrgMemberships, _ => invalidMembershipFaker.Generate(1))
                .Generate();
            await AddEntity(testUser, TestContext.Current.CancellationToken);

            var context = CreateTokenValidatedContext(
                tokenUse: "access",
                clientId: ClientId,
                username: testUser.CognitoUsername
            );

            // Act
            await _handler.Handle(context, CancellationToken.None);

            // Assert
            if (testUser.UserOrgMemberships!.Single().Status == UserOrgMembershipStatus.Deactivated)
            {
                AssertOrganisationSelectionRequired(
                    context,
                    AuthenticationFailCode.MembershipDeactivated
                );
                context
                    .Principal!.FindFirst(UkpsClaimTypes.Email)!
                    .Value.ShouldBe(testUser.WorkEmail);
            }
            else
            {
                context.Result.ShouldNotBeNull();
                context.Result.Failure.ShouldNotBeNull();
                context.Result.Failure.Message.ShouldBe(
                    AuthenticationFailCode.MembershipNotInValidState.ToString()
                );
            }
        }
    }

    [Fact]
    public async Task Handle_ShouldPreserveIdentityWithoutOrganisationClaims_WhenSoleMembershipIsDeactivated()
    {
        UserMembership.Deactivate();
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _user.CognitoUsername
        );

        await _handler.Handle(context, TestContext.Current.CancellationToken);

        AssertOrganisationSelectionRequired(context, AuthenticationFailCode.MembershipDeactivated);
        context.Principal!.FindFirst(UkpsClaimTypes.Email)!.Value.ShouldBe(_user.WorkEmail);
        context
            .Principal.FindFirst(UkpsClaimTypes.Username)!
            .Value.ShouldBe(_user.CognitoUsername.Value);
    }

    [Fact]
    public async Task Handle_ShouldPreserveIdentityWithoutOrganisationClaims_WhenSelectedMembershipIsDeactivated()
    {
        UserOrgMembership[] memberships =
            _userWithMultipleMemberships.UserOrgMemberships!.ToArray();
        _userWithMultipleMemberships
            .TryUpdateCurrentOrganisation(memberships[1].OrganisationId)
            .ShouldBeTrue();
        foreach (UserOrgMembership membership in memberships)
        {
            membership.Deactivate();
        }
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _userWithMultipleMemberships.CognitoUsername
        );

        await _handler.Handle(context, TestContext.Current.CancellationToken);

        AssertOrganisationSelectionRequired(context, AuthenticationFailCode.MembershipDeactivated);
        context
            .Principal!.FindFirst(UkpsClaimTypes.Email)!
            .Value.ShouldBe(_userWithMultipleMemberships.WorkEmail);
    }

    [Fact]
    public async Task Handle_ShouldFail_WhenTokenUseIsNotAccess()
    {
        var context = CreateTokenValidatedContext(
            tokenUse: "id",
            clientId: ClientId,
            username: _user.CognitoUsername
        );

        await _handler.Handle(context, CancellationToken.None);

        context.Result.ShouldNotBeNull();
        context.Result.Failure.ShouldNotBeNull();
        context.Result.Failure.Message.ShouldBe("Token is not an access token.");
    }

    [Fact]
    public async Task Handle_ShouldFail_WhenTokenUseIsMissing()
    {
        var context = CreateTokenValidatedContext(
            tokenUse: null,
            clientId: ClientId,
            username: _user.CognitoUsername
        );

        // Act
        await _handler.Handle(context, CancellationToken.None);

        // Assert
        context.Result.ShouldNotBeNull();
        context.Result.Failure.ShouldNotBeNull();
        context.Result.Failure.Message.ShouldBe("Token is not an access token.");
    }

    [Fact]
    public async Task Handle_ShouldFail_WhenClientIdIsInvalid()
    {
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: "wrong-client-id",
            username: _user.CognitoUsername
        );

        // Act
        await _handler.Handle(context, CancellationToken.None);

        // Assert
        context.Result.ShouldNotBeNull();
        context.Result.Failure.ShouldNotBeNull();
        context.Result.Failure.Message.ShouldBe("Token was not issued to the expected client.");
    }

    [Fact]
    public async Task Handle_ShouldFail_WhenClientIdIsMissing()
    {
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: null,
            username: _user.CognitoUsername
        );

        // Act
        await _handler.Handle(context, CancellationToken.None);

        // Assert
        context.Result.ShouldNotBeNull();
        context.Result.Failure.ShouldNotBeNull();
        context.Result.Failure.Message.ShouldBe("Token was not issued to the expected client.");
    }

    [Fact]
    public async Task Handle_ShouldFail_WhenUserDoesNotExist()
    {
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: CognitoUsername.GenerateNew()
        );

        await _handler.Handle(context, CancellationToken.None);

        context.Result.ShouldNotBeNull();
        context.Result.Failure.ShouldNotBeNull();
        context.Result.Failure.ShouldNotBeNull();
        context.Result.Failure.Message.ShouldBe(
            AuthenticationFailCode.NoDbUserExistsWithUsername.ToString()
        );
    }

    [Fact]
    public async Task Handle_ShouldRequireOrganisationSelection_WhenMultipleMembershipsAndNoneSelected()
    {
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _userWithMultipleMemberships.CognitoUsername
        );

        await _handler.Handle(context, CancellationToken.None);

        AssertOrganisationSelectionRequired(
            context,
            AuthenticationFailCode.SelectedOrganisationRequired
        );
    }

    [Fact]
    public async Task Handle_ShouldPreserveIdentityWithoutOrganisationClaims_WhenSelectedMembershipIsDeactivatedAndOthersAreAuthorised()
    {
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _userWithMultipleMemberships.CognitoUsername
        );

        var selectedMembership = _userWithMultipleMemberships.UserOrgMemberships!.ElementAt(1);
        _userWithMultipleMemberships
            .TryUpdateCurrentOrganisation(selectedMembership.OrganisationId)
            .ShouldBeTrue();
        selectedMembership.Deactivate();
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _handler.Handle(context, CancellationToken.None);

        AssertOrganisationSelectionRequired(context, AuthenticationFailCode.MembershipDeactivated);
    }

    [Fact]
    public async Task Handle_ShouldRequireOrganisationSelection_WhenNoneSelectedAndOthersAreDeactivated()
    {
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _userWithMultipleMemberships.CognitoUsername
        );

        UserOrgMembership[] memberships =
            _userWithMultipleMemberships.UserOrgMemberships!.ToArray();
        memberships[0].Deactivate();
        memberships[2].Deactivate();
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _handler.Handle(context, CancellationToken.None);

        AssertOrganisationSelectionRequired(
            context,
            AuthenticationFailCode.SelectedOrganisationRequired
        );
    }

    [Fact]
    public async Task Handle_ShouldRequireOrganisationSelection_WhenMultipleMembershipsAreDeactivatedAndNoneSelected()
    {
        UserOrgMembership[] memberships =
            _userWithMultipleMemberships.UserOrgMemberships!.ToArray();
        foreach (UserOrgMembership membership in memberships)
        {
            membership.Deactivate();
        }
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _userWithMultipleMemberships.CognitoUsername
        );

        await _handler.Handle(context, CancellationToken.None);

        AssertOrganisationSelectionRequired(
            context,
            AuthenticationFailCode.SelectedOrganisationRequired
        );
    }

    [Fact]
    public async Task Handle_ShouldFail_WhenMultipleMembershipsAndNoneAreSelectable()
    {
        User testUser = _userFaker
            .RuleFor(
                x => x.UserOrgMemberships,
                _ =>
                    _membershipFaker
                        .RuleFor(x => x.Status, _ => UserOrgMembershipStatus.Deactivated)
                        .RuleFor(
                            x => x.Organisation,
                            _ =>
                                new OrganisationFaker()
                                    .RuleFor(x => x.Status, _ => UserOrgStatus.Inactive)
                                    .Generate()
                        )
                        .Generate(2)
            )
            .Generate();
        await AddEntity(testUser, TestContext.Current.CancellationToken);

        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: testUser.CognitoUsername
        );

        await _handler.Handle(context, CancellationToken.None);

        context.Result.ShouldNotBeNull();
        context.Result.Failure.ShouldNotBeNull();
        context.Result.Failure.Message.ShouldBe(
            AuthenticationFailCode.MembershipDeactivated.ToString()
        );
        var identity = context.Principal!.Identity.ShouldBeOfType<ClaimsIdentity>();
        identity.FindFirst(UkpsClaimTypes.OrganisationSelectionFailure).ShouldBeNull();
    }

    [Fact]
    public async Task Handle_ShouldFail_WhenSingleMembershipOrganisationIsNotActive()
    {
        UserOrgStatus[] nonActiveStatuses = Enum.GetValues<UserOrgStatus>()
            .Except([UserOrgStatus.Active])
            .ToArray();

        foreach (UserOrgStatus nonActiveStatus in nonActiveStatuses)
        {
            User testUser = _userFaker
                .RuleFor(
                    x => x.UserOrgMemberships,
                    _ =>
                        _membershipFaker
                            .RuleFor(
                                x => x.Organisation,
                                _ => _orgFaker.Generate().Update(o => o.Status = nonActiveStatus)
                            )
                            .Generate(1)
                )
                .Generate();
            await AddEntity(testUser, TestContext.Current.CancellationToken);

            var context = CreateTokenValidatedContext(
                tokenUse: "access",
                clientId: ClientId,
                username: testUser.CognitoUsername
            );

            await _handler.Handle(context, CancellationToken.None);

            context.Result.ShouldNotBeNull();
            context.Result.Failure.ShouldNotBeNull();
            context.Result.Failure.Message.ShouldBe(
                AuthenticationFailCode.OrganisationNotActive.ToString()
            );
        }
    }

    [Fact]
    public async Task Handle_ShouldRequireOrganisationSelection_WhenSelectedOrganisationIsNoLongerActive()
    {
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _userWithMultipleMemberships.CognitoUsername
        );

        var selectedMembership = _userWithMultipleMemberships.UserOrgMemberships!.ElementAt(1);
        _userWithMultipleMemberships
            .TryUpdateCurrentOrganisation(selectedMembership.OrganisationId)
            .ShouldBeTrue();
        selectedMembership.Organisation!.Status = UserOrgStatus.Inactive;
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _handler.Handle(context, CancellationToken.None);

        AssertOrganisationSelectionRequired(
            context,
            AuthenticationFailCode.SelectedOrganisationIsNotValid
        );
    }

    [Fact]
    public async Task Handle_ShouldAppendClaimsForOnlyActiveOrganisation_WhenOtherOrganisationsAreNotActive()
    {
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _userWithMultipleMemberships.CognitoUsername
        );

        UserOrgMembership[] memberships =
            _userWithMultipleMemberships.UserOrgMemberships!.ToArray();
        memberships[0].Organisation!.Status = UserOrgStatus.Inactive;
        memberships[2].Organisation!.Status = UserOrgStatus.RequestedAccess;
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _handler.Handle(context, CancellationToken.None);

        context.Result.ShouldBeNull();
        var identity = context.Principal!.Identity.ShouldBeOfType<ClaimsIdentity>();
        identity.FindFirst(UkpsClaimTypes.OrganisationSelectionFailure).ShouldBeNull();
        AssertIdentityMatchesUserAndMembership(
            identity,
            _userWithMultipleMemberships,
            memberships[1]
        );
    }

    [Fact]
    public async Task Handle_ShouldFail_WhenMultipleMembershipsAndNoOrganisationsAreActive()
    {
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _userWithMultipleMemberships.CognitoUsername
        );

        foreach (UserOrgMembership membership in _userWithMultipleMemberships.UserOrgMemberships!)
        {
            membership.Organisation!.Status = UserOrgStatus.Inactive;
        }
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _handler.Handle(context, CancellationToken.None);

        context.Result.ShouldNotBeNull();
        context.Result.Failure.ShouldNotBeNull();
        context.Result.Failure.Message.ShouldBe(
            AuthenticationFailCode.OrganisationNotActive.ToString()
        );
        var identity = context.Principal!.Identity.ShouldBeOfType<ClaimsIdentity>();
        identity.FindFirst(UkpsClaimTypes.OrganisationSelectionFailure).ShouldBeNull();
    }

    [Fact]
    public async Task Handle_ShouldThrowInvalidOperationException_WhenIdentitySubCannotBeFound()
    {
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: null
        );
        await Should.ThrowAsync<InvalidOperationException>(() =>
        {
            return _handler.Handle(context, CancellationToken.None);
        });
    }

    [Fact]
    public async Task Handle_ShouldNotAddClaims_WhenUserHasNoMemberships()
    {
        var userWithNoMembership = _userFaker
            .RuleFor(x => x.UserOrgMemberships, _ => [])
            .Generate();
        await AddEntity(userWithNoMembership, TestContext.Current.CancellationToken);

        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: userWithNoMembership.CognitoUsername
        );

        await _handler.Handle(context, CancellationToken.None);

        var identity = context.Principal!.Identity.ShouldBeOfType<ClaimsIdentity>();

        identity.FindFirst(UkpsClaimTypes.Email).ShouldBeNull();
        identity.FindFirst(UkpsClaimTypes.OrganisationId).ShouldBeNull();
        identity.FindFirst(UkpsClaimTypes.UserRole).ShouldBeNull();
    }

    private static void AssertOrganisationSelectionRequired(
        TokenValidatedContext context,
        AuthenticationFailCode expectedFailCode
    )
    {
        context.Result.ShouldBeNull();

        var identity = context.Principal!.Identity.ShouldBeOfType<ClaimsIdentity>();
        identity
            .FindFirst(UkpsClaimTypes.OrganisationSelectionFailure)
            .ShouldNotBeNull()
            .Value.ShouldBe(expectedFailCode.ToString());
        identity.FindFirst(UkpsClaimTypes.Email).ShouldNotBeNull();
        identity.FindFirst(UkpsClaimTypes.OrganisationId).ShouldBeNull();
        identity.FindFirst(UkpsClaimTypes.UserRole).ShouldBeNull();
    }

    [Fact]
    public async Task Handle_ShouldFailWithTokenRevoked_WhenSessionAuthenticatedBeforeTokensValidAfter()
    {
        DateTime revokedAt = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        await RevokeIssuedTokens(_user, revokedAt);
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _user.CognitoUsername,
            authTime: revokedAt.AddSeconds(-1),
            issuedAt: revokedAt.AddSeconds(-1)
        );

        await _handler.Handle(context, CancellationToken.None);

        AssertTokenRevoked(context);
    }

    [Fact]
    public async Task Handle_ShouldFailWithTokenRevoked_WhenSessionAuthenticatedInSameSecondAsRevocation()
    {
        DateTime revokedAt = new(2026, 12, 2, 12, 0, 0, 500, DateTimeKind.Utc);
        await RevokeIssuedTokens(_user, revokedAt);
        DateTime sameSecond = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _user.CognitoUsername,
            authTime: sameSecond,
            issuedAt: sameSecond
        );

        await _handler.Handle(context, CancellationToken.None);

        AssertTokenRevoked(context);
    }

    [Fact]
    public async Task Handle_ShouldFailWithTokenRevoked_WhenSessionRefreshedAfterRevocation()
    {
        DateTime revokedAt = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        await RevokeIssuedTokens(_user, revokedAt);
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _user.CognitoUsername,
            authTime: revokedAt.AddMinutes(-30),
            issuedAt: revokedAt.AddSeconds(5)
        );

        await _handler.Handle(context, CancellationToken.None);

        AssertTokenRevoked(context);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(60)]
    public async Task Handle_ShouldAppendClaims_WhenSessionAuthenticatedAfterTokensValidAfter(
        int secondsAfterRevocation
    )
    {
        DateTime revokedAt = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        await RevokeIssuedTokens(_user, revokedAt);
        DateTime authenticatedAt = revokedAt.AddSeconds(secondsAfterRevocation);
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _user.CognitoUsername,
            authTime: authenticatedAt,
            issuedAt: authenticatedAt
        );

        await _handler.Handle(context, CancellationToken.None);

        context.Result.ShouldBeNull();
        var identity = context.Principal!.Identity.ShouldBeOfType<ClaimsIdentity>();
        AssertIdentityMatchesUserAndMembership(identity, _user, UserMembership);
    }

    [Fact]
    public async Task Handle_ShouldFailWithTokenRevoked_WhenTokensRevokedAndTokenHasNoAuthTime()
    {
        DateTime revokedAt = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        await RevokeIssuedTokens(_user, revokedAt);
        var context = CreateTokenValidatedContext(
            tokenUse: "access",
            clientId: ClientId,
            username: _user.CognitoUsername,
            issuedAt: revokedAt.AddSeconds(60)
        );

        await _handler.Handle(context, CancellationToken.None);

        AssertTokenRevoked(context);
    }

    private static void AssertTokenRevoked(TokenValidatedContext context)
    {
        context.Result.ShouldNotBeNull();
        context.Result.Failure.ShouldNotBeNull();
        context.Result.Failure.Message.ShouldBe(AuthenticationFailCode.TokenRevoked.ToString());
    }

    private async Task RevokeIssuedTokens(User user, DateTime revokedAt)
    {
        var tracked = await Context.Users.FindAsync(
            [user.Id],
            TestContext.Current.CancellationToken
        );
        tracked!.RevokeIssuedTokens(revokedAt);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static void AssertIdentityMatchesUserAndMembership(
        ClaimsIdentity identity,
        User user,
        UserOrgMembership userMembership
    )
    {
        identity.FindFirst(UkpsClaimTypes.Email)?.Value.ShouldBe(user.WorkEmail);
        identity
            .FindFirst(UkpsClaimTypes.OrganisationId)
            ?.Value.ShouldBe($"{userMembership.OrganisationId}");
        identity.FindFirst(UkpsClaimTypes.UserRole)?.Value.ShouldBe($"{userMembership.UserRole}");
    }

    private static string ToUnixSeconds(DateTime dateTime) =>
        new DateTimeOffset(dateTime).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    private static TokenValidatedContext CreateTokenValidatedContext(
        string? tokenUse,
        string? clientId,
        CognitoUsername? username,
        DateTime? authTime = null,
        DateTime? issuedAt = null
    )
    {
        var claims = new List<Claim>();

        if (authTime is { } authenticatedAt)
        {
            claims.Add(new Claim("auth_time", ToUnixSeconds(authenticatedAt)));
        }

        if (issuedAt is { } iat)
        {
            claims.Add(new Claim("iat", ToUnixSeconds(iat)));
        }

        if (tokenUse is not null)
        {
            claims.Add(new Claim("token_use", tokenUse));
        }

        if (clientId is not null)
        {
            claims.Add(new Claim("client_id", clientId));
        }

        if (username.HasValue)
        {
            claims.Add(new Claim("username", username.Value.Value));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"));

        var httpContext = new DefaultHttpContext();

        var authenticationScheme = new AuthenticationScheme(
            "Bearer",
            "Bearer",
            typeof(JwtBearerHandler)
        );

        return new TokenValidatedContext(httpContext, authenticationScheme, new JwtBearerOptions())
        {
            Principal = principal,
        };
    }
}
