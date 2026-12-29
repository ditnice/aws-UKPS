using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Hosting;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Application.Users;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Application.Authentication;

internal sealed partial class MfaRecoveryService : IMfaRecoveryService
{
    private readonly AppDbContext _appDbContext;
    private readonly PasswordSignInTracker _passwordSignInTracker;
    private readonly IMfaResetLinkCreator _mfaResetLinkCreator;
    private readonly IEmailService _emailService;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly AccountRecoveryOptions _options;
    private readonly ILogger<MfaRecoveryService> _logger;

    public MfaRecoveryService(
        AppDbContext appDbContext,
        PasswordSignInTracker passwordSignInTracker,
        IMfaResetLinkCreator mfaResetLinkCreator,
        IEmailService emailService,
        IDateTimeProvider dateTimeProvider,
        IOptions<AccountRecoveryOptions> options,
        ILogger<MfaRecoveryService> logger
    )
    {
        _appDbContext = appDbContext;
        _passwordSignInTracker = passwordSignInTracker;
        _mfaResetLinkCreator = mfaResetLinkCreator;
        _emailService = emailService;
        _dateTimeProvider = dateTimeProvider;
        _options = options.Value;
        _logger = logger;
    }

    // Pads every outcome to the same minimum, so timing does not reveal whether the account exists.
    public Task RequestMfaReset(
        RequestMfaResetCommand command,
        CancellationToken cancellationToken
    ) =>
        Task.WhenAll(
            Task.Delay(_options.MfaResetMinimumDuration, cancellationToken),
            ProcessMfaResetRequest(command, cancellationToken)
        );

    private async Task ProcessMfaResetRequest(
        RequestMfaResetCommand command,
        CancellationToken cancellationToken
    )
    {
        User? user = await _appDbContext
            .Users.AsNoTracking()
            .Include(x => x.UserOrgMemberships)
            .GetByEmailOrDefault(command.Email, cancellationToken);

        if (
            user is null
            || !user.HasEnabledMembership()
            || !await _passwordSignInTracker.IsPasswordFullyVerified(user.Id, cancellationToken)
        )
        {
            return;
        }

        string? token = await TryIssueToken(user.Id, cancellationToken);
        if (token is not null)
        {
            await SendMfaResetEmail(user, token);
        }
    }

    // A failure is only logged: surfacing it would reveal that the account exists.
    private async Task<string?> TryIssueToken(int userId, CancellationToken cancellationToken)
    {
        try
        {
            return await IssueToken(userId, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogMfaResetTokenFailed(ex, userId);
            return null;
        }
    }

    private async Task<string> IssueToken(int userId, CancellationToken cancellationToken)
    {
        string token = VerificationTokenGenerator.Generate();
        string tokenHash = UserMfaResetToken.Hash(token);
        DateTime issuedAt = _dateTimeProvider.GetUtcNow();
        DateTime expiresAt = issuedAt + _options.MfaResetTokenLifetime;

        // Upsert, so concurrent requests cannot conflict: the last token issued is the live one.
        await _appDbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO ukps.user_mfa_reset_token (user_id, token_hash, issued_at, expires_at)
            VALUES ({userId}, {tokenHash}, {issuedAt}, {expiresAt})
            ON CONFLICT (user_id) DO UPDATE
            SET token_hash = EXCLUDED.token_hash, issued_at = EXCLUDED.issued_at, expires_at = EXCLUDED.expires_at
            """,
            cancellationToken
        );

        return token;
    }

    // Any earlier link has already been replaced, so a dropped request must not stop this email.
    // A failure is only logged: surfacing it would reveal that the account exists.
#pragma warning disable CA1031 // Do not catch general exception types
    private async Task SendMfaResetEmail(User user, string token)
    {
        try
        {
            await _emailService.SendEmail(
                new SendEmailCommand()
                {
                    RecipientAddress = user.WorkEmail,
                    PersonIdentifier = user.CognitoUsername,
                    Email = new MfaResetRequestEmail()
                    {
                        MfaResetLink = _mfaResetLinkCreator.GetMfaResetLink(token),
                        ExpiryTimespan = _options.MfaResetTokenLifetime,
                    },
                },
                CancellationToken.None
            );
        }
        catch (Exception ex)
        {
            LogMfaResetEmailFailed(ex, user.Id);
        }
    }
#pragma warning restore CA1031

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Failed to issue an MFA reset token for user {UserId}."
    )]
    private partial void LogMfaResetTokenFailed(Exception ex, int userId);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Failed to send the MFA reset request email for user {UserId}."
    )]
    private partial void LogMfaResetEmailFailed(Exception ex, int userId);
}
