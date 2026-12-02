using System.Diagnostics;
using Amazon.CognitoIdentityProvider.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Hosting;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Application.Users;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using InitiateAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.InternalServices.Identity.InitiateAuthenticationError
>;
using ResendSetupTokenResult = UKPS.Api.Application.Common.Result<
    System.Guid,
    UKPS.Api.Application.Authentication.Errors.ResendSetupTokenError
>;
using SetupSmsMfaResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.SmsMultiFactorAuthenticationSetupDto,
    UKPS.Api.Application.Authentication.Errors.SetupSmsMfaError
>;
using SetupTokenValidationResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.Authentication.Errors.SetupTokenValidationError>;
using SetupUserResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.MultiFactorAuthenticationSetupDto,
    UKPS.Api.Application.Authentication.Errors.UserSetupError
>;
using VerifyMultiFactorAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.Authentication.Errors.VerifyMultiFactorAuthenticationError
>;
using VerifySmsMultiFactorAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.Authentication.Errors.VerifyMultiFactorAuthenticationError
>;

namespace UKPS.Api.Application.Authentication;

internal partial class IdentityAdministrationService : IIdentityAdministrationService
{
    private readonly AppDbContext _appDbContext;
    private readonly IIdentityService _identityService;
    private readonly IOptions<UserOnboardingOptions> _options;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ISetupLinkCreator _setupLinkCreator;
    private readonly IEmailService _emailService;
    private readonly ICurrentUserInfoService _currentUserInfoService;
    private readonly EmailOptions _configuration;
    private readonly ILogger<IdentityAdministrationService> _logger;

    public IdentityAdministrationService(
        AppDbContext appDbContext,
        IIdentityService identityService,
        IOptions<UserOnboardingOptions> options,
        IDateTimeProvider dateTimeProvider,
        ISetupLinkCreator setupLinkCreator,
        IEmailService emailService,
        ICurrentUserInfoService currentUserInfoService,
        IOptions<EmailOptions> configuration,
        ILogger<IdentityAdministrationService> logger
    )
    {
        _logger = logger;
        _appDbContext = appDbContext;
        _identityService = identityService;
        _options = options;
        _dateTimeProvider = dateTimeProvider;
        _setupLinkCreator = setupLinkCreator;
        _emailService = emailService;
        _currentUserInfoService = currentUserInfoService;
        _configuration = configuration.Value;
    }

    public async Task<SetupUserResult> SetupUser(
        SetupUserCommand command,
        CancellationToken cancellationToken
    )
    {
        UserOnboardingRecord? userRecord = await GetUserOnboardingRecordForVerificationAsync(
            command.SetupToken,
            cancellationToken
        );

        if (userRecord is null)
        {
            return SetupUserResult.Err(new UserSetupError.DoesNotExist());
        }

        DateTime now = _dateTimeProvider.GetUtcNow();
        TimeSpan timeSpan = TimeSpan.FromSeconds(_options.Value.SetupTokenExpiryTimeSeconds);
        SetupTokenState? state = userRecord.GetCurrentState(now, timeSpan);

        if (state != SetupTokenState.Valid)
        {
            return state switch
            {
                SetupTokenState.Consumed => SetupUserResult.Err(new UserSetupError.Consumed()),
                SetupTokenState.Expired => SetupUserResult.Err(new UserSetupError.Expired()),
                _ => throw new UnreachableException(
                    $"Unexpected setup token state '{state}' encountered when validating setup token."
                ),
            };
        }

        bool claimed = await TryClaimSetupTokenAsync(
            command.SetupToken,
            now - timeSpan,
            cancellationToken
        );

        if (!claimed)
        {
            return SetupUserResult.Err(new UserSetupError.Consumed());
        }

        UserSetupError? passwordError = await UpdatePasswordForClaimedTokenAsync(
            command.SetupToken,
            userRecord.ResultingUserId,
            userRecord.ResultingUser!.CognitoUsername,
            command.NewPassword,
            cancellationToken
        );

        if (passwordError is not null)
        {
            return SetupUserResult.Err(passwordError);
        }

        await MarkSetupTokenConsumedAsync(command.SetupToken, userRecord.ResultingUserId, now);

        return await InitiateAuthenticationAndGetOtp(
            userRecord.ResultingUser.CognitoUsername,
            userRecord.ResultingUser.WorkEmail,
            command.NewPassword,
            cancellationToken
        );
    }

