using System.Diagnostics;
using System.Net;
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
    UKPS.Api.Application.Authentication.Dtos.UserSetupDto,
    UKPS.Api.Application.Authentication.Errors.UserSetupError
>;
using VerifySmsMultiFactorAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.Authentication.Errors.VerifyMultiFactorAuthenticationError
>;

namespace UKPS.Api.Application.Authentication;

internal partial class IdentityAdministrationService : IIdentityAdministrationService
{
    private readonly AppDbContext _appDbContext;
    private readonly MfaAuditWriter _mfaAuditWriter;
    private readonly PasswordSignInTracker _passwordSignInTracker;
    private readonly IIdentityService _identityService;
    private readonly IOptions<UserOnboardingOptions> _options;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ISetupLinkCreator _setupLinkCreator;
    private readonly IEmailService _emailService;
    private readonly ICurrentUserInfoService _currentUserInfoService;
    private readonly IReauthenticationService _reauthenticationService;
    private readonly EmailOptions _configuration;
    private readonly ILogger<IdentityAdministrationService> _logger;

    public IdentityAdministrationService(
        AppDbContext appDbContext,
        MfaAuditWriter mfaAuditWriter,
        PasswordSignInTracker passwordSignInTracker,
        IIdentityService identityService,
        IOptions<UserOnboardingOptions> options,
        IDateTimeProvider dateTimeProvider,
        ISetupLinkCreator setupLinkCreator,
        IEmailService emailService,
        ICurrentUserInfoService currentUserInfoService,
        IReauthenticationService reauthenticationService,
        IOptions<EmailOptions> configuration,
        ILogger<IdentityAdministrationService> logger
    )
    {
        _appDbContext = appDbContext;
        _mfaAuditWriter = mfaAuditWriter;
        _passwordSignInTracker = passwordSignInTracker;
        _identityService = identityService;
        _options = options;
        _dateTimeProvider = dateTimeProvider;
        _setupLinkCreator = setupLinkCreator;
        _emailService = emailService;
        _currentUserInfoService = currentUserInfoService;
        _reauthenticationService = reauthenticationService;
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

        UserSetupError? passwordError = await SetPasswordAsync(
            command.SetupToken,
            userRecord.ResultingUserId,
            userRecord.ResultingUser!.CognitoUsername,
            command.NewPassword
        );

        if (passwordError is not null)
        {
            return SetupUserResult.Err(passwordError);
        }

        await MarkSetupTokenConsumedAsync(command.SetupToken, userRecord.ResultingUserId, now);
        await TryMarkEmailAsVerifiedAsync(
            userRecord.ResultingUserId,
            userRecord.ResultingUser.CognitoUsername
        );

        return SetupUserResult.Ok(
            new UserSetupDto { WorkEmail = userRecord.ResultingUser.WorkEmail }
        );
    }

    // Only releases the token claim when the password is known not to have been set. Otherwise the
    // setup link could be used again to replace a password that was set. Ignores client cancel, which
    // would leave that unknown and the user stuck with a claimed token.
    private async Task<UserSetupError?> SetPasswordAsync(
        Guid setupToken,
        int resultingUserId,
        CognitoUsername cognitoUsername,
        string newPassword
    )
    {
        Result<UpdatePasswordError> updatePasswordResult;
        try
        {
            updatePasswordResult = await _identityService.UpdatePassword(
                cognitoUsername,
                newPassword,
                CancellationToken.None
            );
        }
        // InternalErrorException and timeouts are excluded: Cognito may have applied the change.
        catch (Exception ex)
            when (ex
                    is InvalidParameterException
                        or NotAuthorizedException
                        or ResourceNotFoundException
                        or TooManyRequestsException
                        or UserNotFoundException
                        or PasswordHistoryPolicyViolationException
            )
        {
            LogPasswordSetupFailed(ex, resultingUserId);
            await ReleaseSetupTokenClaimAsync(setupToken);
            throw;
        }

        if (updatePasswordResult.IsErr)
        {
            await ReleaseSetupTokenClaimAsync(setupToken);
            return updatePasswordResult.Error.Match(
                invalidPassword: _ => new UserSetupError.InvalidPassword()
            );
        }

        await _passwordSignInTracker.TrackPasswordChanged(
            resultingUserId,
            _dateTimeProvider.GetUtcNow()
        );
        return null;
    }

