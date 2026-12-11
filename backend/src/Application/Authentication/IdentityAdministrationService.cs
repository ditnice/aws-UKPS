using System.Diagnostics;
using Amazon.CognitoIdentityProvider.Model;
using Amazon.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Application.Authentication.SecurityNotification;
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
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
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
        IDbContextFactory<AppDbContext> dbContextFactory,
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
        _appDbContext = appDbContext;
        _dbContextFactory = dbContextFactory;
        _identityService = identityService;
        _options = options;
        _dateTimeProvider = dateTimeProvider;
        _setupLinkCreator = setupLinkCreator;
        _emailService = emailService;
        _currentUserInfoService = currentUserInfoService;
        _configuration = configuration.Value;
        _logger = logger;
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

        TimeSpan timeSpan = TimeSpan.FromSeconds(_options.Value.SetupTokenExpiryTimeSeconds);
        SetupTokenState? state = userRecord.GetCurrentState(
            _dateTimeProvider.GetUtcNow(),
            timeSpan
        );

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

        DateTime now = _dateTimeProvider.GetUtcNow();
        await PersistConsumedSetupAsync(userRecord, now, cancellationToken);

        return await CompletePasswordSetupAsync(userRecord, command.NewPassword, cancellationToken);
    }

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
            CurrentUser currentUser = _currentUserInfoService.GetCurrentUserInfo();
            await ApplyTotpMfaPreferenceAsync(currentUser.CognitoUsername, cancellationToken);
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

        await SendSecurityNotificationAsync(
            _currentUserInfoService.GetCurrentUserInfo(),
            ChangedUserData.AuthenticatorApp
        );

        await TryAddCurrentUserMfaUpdatedAuditAsync(MfaMethod.AuthenticatorApp);

        return VerifyMultiFactorAuthenticationUpdateResult.Ok();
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
            bool preferenceApplied = await ApplyTotpMfaPreferenceAsync(
                userRecord.ResultingUser.CognitoUsername,
                cancellationToken
            );
            await _identityService.MarkEmailAsVerified(
                userRecord.ResultingUser.CognitoUsername,
                cancellationToken
            );
            userRecord.ResultingUser.FinaliseSetup();
            userRecord.ResultingUser.RecordSignIn(_dateTimeProvider.GetUtcNow());
            if (preferenceApplied)
            {
                _appDbContext.UserAudits.Add(
                    CreateMfaUpdatedAudit(userRecord.ResultingUser.Id, MfaMethod.AuthenticatorApp)
                );
            }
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
                preferredMfaMethod: null,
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

        if (userRecord.ConsumedAt is not null)
        {
            return ResendSetupTokenResult.Err(new ResendSetupTokenError.Consumed());
        }

        if (userRecord.ResendCount >= _configuration.MaxResendSignUpLinkAttempts)
        {
            return ResendSetupTokenResult.Err(new ResendSetupTokenError.TooManyAttempts());
        }

        User user = userRecord.ResultingUser!;
        UserOnboardingRecord newRecord = await ReplaceOnboardingRecord(
            userRecord,
            cancellationToken
        );
        await SendSetupLinkEmail(user, newRecord.SetupToken, cancellationToken);

        return ResendSetupTokenResult.Ok(
            newRecord.CorrelationId
                ?? throw new UnreachableException(
                    "ReplaceOnboardingRecord always assigns a CorrelationId to the new record."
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

        CurrentUser currentUser = _currentUserInfoService.GetCurrentUserInfo();
        await ApplySmsMfaPreferenceAsync(currentUser.CognitoUsername, cancellationToken);

        await SendSecurityNotificationAsync(
            _currentUserInfoService.GetCurrentUserInfo(),
            ChangedUserData.PhoneNumber
        );

        await TryAddCurrentUserMfaUpdatedAuditAsync(MfaMethod.Sms);
    }

    // Update paths audit even if the preference call failed: verification already changed the
    // authenticator or phone in Cognito. Audit failure must not fail the request.
    // Own context so unrelated pending changes on the request's context are never saved with it.
    // CancellationToken.None: once Cognito is updated, a client cancel must not skip the audit.
#pragma warning disable CA1031
    private async Task TryAddCurrentUserMfaUpdatedAuditAsync(MfaMethod method)
    {
        CognitoUsername cognitoUsername = _currentUserInfoService
            .GetCurrentUserInfo()
            .CognitoUsername;
        try
        {
            await using AppDbContext context = await _dbContextFactory.CreateDbContextAsync(
                CancellationToken.None
            );
            int? userId = await context
                .Users.Where(u => u.CognitoUsername == cognitoUsername)
                .Select(u => (int?)u.Id)
                .FirstOrDefaultAsync(CancellationToken.None);

            if (userId is not { } id)
            {
                LogMfaAuditUserNotFound(method, cognitoUsername);
                return;
            }

            context.UserAudits.Add(CreateMfaUpdatedAudit(id, method));
            await context.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            LogMfaAuditFailed(ex, method, cognitoUsername);
        }
    }
#pragma warning restore CA1031

    private UserAudit CreateMfaUpdatedAudit(int userId, MfaMethod method) =>
        new()
        {
            UserId = userId,
            EventType = IamEventType.MfaUpdated,
            UpdatedBy = userId,
            UpdatedAt = _dateTimeProvider.GetUtcNow(),
            NewValue = method.ToString(),
        };

    private async Task<bool> ApplyTotpMfaPreferenceAsync(
        CognitoUsername cognitoUsername,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await _identityService.SetUserMfaPreference(
                cognitoUsername,
                new MfaOptions() { AuthenticatorAppEnabled = true },
                cancellationToken
            );
            return true;
        }
        catch (AmazonServiceException ex)
        {
            LogMfaPreferenceUpdateFailed(ex);
            return false;
        }
        catch (AmazonClientException ex)
        {
            LogMfaPreferenceUpdateFailed(ex);
            return false;
        }
    }

    private async Task<bool> ApplySmsMfaPreferenceAsync(
        CognitoUsername cognitoUsername,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await _identityService.SetUserMfaPreference(
                cognitoUsername,
                new MfaOptions() { SmsEnabled = true },
                cancellationToken
            );
            return true;
        }
        catch (AmazonServiceException ex)
        {
            LogMfaPreferenceUpdateFailed(ex);
            return false;
        }
        catch (AmazonClientException ex)
        {
            LogMfaPreferenceUpdateFailed(ex);
            return false;
        }
    }

    public async Task<ChangePasswordResult> ChangePassword(
        string accessToken,
        ChangePasswordCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        ChangePasswordResult result = await _identityService.ChangePassword(
            accessToken,
            command.CurrentPassword,
            command.NewPassword,
            cancellationToken
        );

        if (result.IsErr)
        {
            return result;
        }

        CurrentUser currentUser = _currentUserInfoService.GetCurrentUserInfo();

        // A password change must end every existing session. Recording the cutoff makes token
        // validation reject access tokens already issued, which Cognito cannot recall, and the
        // global sign-out revokes the refresh tokens so no new access tokens can be issued.
        // The password has already changed, so these steps ignore cancellation: a dropped
        // request must not leave the old sessions alive.
        User user = await _appDbContext.Users.SingleAsync(
            x => x.CognitoUsername == currentUser.CognitoUsername,
            CancellationToken.None
        );
        user.RevokeIssuedTokens(_dateTimeProvider.GetUtcNow());
        await _appDbContext.SaveChangesAsync(CancellationToken.None);

        await _identityService.GlobalSignOut(accessToken, CancellationToken.None);

        await SendSecurityNotificationAsync(currentUser, ChangedUserData.Password);

        return result;
    }

    /// <summary>
    /// Tells the user that a security setting on their account changed. The change has already
    /// been made when this runs, so the email ignores cancellation (a dropped request must not
    /// stop the user hearing about a change they may not have made) and a failure to send is
    /// logged rather than thrown (the caller must still report the change as successful).
    /// </summary>