    // Releases the token claim if the password could not be set, so the user can retry.
    private async Task<UserSetupError?> UpdatePasswordForClaimedTokenAsync(
        Guid setupToken,
        int resultingUserId,
        CognitoUsername cognitoUsername,
        string newPassword,
        CancellationToken cancellationToken
    )
    {
        Result<UpdatePasswordError> updatePasswordResult;
        try
        {
            updatePasswordResult = await _identityService.UpdatePassword(
                cognitoUsername,
                newPassword,
                cancellationToken
            );
        }
        catch (Exception ex)
        {
            LogPasswordSetupFailed(ex, resultingUserId);
            await ReleaseSetupTokenClaimAsync(setupToken);
            throw;
        }

        if (!updatePasswordResult.IsErr)
        {
            return null;
        }

        await ReleaseSetupTokenClaimAsync(setupToken);
        return updatePasswordResult.Error.Match(
            invalidPassword: _ => new UserSetupError.InvalidPassword()
        );
    }

    private async Task<bool> TryClaimSetupTokenAsync(
        Guid setupToken,
        DateTime earliestValidCreatedAt,
        CancellationToken cancellationToken
    )
    {
        int claimedCount = await _appDbContext
            .UserOnboardingRecords.Where(x =>
                x.SetupToken == setupToken
                && x.ConsumedAt == null
                && x.ConsumptionState == UserOnboardingRecord.SetupTokenConsumptionState.Unused
                && x.CreatedAt >= earliestValidCreatedAt
            )
            .ExecuteUpdateAsync(
                x =>
                    x.SetProperty(
                        r => r.ConsumptionState,
                        UserOnboardingRecord.SetupTokenConsumptionState.InProgress
                    ),
                cancellationToken
            );

        return claimedCount == 1;
    }

    private async Task ReleaseSetupTokenClaimAsync(Guid setupToken)
    {
        await _appDbContext
            .UserOnboardingRecords.Where(x =>
                x.SetupToken == setupToken
                && x.ConsumptionState == UserOnboardingRecord.SetupTokenConsumptionState.InProgress
            )
            .ExecuteUpdateAsync(
                x =>
                    x.SetProperty(
                        r => r.ConsumptionState,
                        UserOnboardingRecord.SetupTokenConsumptionState.Unused
                    ),
                CancellationToken.None
            );
    }