    // Redeeming the setup link proves ownership of the email address. Best effort: the password is
    // already set, and LoginService verifies the email again when it finalises setup.
#pragma warning disable CA1031
    private async Task TryMarkEmailAsVerifiedAsync(
        int resultingUserId,
        CognitoUsername cognitoUsername
    )
    {
        try
        {
            await _identityService.MarkEmailAsVerified(cognitoUsername, CancellationToken.None);
        }
        catch (Exception ex)
        {
            LogMarkEmailAsVerifiedFailed(ex, resultingUserId);
        }
    }
#pragma warning restore CA1031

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

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Failed to mark email as verified during setup for user {ResultingUserId}."
    )]
    private partial void LogMarkEmailAsVerifiedFailed(Exception exception, int resultingUserId);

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

        // Verified: authenticator changed in Cognito, so finish regardless of client cancel, and
        // audit even if the preference call failed.
        CurrentUser currentUser = _currentUserInfoService.GetCurrentUserInfo();
        await ApplyTotpMfaPreferenceAsync(currentUser.CognitoUsername, CancellationToken.None);
        await _mfaAuditWriter.TryAddMfaUpdatedAuditAsync(
            currentUser.CognitoUsername,
            MfaMethod.AuthenticatorApp
        );

        await SendSecurityNotificationAsync(currentUser, ChangedUserData.AuthenticatorApp);

        return VerifyMultiFactorAuthenticationUpdateResult.Ok();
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
        string? stepUpToken,
        CancellationToken cancellationToken
    )
    {
        // Verifying needs a code from the secret returned here, so the token is only needed now.
        ConsumedStepUpToken? consumed = await _reauthenticationService.TryConsumeStepUpToken(
            stepUpToken,
            cancellationToken
        );

        if (consumed is null)
        {
            return InitiateUpdateMultiFactorAuthenticationResult.Err(
                new InitiateMultiFactorAuthenticationUpdateError.ReauthenticationRequired()
            );
        }

        CurrentUser currentUserInfo = _currentUserInfoService.GetCurrentUserInfo();
        AssociateSoftwareTokenResult result;
        try
        {
            result = await _identityService.AssociateSoftwareToken(
                new SessionIdentifier.AccessToken(accessToken),
                cancellationToken
            );
        }
        catch (AmazonServiceException ex)
            when (ex is TooManyRequestsException or LimitExceededException)
        {
            // Throttled, so no secret was created and a retry can succeed. Other rejections (e.g. a
            // revoked access token) won't go away on retry, so they bubble up with the token used.
            LogAuthenticatorSetupRejected(ex);
            // Restore is skipped if the user re-authenticated elsewhere or sessions were revoked.
            return await _reauthenticationService.RestoreStepUpToken(consumed)
                ? InitiateUpdateMultiFactorAuthenticationResult.Err(
                    new InitiateMultiFactorAuthenticationUpdateError.SetupRejected()
                )
                : InitiateUpdateMultiFactorAuthenticationResult.Err(
                    new InitiateMultiFactorAuthenticationUpdateError.ReauthenticationRequired()
                );
        }
        return InitiateUpdateMultiFactorAuthenticationResult.Ok(
            new MultiFactorAuthenticationUpdateDto()
            {
                OtpAuthUri = new OptAuthUri(currentUserInfo.Email, result.Secret).ToUri(),
            }
        );
    }

    public async Task<InitiateSmsMfaUpdateResult> InitiateUpdateSmsMultiFactorAuthentication(
        string accessToken,
        string phoneNumber,
        string? stepUpToken,
        CancellationToken cancellationToken
    )
    {
        // Verifying needs a code sent to the number given here, so the token is only needed now.
        ConsumedStepUpToken? consumed = await _reauthenticationService.TryConsumeStepUpToken(
            stepUpToken,
            cancellationToken
        );

        if (consumed is null)
        {
            return InitiateSmsMfaUpdateResult.Err(
                new InitiateSmsMfaUpdateError.ReauthenticationRequired()
            );
        }

        CurrentUser currentUser = _currentUserInfoService.GetCurrentUserInfo();
        SendSmsVerificationCodeResult sent = await _identityService.InitiateUserPhoneNumberChange(
            currentUser.CognitoUsername,
            phoneNumber,
            cancellationToken
        );

        return await sent.Match(
            () => Task.FromResult(InitiateSmsMfaUpdateResult.Ok()),
            err =>
                err.Match(
                    // Other rejections may follow a staged update or won't succeed on retry, so the
                    // token stays used.
                    codeDeliveryFailed: _ =>
                        Task.FromResult(
                            InitiateSmsMfaUpdateResult.Err(
                                new InitiateSmsMfaUpdateError.CodeDeliveryFailed()
                            )
                        ),
                    // Throttled before Cognito did anything, and the client doesn't retry, so a
                    // later attempt can succeed.
                    tooManyRequests: async _ =>
                        await _reauthenticationService.RestoreStepUpToken(consumed)
                            ? InitiateSmsMfaUpdateResult.Err(
                                new InitiateSmsMfaUpdateError.TooManyRequests()
                            )
                            : InitiateSmsMfaUpdateResult.Err(
                                new InitiateSmsMfaUpdateError.ReauthenticationRequired()
                            )
                )
        );
    }

    public Task<SendSmsVerificationCodeResult> ResendSmsMultiFactorAuthenticationCode(
        string accessToken,
        CancellationToken cancellationToken
    )
    {
        return _identityService.SendUserPhoneNumberVerificationCode(accessToken, cancellationToken);
    }

    public async Task<VerifySmsMfaUpdateResult> VerifyUpdateSmsMultiFactorAuthentication(
        string accessToken,
        string code,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await _identityService.VerifyUserPhoneNumber(accessToken, code, cancellationToken);
        }
        catch (Exception ex) when (ToVerifySmsMfaUpdateError(ex) is { } error)
        {
            return VerifySmsMfaUpdateResult.Err(error);
        }

        // Verified: phone changed in Cognito, so finish regardless of client cancel and always
        // notify. Only audit MFA update if the preference call succeeded.
        CurrentUser currentUser = _currentUserInfoService.GetCurrentUserInfo();
        if (await ApplySmsMfaPreferenceAsync(currentUser.CognitoUsername, CancellationToken.None))
        {
            await _mfaAuditWriter.TryAddMfaUpdatedAuditAsync(
                currentUser.CognitoUsername,
                MfaMethod.Sms
            );
        }

        await SendSecurityNotificationAsync(currentUser, ChangedUserData.PhoneNumber);
        return VerifySmsMfaUpdateResult.Ok();
    }

    private static VerifySmsMfaUpdateError? ToVerifySmsMfaUpdateError(Exception ex) =>
        ex switch
        {
            CodeMismatchException or ExpiredCodeException =>
                new VerifySmsMfaUpdateError.InvalidCode(),
            TooManyRequestsException or LimitExceededException or TooManyFailedAttemptsException =>
                new VerifySmsMfaUpdateError.TooManyRequests(),
            // E.g. no update pending or number already used by another account: nothing changed.
            // Server errors propagate so an outage isn't reported as a wrong code.
            Amazon.CognitoIdentityProvider.AmazonCognitoIdentityProviderException cognitoEx
                when cognitoEx.StatusCode < HttpStatusCode.InternalServerError =>
                new VerifySmsMfaUpdateError.InvalidCode(),
            _ => null,
        };

    private async Task ApplyTotpMfaPreferenceAsync(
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
        }
        catch (AmazonServiceException ex)
        {
            LogMfaPreferenceUpdateFailed(ex);
        }
        catch (AmazonClientException ex)
        {
            LogMfaPreferenceUpdateFailed(ex);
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
        return true;
    }

    public async Task<ChangePasswordResult> ChangePassword(
        string accessToken,
        ChangePasswordCommand command,
        string? stepUpToken,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        ConsumedStepUpToken? consumed = await _reauthenticationService.TryConsumeStepUpToken(
            stepUpToken,
            cancellationToken
        );

        if (consumed is null)
        {
            return ChangePasswordResult.Err(new ChangePasswordError.ReauthenticationRequired());
        }

        ChangePasswordResult result = await _identityService.ChangePassword(
            accessToken,
            command.CurrentPassword,
            command.NewPassword,
            cancellationToken
        );

        if (result.IsErr)
        {
            // Let the user correct either password without re-authenticating.
            if (
                result.Error
                is ChangePasswordError.InvalidPassword
                    or ChangePasswordError.IncorrectCurrentPassword
                    or ChangePasswordError.HistoryPolicyViolation
            )
            {
                await _reauthenticationService.RestoreStepUpToken(consumed);
            }

            return result;
        }

        DateTime passwordChangedAt = _dateTimeProvider.GetUtcNow();
        CurrentUser currentUser = _currentUserInfoService.GetCurrentUserInfo();

        // A password change must end every existing session. Recording the cutoff makes token
        // validation reject access tokens already issued, which Cognito cannot recall, and the
        // global sign-out revokes the refresh tokens so no new access tokens can be issued.
        // The password has already changed, so these steps ignore cancellation: a dropped
        // request must not leave the old sessions alive.
        int userId = await _appDbContext
            .Users.Where(x => x.CognitoUsername == currentUser.CognitoUsername)
            .Select(x => x.Id)
            .SingleAsync(CancellationToken.None);
        // Never throws, so runs first: a later failure must not leave old-password attempts counting.
        await _passwordSignInTracker.TrackPasswordChanged(userId, passwordChangedAt);
        await _appDbContext.RevokeIssuedTokens(
            userId,
            _dateTimeProvider.GetUtcNow(),
            CancellationToken.None
        );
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
            command.WorkEmail,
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
            userRecord.ResultingUser,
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
        UserOnboardingRecord? userRecord = await GetUserOnboardingRecordAsync(
            command.WorkEmail,
            cancellationToken
        );

        if (userRecord is null || userRecord.ResultingUser is null)
        {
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
        User user,
        string e164Number,
        string password,
        CancellationToken cancellationToken
    )
    {
        CognitoUsername cognitoUsername = user.CognitoUsername;
        SetupSmsMfaResult restartResult;
        DateTime passwordCheckedAt;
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

            passwordCheckedAt = _dateTimeProvider.GetUtcNow();
            restartResult = await RestartAuthenticationForSmsMfaAsync(
                cognitoUsername,
                password,
                cancellationToken
            );
        }
        catch
        {
            await RevertSmsMfaPreferenceAsync(cognitoUsername);
            throw;
        }

        if (!restartResult.TryGetSuccessValue(out SmsMultiFactorAuthenticationSetupDto? setup))
        {
            await RevertSmsMfaPreferenceAsync(cognitoUsername);
            return restartResult;
        }

        await _passwordSignInTracker.TrackPasswordChecked(
            user.Id,
            setup.AuthenticationSession,
            passwordCheckedAt
        );

        return restartResult;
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
        IdentityAuthenticationResult identityResult = await _identityService.InitiateAuthentication(
            cognitoUsername,
            password,
            preferredMfaMethod: null,
            cancellationToken
        );
        InitiateAuthenticationResult restartResult = identityResult.ToInitiatedAuthenticationResult(
            new() { CanSelfResetMfa = false }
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
        IdentityAuthenticationResult identityResult = await _identityService.InitiateAuthentication(
            cognitoUsername,
            password,
            preferredMfaMethod: null,
            cancellationToken
        );
        InitiateAuthenticationResult result = identityResult.ToInitiatedAuthenticationResult(
            new() { CanSelfResetMfa = false }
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

    private async Task<UserOnboardingRecord?> GetUserOnboardingRecordAsync(
        string workEmail,
        CancellationToken cancellationToken
    )
    {
        return await _appDbContext
            .UserOnboardingRecords.Include(x => x.ResultingUser)
                .ThenInclude(x => x!.UserOrgMemberships)!
                    .ThenInclude(x => x.Organisation)
            .FirstOrDefaultAsync(
                x =>
                    x.ResultingUser != null
                    && x.ResultingUser.NormalisedWorkEmail == EmailDbFunctions.Normalise(workEmail),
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

        DateTime now = _dateTimeProvider.GetUtcNow();
        userRecord.ResultingUser!.FinaliseSetup(now);
        userRecord.ResultingUser.RecordSignIn(now);
        // Cognito has issued credentials, so a client cancel must not skip finalisation.
        await _appDbContext.SaveChangesAsync(CancellationToken.None);
        await _passwordSignInTracker.TrackMfaCompleted(
            userRecord.ResultingUser.Id,
            command.AuthenticationSession
        );
        // Audit only once Cognito confirms the MFA preference (same rule as onboarding TOTP path).
        // Confirmed here: session only exists if Cognito issued an SMS_MFA challenge
        // (RestartAuthenticationForSmsMfaAsync), which requires SMS MFA enabled.
        await _mfaAuditWriter.TryAddMfaUpdatedAuditAsync(cognitoUsername, MfaMethod.Sms);

        return VerifySmsMultiFactorAuthenticationResult.Ok(credentials);
    }
#pragma warning restore CA1031

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cognito rejected authenticator app setup")]
    private partial void LogAuthenticatorSetupRejected(Exception ex);
}
