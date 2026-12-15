using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Bogus;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using NSubstitute.ReceivedExtensions;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.Users;
using UKPS.Api.Application.Users.Dtos;
using UKPS.Api.Application.Users.Errors;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Persistence.StateMachines;
using UKPS.Api.Tests.Application.Users;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.WebApi.Controllers;
using UKPS.Api.WebApi.InternalServices.Authentication;
using SortDirection = UKPS.Api.Application.Common.SortDirection;

namespace UKPS.Api.Tests.WebApi.Controllers;

public class UserControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    public static IEnumerable<
        TheoryDataRow<Result<ResendVerificationEmailError>, HttpStatusCode>
    > ResendVerificationEmailData =>
        [
            new(Result<ResendVerificationEmailError>.Ok(), HttpStatusCode.OK),
            new(
                Result<ResendVerificationEmailError>.Err(
                    new ResendVerificationEmailError.NotFound()
                ),
                HttpStatusCode.NotFound
            ),
            new(
                Result<ResendVerificationEmailError>.Err(
                    new ResendVerificationEmailError.NoPendingVerification()
                ),
                HttpStatusCode.Conflict
            ),
            new(
                Result<ResendVerificationEmailError>.Err(
                    new ResendVerificationEmailError.PendingEmailAlreadyVerified()
                ),
                HttpStatusCode.Conflict
            ),
            new(
                Result<ResendVerificationEmailError>.Err(
                    new ResendVerificationEmailError.Forbidden()
                ),
                HttpStatusCode.NotFound
            ),
            new(
                Result<ResendVerificationEmailError>.Err(
                    new ResendVerificationEmailError.ConcurrencyDetected()
                ),
                HttpStatusCode.Conflict
            ),
        ];

    private const string UsersUrl = "/users";
    private const string StepUpToken = "the-token";
    private readonly WebApplicationFactory<Program> _factory;
    private readonly IUserService _mockUserService = Substitute.For<IUserService>();
    private readonly IReauthenticationService _mockReauthenticationService =
        Substitute.For<IReauthenticationService>();
    private readonly ConsumedStepUpToken _consumedStepUpToken = new(
        userId: 1,
        tokenHash: "hash",
        expiresAt: new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        tokensValidAfter: null
    );
    private readonly HttpClient _client;
    private readonly UpdateUserDetailsCommandFaker _updateUserDetailsCommandFaker = new();

    public UserControllerTests(WebApplicationFactory<Program> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        _factory = factory;
        _client = CreateClient(devAuthenticationEnabled: true);

        _mockReauthenticationService
            .TryConsumeStepUpToken(Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(_consumedStepUpToken);

        PaginatedResponseDto<UserListItemDto> expected = CreatePaginatedResponse();
        _mockUserService
            .GetUsers(Arg.Any<GetUsersQueryDto>(), Arg.Any<CancellationToken>())
            .Returns(Result<PaginatedResponseDto<UserListItemDto>, GetUsersError>.Ok(expected));

        _mockUserService
            .UpdateUserDetails(
                Arg.Any<int>(),
                Arg.Any<UpdateUserDetailsCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result<UserDetailsDto, UpdateUserDetailsError>.Ok(
                    new UserDetailsDtoFaker().Generate()
                )
            );

        _mockUserService
            .GetUserDetailsWithinOrganisation(
                Arg.Any<int>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result<UserInformationDto, GetUsersError>.Ok(
                    new UserInformationDtoFaker().Generate()
                )
            );

        _mockUserService
            .RemoveUser(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<RemovedUserDto, RemoveUserError>.Ok(
                    new RemovedUserDto { DisplayName = "User-1" }
                )
            );
    }

    [Fact]
    public async Task GetCurrentUser_ShouldReturnUserFromTheUserService()
    {
        CurrentUserInformationDto expectedValue = new CurrentUserInformationDtoFaker().Generate();
        _mockUserService.GetCurrentUser(Arg.Any<CancellationToken>()).Returns(expectedValue);

        var url = new Uri($"{UsersUrl}/me", UriKind.Relative);
        var response = await _client.GetAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var data = await response.Content.ReadFromJsonAsync<CurrentUserInformationDto>(
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );
        data.ShouldBeEquivalentTo(expectedValue);
    }

    [Fact]
    public async Task GetUsers_ReturnsOk_WhenOrganisationExists()
    {
        PaginatedResponseDto<UserListItemDto> expected = CreatePaginatedResponse();
        _mockUserService
            .GetUsers(Arg.Any<GetUsersQueryDto>(), Arg.Any<CancellationToken>())
            .Returns(Result<PaginatedResponseDto<UserListItemDto>, GetUsersError>.Ok(expected));

        var url = AppendQueryParams(UsersUrl, CreateQuery());
        var response = await _client.GetAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var content = await response.Content.ReadFromJsonAsync<
            PaginatedResponseDto<UserListItemDto>
        >(TestJsonOptions.Default, TestContext.Current.CancellationToken);

        content.ShouldNotBeNull();
        ShouldBeEquivalentTo(expected, content);
    }

    [Fact]
    public async Task GetUsers_ReturnsNotFound_WhenOrganisationDoesNotExist()
    {
        _mockUserService
            .GetUsers(Arg.Any<GetUsersQueryDto>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<PaginatedResponseDto<UserListItemDto>, GetUsersError>.Err(
                    new GetUsersError.OrganisationNotFound(1)
                )
            );

        var url = AppendQueryParams(UsersUrl, CreateQuery());
        var response = await _client.GetAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var content = await response.Content.ReadAsStringAsync(
            TestContext.Current.CancellationToken
        );
        content.ShouldBe("Organisation not found.");
    }

    [Fact]
    public async Task GetUsers_ReturnsForbid_WhenNotAllowed()
    {
        var sampleId = 1;
        _mockUserService
            .GetUsers(Arg.Any<GetUsersQueryDto>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<PaginatedResponseDto<UserListItemDto>, GetUsersError>.Err(
                    new GetUsersError.NotAllowed(sampleId)
                )
            );

        var url = AppendQueryParams(UsersUrl, CreateQuery());
        var response = await _client.GetAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetUsers_PassesQueryValuesToService()
    {
        _mockUserService
            .GetUsers(Arg.Any<GetUsersQueryDto>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<PaginatedResponseDto<UserListItemDto>, GetUsersError>.Err(
                    new GetUsersError.OrganisationNotFound(1)
                )
            );
        GetUsersQueryDtoFaker faker = new GetUsersQueryDtoFaker();
        foreach (var _ in Enumerable.Range(0, 50))
        {
            _mockUserService.ClearReceivedCalls();
            var query = faker.Generate();
            var url = AppendQueryParams(UsersUrl, query);
            await _client.GetAsync(url, TestContext.Current.CancellationToken);

            await _mockUserService
                .Received(1)
                .GetUsers(
                    Arg.Do<GetUsersQueryDto>(x => x.ShouldBeEquivalentTo(query)),
                    Arg.Any<CancellationToken>()
                );
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetUsers_ReturnsBadRequest_WhenPageIsLessThanOne(int page)
    {
        var query = CreateQuery() with { Page = page };
        var url = AppendQueryParams(UsersUrl, query);
        var response = await _client.GetAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task GetUsers_ReturnsBadRequest_WhenPageSizeIsOutsideAllowedRange(int pageSize)
    {
        var query = CreateQuery() with { PageSize = pageSize };
        var url = AppendQueryParams(UsersUrl, query);
        var response = await _client.GetAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisation_ReturnsOk_WhenTheUserIsAMember()
    {
        UserInformationDto expected = new UserInformationDtoFaker().Generate();
        _mockUserService
            .GetUserDetailsWithinOrganisation(
                Arg.Any<int>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result<UserInformationDto, GetUsersError>.Ok(expected));

        var response = await _client.GetAsync(
            UserWithinOrganisationUrl(expected.UserId, expected.OrganisationId),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var content = await response.Content.ReadFromJsonAsync<UserInformationDto>(
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );
        content.ShouldBeEquivalentTo(expected);
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisation_PassesRouteValuesToService()
    {
        _ = await _client.GetAsync(
            UserWithinOrganisationUrl(userId: 7, organisationId: 12),
            TestContext.Current.CancellationToken
        );

        await _mockUserService
            .Received(1)
            .GetUserDetailsWithinOrganisation(7, 12, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisation_ReturnsNotFound_WhenOrganisationDoesNotExist()
    {
        _mockUserService
            .GetUserDetailsWithinOrganisation(
                Arg.Any<int>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result<UserInformationDto, GetUsersError>.Err(
                    new GetUsersError.OrganisationNotFound(1)
                )
            );

        var response = await _client.GetAsync(
            UserWithinOrganisationUrl(userId: 1, organisationId: 1),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisation_ReturnsNotFound_WhenTheUserIsNotAMember()
    {
        _mockUserService
            .GetUserDetailsWithinOrganisation(
                Arg.Any<int>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result<UserInformationDto, GetUsersError>.Err(new GetUsersError.UserNotFound(2, 1))
            );

        var response = await _client.GetAsync(
            UserWithinOrganisationUrl(userId: 2, organisationId: 1),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisation_ReturnsNotFound_WhenNotAllowed()
    {
        _mockUserService
            .GetUserDetailsWithinOrganisation(
                Arg.Any<int>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result<UserInformationDto, GetUsersError>.Err(new GetUsersError.NotAllowed(1))
            );

        var response = await _client.GetAsync(
            UserWithinOrganisationUrl(userId: 1, organisationId: 1),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetUserDetailsWithinOrganisation_ShouldConcealDeniedAndMissingResources(
        bool missingOrganisation
    )
    {
        GetUsersError missing = missingOrganisation
            ? new GetUsersError.OrganisationNotFound(1)
            : new GetUsersError.UserNotFound(2, 1);
        _mockUserService
            .GetUserDetailsWithinOrganisation(2, 1, Arg.Any<CancellationToken>())
            .Returns(
                Result<UserInformationDto, GetUsersError>.Err(new GetUsersError.NotAllowed(1)),
                Result<UserInformationDto, GetUsersError>.Err(missing)
            );

        var denied = await _client.GetAsync(
            UserWithinOrganisationUrl(userId: 2, organisationId: 1),
            TestContext.Current.CancellationToken
        );
        var absent = await _client.GetAsync(
            UserWithinOrganisationUrl(userId: 2, organisationId: 1),
            TestContext.Current.CancellationToken
        );

        denied.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        absent.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var deniedBody = JsonNode
            .Parse(await denied.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!
            .AsObject();
        var absentBody = JsonNode
            .Parse(await absent.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!
            .AsObject();
        deniedBody.Remove("traceId");
        absentBody.Remove("traceId");
        JsonNode.DeepEquals(deniedBody, absentBody).ShouldBeTrue();
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisationAdminView_ReturnsOk_WhenTheUserIsAMember()
    {
        UserInformationAdminViewDto expected = new UserInformationAdminViewDtoFaker().Generate();
        _mockUserService
            .GetUserDetailsWithinOrganisationAdminView(
                Arg.Any<int>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result<UserInformationAdminViewDto, GetUsersError>.Ok(expected));

        var response = await _client.GetAsync(
            UserWithinOrganisationAdminViewUrl(expected.UserId, expected.OrganisationId),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var content = await response.Content.ReadFromJsonAsync<UserInformationAdminViewDto>(
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );
        content.ShouldBeEquivalentTo(expected);
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisationAdminView_PassesRouteValuesToService()
    {
        _ = await _client.GetAsync(
            UserWithinOrganisationAdminViewUrl(userId: 7, organisationId: 12),
            TestContext.Current.CancellationToken
        );

        await _mockUserService
            .Received(1)
            .GetUserDetailsWithinOrganisationAdminView(7, 12, Arg.Any<CancellationToken>());
    }

    public static TheoryData<GetUsersError> GetUserDetailsWithinOrganisationAdminViewErrors =>
        [
            new GetUsersError.OrganisationNotFound(1),
            new GetUsersError.UserNotFound(2, 1),
            new GetUsersError.NotAllowed(1),
        ];

    [Theory]
    [MemberData(nameof(GetUserDetailsWithinOrganisationAdminViewErrors))]
    public async Task GetUserDetailsWithinOrganisationAdminView_ReturnsNotFound_WhenTheServiceReturnsAnError(
        GetUsersError error
    )
    {
        _mockUserService
            .GetUserDetailsWithinOrganisationAdminView(
                Arg.Any<int>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result<UserInformationAdminViewDto, GetUsersError>.Err(error));

        var response = await _client.GetAsync(
            UserWithinOrganisationAdminViewUrl(userId: 2, organisationId: 1),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetUserDetailsWithinOrganisationAdminView_ShouldConcealDeniedAndMissingResources(
        bool missingOrganisation
    )
    {
        GetUsersError missing = missingOrganisation
            ? new GetUsersError.OrganisationNotFound(1)
            : new GetUsersError.UserNotFound(2, 1);
        _mockUserService
            .GetUserDetailsWithinOrganisationAdminView(2, 1, Arg.Any<CancellationToken>())
            .Returns(
                Result<UserInformationAdminViewDto, GetUsersError>.Err(
                    new GetUsersError.NotAllowed(1)
                ),
                Result<UserInformationAdminViewDto, GetUsersError>.Err(missing)
            );

        var denied = await _client.GetAsync(
            UserWithinOrganisationAdminViewUrl(userId: 2, organisationId: 1),
            TestContext.Current.CancellationToken
        );
        var absent = await _client.GetAsync(
            UserWithinOrganisationAdminViewUrl(userId: 2, organisationId: 1),
            TestContext.Current.CancellationToken
        );

        denied.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        absent.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var deniedBody = JsonNode
            .Parse(await denied.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!
            .AsObject();
        var absentBody = JsonNode
            .Parse(await absent.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!
            .AsObject();
        deniedBody.Remove("traceId");
        absentBody.Remove("traceId");
        JsonNode.DeepEquals(deniedBody, absentBody).ShouldBeTrue();
    }

    [Fact]
    public async Task UpdateUserDetails_WhenValidRequest_ShouldReturnOk()
    {
        var response = await SendUpdateUserDetailsRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task UpdateUserDetails_WhenValidRequest_ShouldPassParametersToService()
    {
        var userId = 1;
        var command = _updateUserDetailsCommandFaker.Generate();
        await SendUpdateUserDetailsRequest(userId, _ => command);

        await _mockUserService
            .Received()
            .UpdateUserDetails(userId, command, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateUserDetails_WhenForbidden_ShouldReturnNotFoundResponse()
    {
        _mockUserService
            .UpdateUserDetails(
                Arg.Any<int>(),
                Arg.Any<UpdateUserDetailsCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result<UserDetailsDto, UpdateUserDetailsError>.Err(
                    new UpdateUserDetailsError.Unauthorised()
                )
            );

        var response = await SendUpdateUserDetailsRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UpdateUserDetails_WhenForbiddenOrUserDoesNotExist_ShouldReturnIndistinguishableResponses()
    {
        _mockUserService
            .UpdateUserDetails(1, Arg.Any<UpdateUserDetailsCommand>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<UserDetailsDto, UpdateUserDetailsError>.Err(
                    new UpdateUserDetailsError.Unauthorised()
                )
            );
        _mockUserService
            .UpdateUserDetails(2, Arg.Any<UpdateUserDetailsCommand>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<UserDetailsDto, UpdateUserDetailsError>.Err(
                    new UpdateUserDetailsError.UserDoesNotExist()
                )
            );
        var forbiddenResponse = await SendUpdateUserDetailsRequest(userId: 1);
        var missingResponse = await SendUpdateUserDetailsRequest(userId: 2);

        var forbiddenProblem = await forbiddenResponse.Content.ReadFromJsonAsync<ProblemDetails>(
            TestContext.Current.CancellationToken
        );
        var missingProblem = await missingResponse.Content.ReadFromJsonAsync<ProblemDetails>(
            TestContext.Current.CancellationToken
        );
        forbiddenResponse.StatusCode.ShouldBe(missingResponse.StatusCode);
        forbiddenProblem.ShouldNotBeNull();
        missingProblem.ShouldNotBeNull();
        forbiddenProblem.Title.ShouldBe(missingProblem.Title);
        forbiddenProblem.Detail.ShouldBe(missingProblem.Detail);
    }

    [Fact]
    public async Task UpdateUserDetails_WhenUserDoesNotExist_ShouldReturnNotFoundResponse()
    {
        _mockUserService
            .UpdateUserDetails(
                Arg.Any<int>(),
                Arg.Any<UpdateUserDetailsCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result<UserDetailsDto, UpdateUserDetailsError>.Err(
                    new UpdateUserDetailsError.UserDoesNotExist()
                )
            );

        var response = await SendUpdateUserDetailsRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UpdateUserDetails_WhenValidationError_ShouldReturnValidationError()
    {
        _mockUserService
            .UpdateUserDetails(
                Arg.Any<int>(),
                Arg.Any<UpdateUserDetailsCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result<UserDetailsDto, UpdateUserDetailsError>.Err(
                    new UpdateUserDetailsError.ValidationError("message")
                )
            );

        var response = await SendUpdateUserDetailsRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var validationDetails = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(
            TestContext.Current.CancellationToken
        );
        validationDetails.ShouldNotBeNull();
        var errors = validationDetails.Errors.TryGetValue(
            nameof(UpdateUserDetailsCommand.Value),
            out string[]? e
        )
            ? e
            : null;

        errors.ShouldNotBeNull().ShouldHaveSingleItem().ShouldBe("message");
    }

    [Fact]
    public async Task UpdateUserDetails_WhenCommandIsInvalid_ShouldReturnBadRequestResponse()
    {
        (
            string Label,
            Func<UpdateUserDetailsCommand, UpdateUserDetailsCommand> Value
        )[] modifiers =
        [
            (
                nameof(UpdateUserDetailsCommand.Value),
                x => x with { Property = EditableUserDetail.FullName, Value = string.Empty }
            ),
            (
                nameof(UpdateUserDetailsCommand.Value),
                x => x with { Property = EditableUserDetail.FullName, Value = null! }
            ),
            (
                nameof(UpdateUserDetailsCommand.Value),
                x => x with { Property = EditableUserDetail.WorkPhone, Value = string.Empty }
            ),
            (
                nameof(UpdateUserDetailsCommand.Value),
                x => x with { Property = EditableUserDetail.WorkPhone, Value = null! }
            ),
        ];

        foreach (var mod in modifiers)
        {
            var response = await SendUpdateUserDetailsRequest(overrides: mod.Value);

            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            var errors = await response.Content.ShouldContainValidationErrors();
            errors.ShouldContainKey(mod.Label);
        }
    }

    [Fact]
    public async Task UpdateUserEmail_OnSuccess_ShouldReturn200()
    {
        MockUpdateUserEmailMethod(Result<UpdateUserEmailError>.Ok());
        var response = await SendUpdateUserEmailRequest();
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task UpdateUserEmail_ShouldPassArgumentsToTheServiceMethod()
    {
        int testUserId = 5;
        string testEmail = "testuser@email.com";
        MockUpdateUserEmailMethod(Result<UpdateUserEmailError>.Ok());
        _ = await SendUpdateUserEmailRequest(testUserId, x => x with { Value = testEmail });
        await _mockUserService
            .Received(1)
            .UpdateUserEmail(
                testUserId,
                Arg.Is<UpdateUserEmailCommand>(x => x.Value == testEmail),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task UpdateUserEmail_WhenNewEmailConflicts_ShouldReturnConflictResponse()
    {
        MockUpdateUserEmailMethod(
            Result<UpdateUserEmailError>.Err(new UpdateUserEmailError.ConflictingEmail())
        );
        var response = await SendUpdateUserEmailRequest();
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task UpdateUserEmail_MatchesCurrentEmail_ShouldReturnValidationProblem()
    {
        MockUpdateUserEmailMethod(
            Result<UpdateUserEmailError>.Err(new UpdateUserEmailError.MatchesCurrentEmail())
        );
        var response = await SendUpdateUserEmailRequest();
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var validationProblem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(
            TestContext.Current.CancellationToken
        );

        validationProblem.ShouldNotBeNull();
        validationProblem.Errors.Keys.ShouldContain(nameof(UpdateUserEmailCommand.Value));
    }

    [Fact]
    public async Task UpdateUserEmail_OnNotAuthorisedError_ShouldReturnNotFound()
    {
        MockUpdateUserEmailMethod(
            Result<UpdateUserEmailError>.Err(new UpdateUserEmailError.Unauthorised())
        );
        var response = await SendUpdateUserEmailRequest();
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UpdateUserEmail_OnNotNotFound_ShouldReturnNotFound()
    {
        MockUpdateUserEmailMethod(
            Result<UpdateUserEmailError>.Err(new UpdateUserEmailError.UserDoesNotExist())
        );
        var response = await SendUpdateUserEmailRequest();
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [MemberData(nameof(ResendVerificationEmailData))]
    public async Task ResendVerificationEmail_ShouldMapServiceResponseToHttpResponses(
        Result<ResendVerificationEmailError> result,
        HttpStatusCode expectedCode
    )
    {
        _mockUserService
            .ResendVerificationEmail(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(result);
        var url = new Uri($"{UsersUrl}/{1}/email/resend", UriKind.Relative);
        using StringContent stringContent = new StringContent(string.Empty);
        var response = await _client.PostAsync(
            url,
            stringContent,
            TestContext.Current.CancellationToken
        );
        response.StatusCode.ShouldBe(expectedCode);
    }

    [Fact]
    public async Task ResetUserMfa_WhenSuccessful_ShouldReturnOkWithRecoveryEmailSent()
    {
        MockResetUserMfa(Result<ResetUserMfaError>.Ok());

        var response = await PostResetUserMfa();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var content = await response.Content.ReadFromJsonAsync<ResetUserMfaResponse>(
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );
        content.ShouldNotBeNull().RecoveryEmailSent.ShouldBeTrue();
    }

    [Fact]
    public async Task ResetUserMfa_WhenTheRecoveryEmailWasNotSent_ShouldReturnOkWithRecoveryEmailNotSent()
    {
        MockResetUserMfa(
            Result<ResetUserMfaError>.Err(new ResetUserMfaError.RecoveryEmailNotSent(1))
        );

        var response = await PostResetUserMfa();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var content = await response.Content.ReadFromJsonAsync<ResetUserMfaResponse>(
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );
        content.ShouldNotBeNull().RecoveryEmailSent.ShouldBeFalse();
        await ShouldNotHaveRestoredStepUpToken();
    }

    [Fact]
    public async Task ResetUserMfa_WhenStepUpTokenIsValid_ShouldConsumeItAndResetTheUsersMfa()
    {
        MockResetUserMfa(Result<ResetUserMfaError>.Ok());

        _ = await PostResetUserMfa();

        await _mockReauthenticationService
            .Received(1)
            .TryConsumeStepUpToken(StepUpToken, Arg.Any<CancellationToken>());
        await _mockUserService.Received(1).ResetUserMfa(1, Arg.Any<CancellationToken>());
        await ShouldNotHaveRestoredStepUpToken();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-token")]
    public async Task ResetUserMfa_WhenStepUpTokenIsNotAccepted_ShouldReturn403AndNotReset(
        string? stepUpToken
    )
    {
        _mockReauthenticationService
            .TryConsumeStepUpToken(Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns((ConsumedStepUpToken?)null);

        var response = await PostResetUserMfa(stepUpToken: stepUpToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ReadProblem(response)).Type.ShouldBe(
            ReauthenticationController.ReauthenticationRequiredProblemType
        );
        await _mockReauthenticationService
            .Received(1)
            .TryConsumeStepUpToken(stepUpToken, Arg.Any<CancellationToken>());
        await _mockUserService
            .DidNotReceive()
            .ResetUserMfa(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResetUserMfa_WhenUnauthenticated_ShouldReturn401AndNotConsumeTheStepUpToken()
    {
        using HttpClient client = CreateClient(devAuthenticationEnabled: false);

        var response = await PostResetUserMfa(client);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await _mockReauthenticationService
            .DidNotReceive()
            .TryConsumeStepUpToken(Arg.Any<string?>(), Arg.Any<CancellationToken>());
        await _mockUserService
            .DidNotReceive()
            .ResetUserMfa(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResetUserMfa_WhenNotAllowedOrUserNotFound_ShouldReturnSame404AndRestoreTheStepUpToken()
    {
        MockResetUserMfa(Result<ResetUserMfaError>.Err(new ResetUserMfaError.NotAllowed(1)));
        var notAllowedResponse = await PostResetUserMfa();
        MockResetUserMfa(Result<ResetUserMfaError>.Err(new ResetUserMfaError.UserNotFound(1)));
        var notFoundResponse = await PostResetUserMfa();

        notAllowedResponse.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        notFoundResponse.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        ProblemDetails notAllowedProblem = await ReadProblem(notAllowedResponse);
        ProblemDetails notFoundProblem = await ReadProblem(notFoundResponse);
        notAllowedProblem.Type.ShouldBe(notFoundProblem.Type);
        notAllowedProblem.Title.ShouldBe(notFoundProblem.Title);
        notAllowedProblem.Detail.ShouldBe(notFoundProblem.Detail);
        await _mockReauthenticationService.Received(2).RestoreStepUpToken(_consumedStepUpToken);
    }

    [Fact]
    public async Task ResetUserMfa_WhenResettingSelf_ShouldReturnOther403AndRestoreTheStepUpToken()
    {
        MockResetUserMfa(Result<ResetUserMfaError>.Err(new ResetUserMfaError.CannotResetSelf(1)));

        var response = await PostResetUserMfa();

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ReadProblem(response)).Type.ShouldNotBe(
            ReauthenticationController.ReauthenticationRequiredProblemType
        );
        await _mockReauthenticationService.Received(1).RestoreStepUpToken(_consumedStepUpToken);
    }

    [Fact]
    public async Task ResetUserMfa_WhenTheServiceThrows_ShouldReturn500AndNotRestoreTheStepUpToken()
    {
        _mockUserService
            .ResetUserMfa(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Cognito failed"));

        var response = await PostResetUserMfa();

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        await ShouldNotHaveRestoredStepUpToken();
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_OnSuccess_ShouldReturn200()
    {
        MockVerifyPendingEmailAddressResponse(Result<VerifyPendingEmailAddressError>.Ok());
        HttpResponseMessage response = await SendVerifyPendingEmailAddressRequest();
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_OnValidRequest_ShouldPassValuesToServiceMethod()
    {
        int userId = 43;
        VerifyPendingEmailAddressCommand command = new() { VerificationToken = "iuhf9783hwf" };
        MockVerifyPendingEmailAddressResponse(Result<VerifyPendingEmailAddressError>.Ok());
        _ = await SendVerifyPendingEmailAddressRequest(userId, command);
        await _mockUserService
            .Received(1)
            .VerifyPendingEmailAddress(userId, command, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_WhenUserNotFound_ShouldReturn404()
    {
        MockVerifyPendingEmailAddressResponse(
            Result<VerifyPendingEmailAddressError>.Err(
                new VerifyPendingEmailAddressError.UserNotFound()
            )
        );
        HttpResponseMessage response = await SendVerifyPendingEmailAddressRequest();
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_WhenUnauthorised_ShouldReturn403()
    {
        MockVerifyPendingEmailAddressResponse(
            Result<VerifyPendingEmailAddressError>.Err(
                new VerifyPendingEmailAddressError.Unauthorised()
            )
        );
        HttpResponseMessage response = await SendVerifyPendingEmailAddressRequest();
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_WhenNoPendingEmailToVerify_ShouldReturn409()
    {
        MockVerifyPendingEmailAddressResponse(
            Result<VerifyPendingEmailAddressError>.Err(
                new VerifyPendingEmailAddressError.NoPendingEmailToVerify()
            )
        );
        HttpResponseMessage response = await SendVerifyPendingEmailAddressRequest();
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_WhenEmailAlreadyVerified_ShouldReturn409()
    {
        MockVerifyPendingEmailAddressResponse(
            Result<VerifyPendingEmailAddressError>.Err(
                new VerifyPendingEmailAddressError.EmailAlreadyVerified()
            )
        );
        HttpResponseMessage response = await SendVerifyPendingEmailAddressRequest();
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_WhenInvalidTokenProvided_ShouldReturn400()
    {
        MockVerifyPendingEmailAddressResponse(
            Result<VerifyPendingEmailAddressError>.Err(
                new VerifyPendingEmailAddressError.InvalidTokenProvided()
            )
        );
        HttpResponseMessage response = await SendVerifyPendingEmailAddressRequest();
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_WhenPendingEmailExpired_ShouldReturn410()
    {
        MockVerifyPendingEmailAddressResponse(
            Result<VerifyPendingEmailAddressError>.Err(
                new VerifyPendingEmailAddressError.PendingEmailExpired()
            )
        );
        HttpResponseMessage response = await SendVerifyPendingEmailAddressRequest();
        response.StatusCode.ShouldBe(HttpStatusCode.Gone);
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_WhenConcurrentChangeDetected_ShouldReturn409()
    {
        MockVerifyPendingEmailAddressResponse(
            Result<VerifyPendingEmailAddressError>.Err(
                new VerifyPendingEmailAddressError.ConcurrentChangeDetected()
            )
        );
        HttpResponseMessage response = await SendVerifyPendingEmailAddressRequest();
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CancelPendingEmailChange_OnSuccess_ShouldReturn200()
    {
        MockCancelPendingEmailChange(Result<CancelPendingEmailChangeError>.Ok());
        var response = await SendCancelPendingEmailChangeRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CancelPendingEmailChange_ShouldPassArgumentsToTheServiceMethod()
    {
        int userId = 43;
        MockCancelPendingEmailChange(Result<CancelPendingEmailChangeError>.Ok());

        _ = await SendCancelPendingEmailChangeRequest(userId);

        await _mockUserService
            .Received(1)
            .CancelPendingEmailChange(userId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CancelPendingEmailChange_OnUnauthorisedError_ShouldReturnNotFound()
    {
        MockCancelPendingEmailChange(
            Result<CancelPendingEmailChangeError>.Err(
                new CancelPendingEmailChangeError.Unauthorised()
            )
        );

        var response = await SendCancelPendingEmailChangeRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CancelPendingEmailChange_OnUserDoesNotExist_ShouldReturnNotFound()
    {
        MockCancelPendingEmailChange(
            Result<CancelPendingEmailChangeError>.Err(
                new CancelPendingEmailChangeError.UserDoesNotExist()
            )
        );

        var response = await SendCancelPendingEmailChangeRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CancelPendingEmailChange_WhenNoPendingEmailToCancel_ShouldReturnConflict()
    {
        MockCancelPendingEmailChange(
            Result<CancelPendingEmailChangeError>.Err(
                new CancelPendingEmailChangeError.NoPendingEmailToCancel()
            )
        );

        var response = await SendCancelPendingEmailChangeRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CancelPendingEmailChange_WhenConcurrentChangeDetected_ShouldReturnConflict()
    {
        MockCancelPendingEmailChange(
            Result<CancelPendingEmailChangeError>.Err(
                new CancelPendingEmailChangeError.ConcurrentChangeDetected()
            )
        );

        var response = await SendCancelPendingEmailChangeRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task RemoveUser_WhenValidRequest_ShouldReturnOk()
    {
        var url = new Uri($"{UsersUrl}/{1}", UriKind.Relative);
        var response = await _client.DeleteAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var content = await response.Content.ReadFromJsonAsync<RemovedUserDto>(
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );
        content.ShouldNotBeNull();
        content.DisplayName.ShouldBe("User-1");
    }

    [Fact]
    public async Task RemoveUser_WhenValidRequest_ShouldPassUserIdToService()
    {
        var userId = 42;
        var url = new Uri($"{UsersUrl}/{userId}", UriKind.Relative);
        _ = await _client.DeleteAsync(url, TestContext.Current.CancellationToken);

        await _mockUserService.Received(1).RemoveUser(userId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RemoveUser_WhenNotAllowed_ShouldReturnNotFoundResponse()
    {
        _mockUserService
            .RemoveUser(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<RemovedUserDto, RemoveUserError>.Err(new RemoveUserError.NotAllowed(1))
            );

        var url = new Uri($"{UsersUrl}/{1}", UriKind.Relative);
        var response = await _client.DeleteAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RemoveUser_WhenDeniedOrMissing_ShouldReturnTheSameProblemDetails()
    {
        var url = new Uri($"{UsersUrl}/{1}", UriKind.Relative);
        _mockUserService
            .RemoveUser(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<RemovedUserDto, RemoveUserError>.Err(new RemoveUserError.NotAllowed(1))
            );
        using HttpResponseMessage deniedResponse = await _client.DeleteAsync(
            url,
            TestContext.Current.CancellationToken
        );

        _mockUserService
            .RemoveUser(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<RemovedUserDto, RemoveUserError>.Err(new RemoveUserError.UserNotFound(1))
            );
        using HttpResponseMessage missingResponse = await _client.DeleteAsync(
            url,
            TestContext.Current.CancellationToken
        );

        deniedResponse.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        missingResponse.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        ProblemDetails? deniedProblem =
            await deniedResponse.Content.ReadFromJsonAsync<ProblemDetails>(
                TestContext.Current.CancellationToken
            );
        ProblemDetails? missingProblem =
            await missingResponse.Content.ReadFromJsonAsync<ProblemDetails>(
                TestContext.Current.CancellationToken
            );
        deniedProblem.ShouldNotBeNull();
        missingProblem.ShouldNotBeNull();
        deniedProblem.Status.ShouldBe(missingProblem.Status);
        deniedProblem.Type.ShouldBe(missingProblem.Type);
        deniedProblem.Title.ShouldBe(missingProblem.Title);
        deniedProblem.Detail.ShouldBe(missingProblem.Detail);
    }

    [Fact]
    public async Task RemoveUser_WhenCallerAttemptsToRemoveThemselves_ShouldReturnForbiddenResponse()
    {
        _mockUserService
            .RemoveUser(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<RemovedUserDto, RemoveUserError>.Err(new RemoveUserError.CannotRemoveSelf(1))
            );

        var url = new Uri($"{UsersUrl}/{1}", UriKind.Relative);
        var response = await _client.DeleteAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RemoveUser_WhenUserDoesNotExist_ShouldReturnNotFoundResponse()
    {
        _mockUserService
            .RemoveUser(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<RemovedUserDto, RemoveUserError>.Err(new RemoveUserError.UserNotFound(1))
            );

        var url = new Uri($"{UsersUrl}/{1}", UriKind.Relative);
        var response = await _client.DeleteAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RemoveUser_WhenMembershipIsNotInAValidState_ShouldReturnBadRequestResponse()
    {
        _mockUserService
            .RemoveUser(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<RemovedUserDto, RemoveUserError>.Err(
                    new RemoveUserError.NotAllowedInCurrentState(
                        new StateMachineTransitionResult<UserOrgStatus>()
                        {
                            Success = false,
                            PreviousState = UserOrgStatus.Removed,
                            CurrentState = UserOrgStatus.Removed,
                            PermittedNextState = [],
                        }
                    )
                )
            );

        var url = new Uri($"{UsersUrl}/{1}", UriKind.Relative);
        var response = await _client.DeleteAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task RemoveUser_WhenLastRemainingChampion_ShouldReturnBadRequestProblemDetails()
    {
        _mockUserService
            .RemoveUser(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<RemovedUserDto, RemoveUserError>.Err(
                    new RemoveUserError.LastRemainingChampion(1)
                )
            );

        var response = await _client.DeleteAsync(
            new Uri($"{UsersUrl}/{1}", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem.ShouldNotBeNull();
        problem.Status.ShouldBe(400);
        problem.Title.ShouldBe("Last remaining champion");
        problem.Detail.ShouldBe("This action would leave an organisation without a champion user.");
    }

    private async Task<HttpResponseMessage> SendVerifyPendingEmailAddressRequest(
        int userId = 1,
        VerifyPendingEmailAddressCommand? command = null
    )
    {
        var defaultCommand = new VerifyPendingEmailAddressCommand() { VerificationToken = "token" };
        var url = new Uri($"{UsersUrl}/{userId}/email/verify", UriKind.Relative);
        return await _client.PostAsJsonAsync(
            url,
            command ?? defaultCommand,
            TestContext.Current.CancellationToken
        );
    }

    private void MockVerifyPendingEmailAddressResponse(
        Result<VerifyPendingEmailAddressError> result
    )
    {
        _mockUserService
            .VerifyPendingEmailAddress(
                Arg.Any<int>(),
                Arg.Any<VerifyPendingEmailAddressCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(result);
    }

    private async Task<HttpResponseMessage> SendUpdateUserDetailsRequest(
        int? userId = 1,
        Func<UpdateUserDetailsCommand, UpdateUserDetailsCommand>? overrides = null
    )
    {
        UpdateUserDetailsCommandFaker faker = new();
        var defaultCommand = faker.Generate();
        var command = overrides is not null ? overrides(defaultCommand) : defaultCommand;
        var url = new Uri($"{UsersUrl}/{userId}", UriKind.Relative);
        return await _client.PatchAsJsonAsync(
            url,
            command,
            options: TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );
    }

    private HttpClient CreateClient(bool devAuthenticationEnabled) =>
        _factory
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IUserService>();
                    services.AddSingleton(_mockUserService);
                    services.RemoveAll<IReauthenticationService>();
                    services.AddSingleton(_mockReauthenticationService);
                });
                builder.ConfigureNoDatabase();
                builder.UseSetting("AWS:LoadSecrets", $"{false}");
                builder.UseSetting(
                    $"{DevAuthenticationOptions.SectionName}:{nameof(DevAuthenticationOptions.IsEnabled)}",
                    $"{devAuthenticationEnabled}"
                );
            })
            .CreateClient();

    private void MockResetUserMfa(Result<ResetUserMfaError> result) =>
        _mockUserService.ResetUserMfa(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(result);

    private async Task ShouldNotHaveRestoredStepUpToken() =>
        await _mockReauthenticationService
            .DidNotReceive()
            .RestoreStepUpToken(Arg.Any<ConsumedStepUpToken>());

    private static async Task<ProblemDetails> ReadProblem(HttpResponseMessage response) =>
        (
            await response.Content.ReadFromJsonAsync<ProblemDetails>(
                TestContext.Current.CancellationToken
            )
        ).ShouldNotBeNull();

    private async Task<HttpResponseMessage> PostResetUserMfa(
        HttpClient? client = null,
        string? stepUpToken = StepUpToken
    )
    {
        using HttpRequestMessage request = new(
            HttpMethod.Post,
            new Uri($"{UsersUrl}/1/mfa/reset", UriKind.Relative)
        );
        if (stepUpToken is not null)
        {
            request.Headers.Add(ReauthenticationController.StepUpTokenHeader, stepUpToken);
        }

        return await (client ?? _client).SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static Uri UserWithinOrganisationUrl(int userId, int organisationId) =>
        new($"{UsersUrl}/{userId}/organisations/{organisationId}", UriKind.Relative);

    private static Uri UserWithinOrganisationAdminViewUrl(int userId, int organisationId) =>
        new($"{UsersUrl}/{userId}/organisations/{organisationId}/admin-view", UriKind.Relative);

    private static Uri AppendQueryParams(string url, GetUsersQueryDto query)
    {
        var queryParams = new List<string>();

        if (query.OrganisationId.HasValue)
            queryParams.Add($"organisationId={query.OrganisationId.Value}");

        queryParams.Add($"page={query.Page}");
        queryParams.Add($"pageSize={query.PageSize}");
        queryParams.Add($"sortBy={Uri.EscapeDataString(query.SortBy.ToString())}");
        queryParams.Add($"sortDirection={Uri.EscapeDataString(query.SortDirection.ToString())}");

        foreach (var status in query.Status)
            queryParams.Add($"status={Uri.EscapeDataString(status.ToString())}");

        foreach (var role in query.Role)
            queryParams.Add($"role={Uri.EscapeDataString(role.ToString())}");

        if (!string.IsNullOrWhiteSpace(query.Email))
            queryParams.Add($"email={Uri.EscapeDataString(query.Email)}");

        if (query.LastActiveFrom.HasValue)
            queryParams.Add(
                $"lastActiveFrom={Uri.EscapeDataString(query.LastActiveFrom.Value.ToString("O"))}"
            );

        if (query.LastActiveTo.HasValue)
            queryParams.Add(
                $"lastActiveTo={Uri.EscapeDataString(query.LastActiveTo.Value.ToString("O"))}"
            );

        if (queryParams.Count == 0)
            return new Uri(url, UriKind.Relative);

        var separator = url.Contains('?', StringComparison.Ordinal) ? '&' : '?';

        var output = $"{url}{separator}{string.Join("&", queryParams)}";

        return new Uri(output, UriKind.RelativeOrAbsolute);
    }

    private async Task<HttpResponseMessage> SendUpdateUserEmailRequest(
        int userId = 1,
        Func<UpdateUserEmailCommand, UpdateUserEmailCommand>? overrides = null
    )
    {
        var defaultCommand = new UpdateUserEmailCommand() { Value = "example.user@email.com" };
        var command = overrides is not null ? overrides(defaultCommand) : defaultCommand;
        var url = new Uri($"{UsersUrl}/{userId}/email", UriKind.Relative);
        return await _client.PatchAsJsonAsync(url, command, TestContext.Current.CancellationToken);
    }

    private void MockUpdateUserEmailMethod(Result<UpdateUserEmailError> result)
    {
        _mockUserService
            .UpdateUserEmail(
                Arg.Any<int>(),
                Arg.Any<UpdateUserEmailCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(result);
    }

    private async Task<HttpResponseMessage> SendCancelPendingEmailChangeRequest(int userId = 1)
    {
        var url = new Uri($"{UsersUrl}/{userId}/email/pending", UriKind.Relative);
        return await _client.DeleteAsync(url, TestContext.Current.CancellationToken);
    }

    private void MockCancelPendingEmailChange(Result<CancelPendingEmailChangeError> result)
    {
        _mockUserService
            .CancelPendingEmailChange(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(result);
    }

    private static GetUsersQueryDto CreateQuery() =>
        new()
        {
            OrganisationId = 1,
            Page = 1,
            PageSize = 20,
        };

    private static PaginatedResponseDto<UserListItemDto> CreatePaginatedResponse() =>
        new()
        {
            Items =
            [
                new UserListItemDto
                {
                    UserId = 1,
                    RegistrationRequestId = null,
                    EmailAddress = "user@example.com",
                    Role = UserRole.Standard,
                    Status = UserOrgStatus.Active,
                    LastActive = null,
                    Actions = [],
                },
            ],
            TotalCount = 1,
            Page = 1,
            PageSize = 20,
        };

    private static void ShouldBeEquivalentTo(
        PaginatedResponseDto<UserListItemDto> expected,
        PaginatedResponseDto<UserListItemDto> actual
    )
    {
        actual.TotalCount.ShouldBe(expected.TotalCount);
        actual.Page.ShouldBe(expected.Page);
        actual.PageSize.ShouldBe(expected.PageSize);
        actual.Items.Count.ShouldBe(expected.Items.Count);
        foreach (var (expectedItem, actualItem) in expected.Items.Zip(actual.Items))
        {
            actualItem.UserId.ShouldBe(expectedItem.UserId);
            actualItem.EmailAddress.ShouldBe(expectedItem.EmailAddress);
            actualItem.Role.ShouldBe(expectedItem.Role);
            actualItem.Status.ShouldBe(expectedItem.Status);
            actualItem.LastActive.ShouldBe(expectedItem.LastActive);
            actualItem.Actions.ShouldBe(expectedItem.Actions);
        }
    }

    private sealed class GetUsersQueryDtoFaker : Faker<GetUsersQueryDto>
    {
        public GetUsersQueryDtoFaker()
        {
            RuleFor(x => x.OrganisationId, f => f.Random.Bool(0.7f) ? f.Random.Int(1, 1000) : null);

            RuleFor(x => x.Page, f => f.Random.Int(1, 10));

            RuleFor(x => x.PageSize, f => f.Random.Int(1, 100));

            RuleFor(
                x => x.Status,
                f => f.Make(f.Random.Int(0, 3), () => f.PickRandom<UserOrgStatus>())
            );

            RuleFor(x => x.Role, f => f.Make(f.Random.Int(0, 3), () => f.PickRandom<UserRole>()));

            RuleFor(x => x.Email, f => f.Random.Bool(0.7f) ? f.Internet.Email() : null);

            RuleFor(
                x => x.LastActiveFrom,
                f =>
                    f.Random.Bool(0.5f)
                        ? new DateTimeOffset(
                            DateTime.SpecifyKind(f.Date.Past(), DateTimeKind.Utc),
                            TimeSpan.Zero
                        )
                        : null
            );

            RuleFor(
                x => x.LastActiveTo,
                (f, query) =>
                {
                    if (query.LastActiveFrom is null)
                    {
                        return f.Random.Bool(0.5f)
                            ? new DateTimeOffset(
                                DateTime.SpecifyKind(f.Date.Past(), DateTimeKind.Utc),
                                TimeSpan.Zero
                            )
                            : null;
                    }

                    return new DateTimeOffset(
                        f.Date.Between(query.LastActiveFrom.Value.DateTime, DateTime.UtcNow),
                        TimeSpan.Zero
                    );
                }
            );

            RuleFor(x => x.SortBy, f => f.PickRandom<GetUsersQuerySortValue>());
            RuleFor(x => x.SortDirection, f => f.PickRandom<SortDirection>());
        }
    }

    /// <summary>
    /// Generates fake <see cref="CurrentUserInformationDto"/> instances for testing.
    /// </summary>
    private sealed class CurrentUserInformationDtoFaker : Faker<CurrentUserInformationDto>
    {
        private static readonly MfaMethod?[] _mfaMethods =
        [
            MfaMethod.Sms,
            MfaMethod.AuthenticatorApp,
            null,
        ];

        public CurrentUserInformationDtoFaker()
            : this(new UserInformationDtoFaker()) { }

        public CurrentUserInformationDtoFaker(Faker<UserInformationDto> userInformationDtoFaker)
        {
            ArgumentNullException.ThrowIfNull(userInformationDtoFaker);

            // Copy the base user information through the copy constructor; the
            // current-user-only members are placeholders here and are set by the rules below.
            CustomInstantiator(_ => new CurrentUserInformationDto(
                mfaMethod: null,
                backupMfaMethod: null,
                mfaPhoneNumber: string.Empty,
                hasMultipleOrganisations: false,
                userInformationDto: userInformationDtoFaker.Generate()
            ));

            RuleFor(x => x.HasMultipleOrganisations, f => f.Random.Bool());

            RuleFor(x => x.MfaMethod, f => f.PickRandom(_mfaMethods));
            RuleFor(
                x => x.BackupMfaMethod,
                f => f.Random.Bool() ? f.PickRandom(_mfaMethods) : null
            );

            // Rules run in order, so MfaMethod is already set here.
            RuleFor(
                x => x.MfaPhoneNumber,
                (f, x) =>
                    x.MfaMethod == MfaMethod.Sms
                        ? $"*******{f.Random.ReplaceNumbers("####")}"
                        : string.Empty
            );
        }
    }

    private sealed class UserInformationAdminViewDtoFaker : Faker<UserInformationAdminViewDto>
    {
        private static readonly MfaMethod?[] _mfaMethods =
        [
            MfaMethod.Sms,
            MfaMethod.AuthenticatorApp,
            null,
        ];

        public UserInformationAdminViewDtoFaker()
        {
            // Copy the base user information through the copy constructor; the admin-view
            // members are placeholders here and are set by the rules below.
            CustomInstantiator(_ => new UserInformationAdminViewDto(
                mfaMethod: null,
                backupMfaMethod: null,
                mfaPhoneNumber: string.Empty,
                hasMultipleOrganisations: false,
                userInformationDto: new UserInformationDtoFaker().Generate()
            ));

            RuleFor(x => x.HasMultipleOrganisations, f => f.Random.Bool());

            RuleFor(x => x.MfaMethod, f => f.PickRandom(_mfaMethods));
            RuleFor(
                x => x.BackupMfaMethod,
                f => f.Random.Bool() ? f.PickRandom(_mfaMethods) : null
            );

            // Rules run in order, so MfaMethod is already set here.
            RuleFor(
                x => x.MfaPhoneNumber,
                (f, x) =>
                    x.MfaMethod == MfaMethod.Sms
                        ? $"*******{f.Random.ReplaceNumbers("####")}"
                        : string.Empty
            );
        }
    }

    private sealed class UserInformationDtoFaker : Faker<UserInformationDto>
    {
        public UserInformationDtoFaker()
        {
            StrictMode(true);
            RuleFor(x => x.UserId, f => f.Random.Int(1, 1000));
            RuleFor(x => x.FullName, f => f.Name.FullName());
            RuleFor(x => x.WorkTelephone, f => new TelephoneNumberFaker().Generate());
            RuleFor(x => x.WorkEmail, f => f.Internet.Email());
            RuleFor(x => x.OrganisationMembershipId, f => f.Random.Int(1, 1000));
            RuleFor(x => x.OrganisationId, f => f.Random.Int(1, 1000));
            RuleFor(x => x.OrganisationName, f => f.Company.CompanyName());
            RuleFor(x => x.UserRole, f => f.PickRandom<UserRole>());
            RuleFor(x => x.OrganisationType, f => f.PickRandom<OrganisationType>());
            RuleFor(x => x.AllowedPharmaceuticalEntity, f => f.PickRandom<PharmaceuticalEntity>());
            RuleFor(
                x => x.Status,
                f =>
                    f.PickRandom(
                        UserOrgStatus.AwaitingSetup,
                        UserOrgStatus.Active,
                        UserOrgStatus.Inactive,
                        UserOrgStatus.Deactivated,
                        UserOrgStatus.Removed
                    )
            );
            RuleFor(
                x => x.PendingWorkEmail,
                f =>
                    f.Random.Bool()
                        ? new PendingWorkEmailChangeDto()
                        {
                            Value = f.Internet.Email(),
                            VerifiedByEmail = f.Random.Bool(),
                        }
                        : null
            );
            RuleFor(
                x => x.Actions,
                f =>
                    f.Make(f.Random.Int(0, 3), () => f.PickRandom<UserMembershipAction>())
                        .Distinct()
                        .ToList()
            );
        }
    }

    private sealed class UserDetailsDtoFaker : Faker<UserDetailsDto>
    {
        public UserDetailsDtoFaker()
        {
            RuleFor(x => x.UserType, f => f.PickRandom<UserType>());
            RuleFor(x => x.Title, f => f.PickRandom("Mr", "Mrs", "Ms", "Miss", "Dr", null));
            RuleFor(x => x.FullName, f => f.Name.FullName());
            RuleFor(x => x.JobTitle, f => f.Random.Bool() ? f.Name.JobTitle() : null);
            RuleFor(
                x => x.WorkPhone,
                f => f.Random.Bool() ? new TelephoneNumberFaker().Generate() : null
            );
            RuleFor(x => x.WorkEmail, f => f.Internet.Email());
        }
    }
}