    private async Task MarkSetupTokenConsumedAsync(
        Guid setupToken,
        int resultingUserId,
        DateTime consumedAt
    )
    {
        int updatedCount = await _appDbContext
            .UserOnboardingRecords.Where(x =>
                x.SetupToken == setupToken
                && x.ConsumptionState == UserOnboardingRecord.SetupTokenConsumptionState.InProgress
            )
            .ExecuteUpdateAsync(
                x =>
                    x.SetProperty(
                            r => r.ConsumptionState,
                            UserOnboardingRecord.SetupTokenConsumptionState.Consumed
                        )
                        .SetProperty(r => r.ConsumedAt, consumedAt),
                CancellationToken.None
            );

        // The claim guarantees the record is InProgress until this point. If it is not, the
        // record was changed underneath us and the token may still be usable, so fail loudly.
        if (updatedCount != 1)
        {
            throw new InvalidOperationException(
                $"Setup token claim for user {resultingUserId} was lost before it could be marked as consumed."
            );
        }
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Password setup failed for user {ResultingUserId}; releasing setup token claim."
    )]
    private partial void LogPasswordSetupFailed(Exception exception, int resultingUserId);

    public async Task<VerifyMultiFactorAuthenticationUpdateResult> VerifyMultiFactorAuthenticationUpdate(
        string accessToken,
        VerifyMultiFactorAuthenticationUpdateCommand command,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await _identityService.VerifySoftwareTokenWithAccessToken(
                accessToken,
                command.Code,
                cancellationToken
            );
            return VerifyMultiFactorAuthenticationUpdateResult.Ok();
        }
        catch (EnableSoftwareTokenMFAException)
        {
            return VerifyMultiFactorAuthenticationUpdateResult.Err(
                new VerifyMultiFactorAuthenticationUpdateError.InvalidCode()
            );
        }
        catch (CodeMismatchException)
        {
            return VerifyMultiFactorAuthenticationUpdateResult.Err(
                new VerifyMultiFactorAuthenticationUpdateError.InvalidCode()
            );
        }
    }

    public async Task<VerifyMultiFactorAuthenticationResult> VerifyMultiFactorAuthentication(
        VerifyMultiFactorAuthenticationCommand command,
        CancellationToken cancellationToken
    )
    {
        UserOnboardingRecord? userRecord = await GetUserOnboardingRecordForVerificationAsync(
            command.SetupToken,
            cancellationToken
        );

        if (userRecord is null)
        {
            return VerifyMultiFactorAuthenticationResult.Err(
                new VerifyMultiFactorAuthenticationError.DoesNotExist()
            );
        }

        try
        {
            AuthenticationCredentialsDto credentials =
                await _identityService.VerifySoftwareTokenWithSession(
                    userRecord.ResultingUser!.CognitoUsername,
                    command.AuthenticationSession,
                    command.Code,
                    cancellationToken
                );
            await _identityService.MarkEmailAsVerified(
                userRecord.ResultingUser.CognitoUsername,
                cancellationToken
            );
            userRecord.ResultingUser.FinaliseSetup();
            userRecord.ResultingUser.RecordSignIn(_dateTimeProvider.GetUtcNow());
            await _appDbContext.SaveChangesAsync(cancellationToken);
            return VerifyMultiFactorAuthenticationResult.Ok(credentials);
        }
        catch (EnableSoftwareTokenMFAException)
        {
            return VerifyMultiFactorAuthenticationResult.Err(
                new VerifyMultiFactorAuthenticationError.InvalidCode()
            );
        }
        catch (CodeMismatchException)
        {
            return VerifyMultiFactorAuthenticationResult.Err(
                new VerifyMultiFactorAuthenticationError.InvalidCode()
            );
        }
    }

    private async Task<SetupUserResult> InitiateAuthenticationAndGetOtp(
        CognitoUsername userIdentityId,
        string userEmail,
        string newPassword,
        CancellationToken cancellationToken
    )
    {
        InitiateAuthenticationResult initiateAuthenticationResult =
            await _identityService.InitiateAuthentication(
                userIdentityId,
                newPassword,
                cancellationToken
            );

        return await initiateAuthenticationResult.Match(
            _ => throw new InvalidOperationException(),
            err =>
                err.Match(
                    unauthorised: () =>
                        Task.FromResult(SetupUserResult.Err(new UserSetupError.Unauthorised())),
                    () =>
                        throw new InvalidOperationException(
                            "Invalid operation occurred as a verification required error occurred on a newly setup user."
                        ),
                    challenge: c => HandleChallenge(userEmail, c, cancellationToken),
                    pendingEmailExpired: () =>
                        throw new InvalidOperationException(
                            "Invalid operation occurred as a pending email expired error occurred on a newly setup user."
                        )
                )
        );
    }

    private async Task<SetupUserResult> HandleChallenge(
        string userEmail,
        InitiateAuthenticationError.Challenge challenge,
        CancellationToken cancellationToken
    )
    {
        if (challenge.ChallengeType != UkpsChallengeType.MultiFactorAuthenticationSetupRequired)
        {
            throw new InvalidOperationException(
                $"Unexpected challenge [{challenge.ChallengeType}]."
            );
        }

        var result = await _identityService.AssociateSoftwareToken(
            new SessionIdentifier.AuthenticationSession(challenge.AuthenticationSession),
            cancellationToken
        );

        return SetupUserResult.Ok(
            new MultiFactorAuthenticationSetupDto()
            {
                OtpAuthUri = new OptAuthUri(userEmail, result.Secret).ToUri(),
                AuthenticationSession = result.AuthenticationSession,
            }
        );
    }

    public async Task<SetupTokenValidationResult> Validate(
        Guid setupToken,
        CancellationToken cancellationToken
    )
    {
        UserOnboardingRecord? userRecord =
            await _appDbContext.UserOnboardingRecords.FirstOrDefaultAsync(
                x => x.SetupToken == setupToken,
                cancellationToken: cancellationToken
            );

        TimeSpan timeSpan = TimeSpan.FromSeconds(_options.Value.SetupTokenExpiryTimeSeconds);
        return (userRecord?.GetCurrentState(_dateTimeProvider.GetUtcNow(), timeSpan)) switch
        {
            null => SetupTokenValidationResult.Err(new SetupTokenValidationError.DoesNotExist()),
            SetupTokenState.Expired => SetupTokenValidationResult.Err(
                new SetupTokenValidationError.Expired()
            ),
            SetupTokenState.Consumed => SetupTokenValidationResult.Err(
                new SetupTokenValidationError.Consumed()
            ),
            _ => SetupTokenValidationResult.Ok(),
        };
    }

    public async Task<ResendSetupTokenResult> ResendSetupToken(
        ResendSetupTokenCommand command,
        CancellationToken cancellationToken
    )
    {
        bool hasSetupToken = command.SetupToken is not null;
        bool hasCorrelationId = command.CorrelationId is not null;

        if (hasSetupToken == hasCorrelationId)
        {
            return ResendSetupTokenResult.Err(new ResendSetupTokenError.InvalidTokenCombination());
        }

        IQueryable<UserOnboardingRecord> onboardingRecords =
            _appDbContext.UserOnboardingRecords.Include(x => x.ResultingUser);
        UserOnboardingRecord? userRecord = hasCorrelationId
            ? await onboardingRecords.FirstOrDefaultAsync(
                x => x.CorrelationId == command.CorrelationId,
                cancellationToken
            )
            : await onboardingRecords.FirstOrDefaultAsync(
                x => x.SetupToken == command.SetupToken,
                cancellationToken
            );

        if (userRecord is null)
        {
            return ResendSetupTokenResult.Err(new ResendSetupTokenError.DoesNotExist());
        }

        // A token claimed by an in-flight setup request must not be replaced, otherwise the
        // user could end up with a password set and a second, still valid, setup link.
        if (
            userRecord.ConsumedAt is not null
            || userRecord.ConsumptionState != UserOnboardingRecord.SetupTokenConsumptionState.Unused
        )
        {
            return ResendSetupTokenResult.Err(new ResendSetupTokenError.Consumed());
        }

        if (userRecord.ResendCount >= _configuration.MaxResendSignUpLinkAttempts)
        {
            return ResendSetupTokenResult.Err(new ResendSetupTokenError.TooManyAttempts());
        }

        User user = userRecord.ResultingUser!;
        UserOnboardingRecord? newRecord = await ReplaceUnusedOnboardingRecord(
            userRecord,
            cancellationToken
        );

        if (newRecord is null)
        {
            return ResendSetupTokenResult.Err(new ResendSetupTokenError.Consumed());
        }

        await SendSetupLinkEmail(user, newRecord.SetupToken, cancellationToken);

        return ResendSetupTokenResult.Ok(
            newRecord.CorrelationId
                ?? throw new UnreachableException(
                    "ReplaceUnusedOnboardingRecord always assigns a CorrelationId to the new record."
                )
        );
    }

    public async Task<InitiateUpdateMultiFactorAuthenticationResult> InitiateUpdateMultiFactorAuthentication(
        string accessToken,
        CancellationToken cancellationToken
    )
    {
        CurrentUser currentUserInfo = _currentUserInfoService.GetCurrentUserInfo();
        AssociateSoftwareTokenResult result = await _identityService.AssociateSoftwareToken(
            new SessionIdentifier.AccessToken(accessToken),
            cancellationToken
        );
        return new MultiFactorAuthenticationUpdateDto()
        {
            OtpAuthUri = new OptAuthUri(currentUserInfo.Email, result.Secret).ToUri(),
        };
    }

    public Task<SendSmsVerificationCodeResult> InitiateUpdateSmsMultiFactorAuthentication(
        string accessToken,
        string phoneNumber,
        CancellationToken cancellationToken
    )
    {
        return _identityService.UpdateUserPhoneNumberWithAccessToken(
            accessToken,
            phoneNumber,
            cancellationToken
        );
    }

    public Task<SendSmsVerificationCodeResult> ResendSmsMultiFactorAuthenticationCode(
        string accessToken,
        CancellationToken cancellationToken
    )
    {
        return _identityService.SendUserPhoneNumberVerificationCode(accessToken, cancellationToken);
    }

    public async Task VerifyUpdateSmsMultiFactorAuthentication(
        string accessToken,
        string code,
        CancellationToken cancellationToken
    )
    {
        await _identityService.VerifyUserPhoneNumber(accessToken, code, cancellationToken);
    }

    // Returns null if the existing record was claimed by a setup request before it could be
    // removed. The delete only matches an Unused record, so it cannot race with a claim.
    private async Task<UserOnboardingRecord?> ReplaceUnusedOnboardingRecord(
        UserOnboardingRecord existingRecord,
        CancellationToken cancellationToken
    )
    {
        var newRecord = new UserOnboardingRecord()
        {
            OnboardingFlow = existingRecord.OnboardingFlow,
            SetupToken = Guid.CreateVersion7(),
            CorrelationId = Guid.CreateVersion7(),
            CreatedByUserId = existingRecord.CreatedByUserId,
            CreatedAt = _dateTimeProvider.GetUtcNow(),
            ResultingUserId = existingRecord.ResultingUserId,
            ResendCount = existingRecord.ResendCount + 1,
        };

        // Disposing the transaction without committing rolls back any changes.
        await using var transaction = await _appDbContext.Database.BeginTransactionAsync(
            cancellationToken
        );

        int deletedCount = await _appDbContext
            .UserOnboardingRecords.Where(x =>
                x.SetupToken == existingRecord.SetupToken
                && x.ConsumedAt == null
                && x.ConsumptionState == UserOnboardingRecord.SetupTokenConsumptionState.Unused
            )
            .ExecuteDeleteAsync(cancellationToken);

        if (deletedCount != 1)
        {
            return null;
        }

        // The existing record is already deleted, so stop tracking it.
        _appDbContext.Entry(existingRecord).State = EntityState.Detached;
        _appDbContext.UserOnboardingRecords.Add(newRecord);
        await _appDbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return newRecord;
    }

    private async Task SendSetupLinkEmail(
        User user,
        Guid setupToken,
        CancellationToken cancellationToken
    )
    {
        OnboardingFlow onboardingFlow =
            user.OnboardingRecord?.OnboardingFlow
            ?? throw new InvalidOperationException(
                "User's onboarding record was not set as expected."
            );
        Uri link = _setupLinkCreator.GetSetupLink(setupToken);
        IEmail email = onboardingFlow switch
        {
            OnboardingFlow.Invite => new UserSignUpRequestEmail() { Link = link },
            OnboardingFlow.SelfSignUp => new UserMembershipRequestApprovedNotificationEmail()
            {
                Link = link,
            },
            _ => throw new UnreachableException(
                $"Unexpected onboarding flow [{user.OnboardingRecord.OnboardingFlow}] encountered when sending setup link email."
            ),
        };
        await _emailService.SendEmail(
            new SendEmailCommand()
            {
                PersonIdentifier = user.CognitoUsername,
                RecipientAddress = user.WorkEmail,
                Email = email,
            },
            cancellationToken
        );
    }

    public async Task<SetupSmsMfaResult> SetupSmsMfa(
        SetupSmsMfaCommand command,
        CancellationToken cancellationToken
    )
    {
        UserOnboardingRecord? userRecord = await GetUserOnboardingRecordAsync(
            command.SetupToken,
            cancellationToken
        );

        if (userRecord is null)
        {
            return SetupSmsMfaResult.Err(new SetupSmsMfaError.DoesNotExist());
        }

        DateTime now = _dateTimeProvider.GetUtcNow();

        if (!IsWithinSetupWindow(userRecord, now))
        {
            return SetupSmsMfaResult.Err(new SetupSmsMfaError.Expired());
        }

        CognitoUsername cognitoUsername = userRecord.ResultingUser!.CognitoUsername;

        if (!PhoneNumberValidator.IsValidSmsNumber(command.PhoneNumber, out string? e164Number))
        {
            return SetupSmsMfaResult.Err(new SetupSmsMfaError.InvalidPhoneNumber());
        }

        SetupSmsMfaResult? attemptError = await ValidateAndRecordSmsSetupAttemptAsync(
            userRecord,
            now,
            cancellationToken
        );
        if (attemptError is not null)
        {
            return attemptError.Value;
        }

        return await EnableSmsMfaAndRestartAsync(
            cognitoUsername,
            e164Number!,
            command.Password,
            cancellationToken
        );
    }

    public async Task<VerifySmsMultiFactorAuthenticationResult> VerifySmsMultiFactorAuthentication(
        VerifySmsMultiFactorAuthenticationCommand command,
        CancellationToken cancellationToken
    )
    {
        UserOnboardingRecord? userRecord = await GetUserOnboardingRecordForVerificationAsync(
            command.SetupToken,
            cancellationToken
        );

        if (userRecord is null || userRecord.ResultingUser is null)
        {
            return VerifySmsMultiFactorAuthenticationResult.Err(
                new VerifyMultiFactorAuthenticationError.DoesNotExist()
            );
        }

        if (userRecord.ResultingUser.IsSetupComplete)
        {
            return VerifySmsMultiFactorAuthenticationResult.Err(
                new VerifyMultiFactorAuthenticationError.AlreadyCompleted()
            );
        }

        if (!IsWithinSetupWindow(userRecord, _dateTimeProvider.GetUtcNow()))
        {
            return VerifySmsMultiFactorAuthenticationResult.Err(
                new VerifyMultiFactorAuthenticationError.Expired()
            );
        }

        CognitoUsername cognitoUsername = userRecord.ResultingUser.CognitoUsername;

        return await VerifySmsCodeAndFinaliseAsync(
            userRecord,
            cognitoUsername,
            command,
            cancellationToken
        );
    }