#pragma warning disable CA1031 // Do not catch general exception types
    private async Task SendSecurityNotificationAsync(
        CurrentUser currentUser,
        ChangedUserData changedValue
    )
    {
        try
        {
            await _emailService.SendEmail(
                new SendEmailCommand()
                {
                    RecipientAddress = currentUser.Email,
                    PersonIdentifier = currentUser.CognitoUsername,
                    Email = new SecurityNotificationEmail() { ChangedValue = changedValue },
                },
                CancellationToken.None
            );
        }
        catch (Exception ex)
        {
            LogSecurityNotificationFailed(ex, changedValue);
        }
    }
#pragma warning restore CA1031

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Failed to send security notification email for changed {ChangedValue}."
    )]
    private partial void LogSecurityNotificationFailed(
        Exception exception,
        ChangedUserData changedValue
    );

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "An error occurred whilst updating the user's MFA preference."
    )]
    private partial void LogMfaPreferenceUpdateFailed(Exception ex);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "No user found for Cognito user {CognitoUsername}; skipped {Method} MFA audit."
    )]
    private partial void LogMfaAuditUserNotFound(MfaMethod method, CognitoUsername cognitoUsername);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Failed to save {Method} MFA audit for Cognito user {CognitoUsername}."
    )]
    private partial void LogMfaAuditFailed(
        Exception ex,
        MfaMethod method,
        CognitoUsername cognitoUsername
    );

    private async Task<UserOnboardingRecord> ReplaceOnboardingRecord(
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

        _appDbContext.UserOnboardingRecords.Remove(existingRecord);
        _appDbContext.UserOnboardingRecords.Add(newRecord);
        await _appDbContext.SaveChangesAsync(cancellationToken);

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
            command,
            cancellationToken
        );

        if (userRecord is null)
        {
            return await RejectUnknownSmsSetupUserAsync(command, cancellationToken);
        }

        CognitoUsername cognitoUsername = userRecord.ResultingUser!.CognitoUsername;

        if (!await IsPasswordValidAsync(cognitoUsername, command.Password, cancellationToken))
        {
            return SetupSmsMfaResult.Err(new SetupSmsMfaError.Unauthorised());
        }

        // Only checked once setup is complete: setup marks the number verified before the code is
        // entered, so earlier a retry would be blocked by its own previous attempt.
        if (userRecord.ResultingUser.IsSetupComplete)
        {
            return await _identityService.IsPhoneNumberVerified(cognitoUsername, cancellationToken)
                ? SetupSmsMfaResult.Err(new SetupSmsMfaError.PhoneNumberAlreadyVerified())
                : SetupSmsMfaResult.Err(new SetupSmsMfaError.AlreadyCompleted());
        }

        DateTime now = _dateTimeProvider.GetUtcNow();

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
        UserOnboardingRecord? userRecord = await GetUserOnboardingRecordForSmsVerificationAsync(
            command,
            cancellationToken
        );

        if (userRecord is null || userRecord.ResultingUser is null)
        {
            if (command is not VerifySmsMultiFactorAuthenticationCommandWithWorkEmail)
            {
                return VerifySmsMultiFactorAuthenticationResult.Err(
                    new VerifyMultiFactorAuthenticationError.DoesNotExist()
                );
            }

            // Same Cognito round trip and result as an invalid session, so work emails can't be
            // enumerated by response or timing.
            await RespondToDummySmsChallengeAsync(command, cancellationToken);
            return VerifySmsMultiFactorAuthenticationResult.Err(
                new VerifyMultiFactorAuthenticationError.SessionExpired()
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
                new MfaOptions() { SmsEnabled = true },
                cancellationToken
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
                new MfaOptions() { SmsEnabled = false },
                CancellationToken.None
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
            preferredMfaMethod: null,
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

    private async Task<bool> IsPasswordValidAsync(
        CognitoUsername cognitoUsername,
        string password,
        CancellationToken cancellationToken
    )
    {
        InitiateAuthenticationResult result = await _identityService.InitiateAuthentication(
            cognitoUsername,
            password,
            preferredMfaMethod: null,
            cancellationToken
        );

        return result.Match(
            _ => true,
            err =>
                err.Match(
                    unauthorised: () => false,
                    verificationRequired: () => true,
                    challenge: _ => true,
                    pendingEmailExpired: () => true
                )
        );
    }

#pragma warning disable CA1031
    private async Task<SetupSmsMfaResult> RejectUnknownSmsSetupUserAsync(
        SetupSmsMfaCommand command,
        CancellationToken cancellationToken
    )
    {
        if (command is not SetupSmsMfaCommandWithWorkEmail)
        {
            return SetupSmsMfaResult.Err(new SetupSmsMfaError.DoesNotExist());
        }

        // Same Cognito round trip and result as a wrong password, so work emails can't be
        // enumerated by response or timing.
        try
        {
            await _identityService.InitiateAuthentication(
                CognitoUsername.GenerateNew(),
                command.Password,
                preferredMfaMethod: null,
                cancellationToken
            );
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Expected: only the round trip matters.
        }

        return SetupSmsMfaResult.Err(new SetupSmsMfaError.Unauthorised());
    }

    private async Task RespondToDummySmsChallengeAsync(
        VerifySmsMultiFactorAuthenticationCommand command,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await _identityService.RespondToSmsMultiFactorAuthenticationChallenge(
                CognitoUsername.GenerateNew(),
                command.AuthenticationSession,
                command.Code,
                cancellationToken
            );
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Expected: only the round trip matters.
        }
    }
#pragma warning restore CA1031

    private bool IsWithinSetupWindow(UserOnboardingRecord record, DateTime now)
    {
        TimeSpan window = TimeSpan.FromSeconds(_options.Value.SetupTokenExpiryTimeSeconds);
        return record.CreatedAt.Add(window) >= now;
    }

    private async Task<UserOnboardingRecord?> GetUserOnboardingRecordAsync(
        SetupSmsMfaCommand command,
        CancellationToken cancellationToken
    )
    {
        if (command is SetupSmsMfaCommandWithSetupToken st)
        {
            return await _appDbContext
                .UserOnboardingRecords.Include(x => x.ResultingUser)
                    .ThenInclude(x => x!.UserOrgMemberships)
                .FirstOrDefaultAsync(
                    x => x.SetupToken == st.SetupToken,
                    cancellationToken: cancellationToken
                );
        }

        if (command is SetupSmsMfaCommandWithWorkEmail we)
        {
            return await _appDbContext
                .UserOnboardingRecords.Include(x => x.ResultingUser)
                    .ThenInclude(x => x!.UserOrgMemberships)
                .FirstOrDefaultAsync(
                    x =>
                        x.ResultingUser != null
                        && x.ResultingUser.NormalisedWorkEmail
                            == EmailDbFunctions.Normalise(we.WorkEmail),
                    cancellationToken: cancellationToken
                );
        }

        throw new InvalidOperationException(
            $"Unsupported {nameof(SetupSmsMfaCommand)} type '{command.GetType().Name}'."
        );
    }

    private async Task<UserOnboardingRecord?> GetUserOnboardingRecordForSmsVerificationAsync(
        VerifySmsMultiFactorAuthenticationCommand command,
        CancellationToken cancellationToken
    )
    {
        if (command is VerifySmsMultiFactorAuthenticationCommandWithSetupToken st)
        {
            return await GetUserOnboardingRecordForVerificationAsync(
                st.SetupToken,
                cancellationToken
            );
        }

        if (command is VerifySmsMultiFactorAuthenticationCommandWithWorkEmail we)
        {
            return await _appDbContext
                .UserOnboardingRecords.Include(x => x.ResultingUser)
                    .ThenInclude(x => x!.UserOrgMemberships)!
                        .ThenInclude(x => x.Organisation)
                .FirstOrDefaultAsync(
                    x =>
                        x.ResultingUser != null
                        && x.ResultingUser.NormalisedWorkEmail
                            == EmailDbFunctions.Normalise(we.WorkEmail),
                    cancellationToken: cancellationToken
                );
        }

        throw new InvalidOperationException(
            $"Unsupported {nameof(VerifySmsMultiFactorAuthenticationCommand)} type '{command.GetType().Name}'."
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

    private async Task PersistConsumedSetupAsync(
        UserOnboardingRecord userRecord,
        DateTime now,
        CancellationToken cancellationToken
    )
    {
        userRecord.MarkAsConsumed(now);
        await _appDbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<SetupUserResult> CompletePasswordSetupAsync(
        UserOnboardingRecord userRecord,
        string newPassword,
        CancellationToken cancellationToken
    )
    {
        Result<UpdatePasswordError> updatePasswordResult = await _identityService.UpdatePassword(
            userRecord.ResultingUser!.CognitoUsername,
            newPassword,
            cancellationToken
        );

        if (updatePasswordResult.IsErr)
        {
            UserSetupError error = updatePasswordResult.Error.Match(
                invalidPassword: _ => new UserSetupError.InvalidPassword()
            );
            return SetupUserResult.Err(error);
        }

        // Redeeming the setup link proves ownership of the email address.
        await _identityService.MarkEmailAsVerified(
            userRecord.ResultingUser.CognitoUsername,
            cancellationToken
        );

        return await InitiateAuthenticationAndGetOtp(
            userRecord.ResultingUser.CognitoUsername,
            userRecord.ResultingUser.WorkEmail,
            newPassword,
            cancellationToken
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

        userRecord.ResultingUser!.FinaliseSetup();
        userRecord.ResultingUser.RecordSignIn(_dateTimeProvider.GetUtcNow());
        // Audit only once Cognito confirms the MFA preference (same rule as onboarding TOTP path).
        // Confirmed here: session only exists if Cognito issued an SMS_MFA challenge
        // (RestartAuthenticationForSmsMfaAsync), which requires SMS MFA enabled.
        _appDbContext.UserAudits.Add(
            CreateMfaUpdatedAudit(userRecord.ResultingUser.Id, MfaMethod.Sms)
        );
        await _appDbContext.SaveChangesAsync(cancellationToken);

        return VerifySmsMultiFactorAuthenticationResult.Ok(credentials);
    }
#pragma warning restore CA1031
}