#pragma warning disable CA1031
    private async Task<SetupSmsMfaResult> EnableSmsMfaAndRestartAsync(
        CognitoUsername cognitoUsername,
        string e164Number,
        string password,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await _identityService.SetUserPhoneNumber(
                cognitoUsername,
                e164Number,
                cancellationToken
            );
            await _identityService.SetUserMfaPreference(
                cognitoUsername,
                smsEnabled: true,
                smsPreferred: true,
                cancellationToken,
                softwareTokenEnabled: false
            );

            SetupSmsMfaResult restartResult = await RestartAuthenticationForSmsMfaAsync(
                cognitoUsername,
                password,
                cancellationToken
            );

            if (restartResult.IsErr)
            {
                await RevertSmsMfaPreferenceAsync(cognitoUsername);
            }

            return restartResult;
        }
        catch
        {
            await RevertSmsMfaPreferenceAsync(cognitoUsername);
            throw;
        }
    }

    private async Task RevertSmsMfaPreferenceAsync(CognitoUsername cognitoUsername)
    {
        try
        {
            await _identityService.SetUserMfaPreference(
                cognitoUsername,
                smsEnabled: false,
                smsPreferred: false,
                CancellationToken.None,
                softwareTokenEnabled: false
            );
        }
        catch (Exception)
        {
            GC.KeepAlive(null);
        }
    }
#pragma warning restore CA1031

    private async Task<SetupSmsMfaResult> RestartAuthenticationForSmsMfaAsync(
        CognitoUsername cognitoUsername,
        string password,
        CancellationToken cancellationToken
    )
    {
        InitiateAuthenticationResult restartResult = await _identityService.InitiateAuthentication(
            cognitoUsername,
            password,
            cancellationToken
        );

        return restartResult.Match(
            _ => SetupSmsMfaResult.Err(new SetupSmsMfaError.Unauthorised()),
            err =>
                err.Match(
                    unauthorised: () => SetupSmsMfaResult.Err(new SetupSmsMfaError.Unauthorised()),
                    verificationRequired: () =>
                        throw new InvalidOperationException(
                            "Invalid operation occurred as a verification required error occurred on a newly setup user."
                        ),
                    challenge: challenge =>
                        challenge.ChallengeType
                        == UkpsChallengeType.SmsMultiFactorAuthenticationRequired
                            ? SetupSmsMfaResult.Ok(
                                new SmsMultiFactorAuthenticationSetupDto
                                {
                                    AuthenticationSession = challenge.AuthenticationSession,
                                }
                            )
                            : SetupSmsMfaResult.Err(new SetupSmsMfaError.Unauthorised()),
                    pendingEmailExpired: () =>
                        throw new InvalidOperationException(
                            "Invalid operation occurred as a pending email expired error occurred on a newly setup user."
                        )
                )
        );
    }

    private bool IsWithinSetupWindow(UserOnboardingRecord record, DateTime now)
    {
        TimeSpan window = TimeSpan.FromSeconds(_options.Value.SetupTokenExpiryTimeSeconds);
        return record.CreatedAt.Add(window) >= now;
    }

    private async Task<UserOnboardingRecord?> GetUserOnboardingRecordAsync(
        Guid setupToken,
        CancellationToken cancellationToken
    )
    {
        return await _appDbContext
            .UserOnboardingRecords.Include(x => x.ResultingUser)
            .FirstOrDefaultAsync(
                x => x.SetupToken == setupToken,
                cancellationToken: cancellationToken
            );
    }

    private async Task<UserOnboardingRecord?> GetUserOnboardingRecordForVerificationAsync(
        Guid setupToken,
        CancellationToken cancellationToken
    )
    {
        return await _appDbContext
            .UserOnboardingRecords.Include(x => x.ResultingUser)
                .ThenInclude(x => x!.UserOrgMemberships)!
                    .ThenInclude(x => x.Organisation)
            .FirstOrDefaultAsync(
                x => x.SetupToken == setupToken,
                cancellationToken: cancellationToken
            );
    }

    private async Task<SetupSmsMfaResult?> ValidateAndRecordSmsSetupAttemptAsync(
        UserOnboardingRecord userRecord,
        DateTime now,
        CancellationToken cancellationToken
    )
    {
        if (userRecord.SmsSetupAttemptCount >= _options.Value.MaxSmsSetupAttempts)
        {
            return SetupSmsMfaResult.Err(new SetupSmsMfaError.TooManyAttempts());
        }

        if (
            userRecord.LastSmsSetupAttemptAt is { } lastAttempt
            && lastAttempt.AddSeconds(_options.Value.SmsSetupCooldownSeconds) > now
        )
        {
            return SetupSmsMfaResult.Err(new SetupSmsMfaError.TooSoon());
        }

        userRecord.RecordSmsSetupAttempt(now);
        try
        {
            await _appDbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return SetupSmsMfaResult.Err(new SetupSmsMfaError.ConcurrentRequest());
        }

        return null;
    }

#pragma warning disable CA1031
    private async Task<VerifySmsMultiFactorAuthenticationResult> VerifySmsCodeAndFinaliseAsync(
        UserOnboardingRecord userRecord,
        CognitoUsername cognitoUsername,
        VerifySmsMultiFactorAuthenticationCommand command,
        CancellationToken cancellationToken
    )
    {
        AuthenticationCredentialsDto credentials;
        try
        {
            credentials = await _identityService.RespondToSmsMultiFactorAuthenticationChallenge(
                cognitoUsername,
                command.AuthenticationSession,
                command.Code,
                cancellationToken
            );
        }
        catch (CodeMismatchException)
        {
            return VerifySmsMultiFactorAuthenticationResult.Err(
                new VerifyMultiFactorAuthenticationError.InvalidCode()
            );
        }
        catch (Exception ex) when (ex is NotAuthorizedException or ExpiredCodeException)
        {
            await RevertSmsMfaPreferenceAsync(cognitoUsername);

            return VerifySmsMultiFactorAuthenticationResult.Err(
                new VerifyMultiFactorAuthenticationError.SessionExpired()
            );
        }
        catch (Exception ex)
            when (ex
                    is TooManyRequestsException
                        or LimitExceededException
                        or TooManyFailedAttemptsException
            )
        {
            return VerifySmsMultiFactorAuthenticationResult.Err(
                new VerifyMultiFactorAuthenticationError.RateLimited()
            );
        }

        await _identityService.MarkEmailAsVerified(cognitoUsername, cancellationToken);

        userRecord.ResultingUser!.FinaliseSetup();
        userRecord.ResultingUser.RecordSignIn(_dateTimeProvider.GetUtcNow());
        await _appDbContext.SaveChangesAsync(cancellationToken);

        return VerifySmsMultiFactorAuthenticationResult.Ok(credentials);
    }
#pragma warning restore CA1031
}
