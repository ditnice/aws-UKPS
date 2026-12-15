using Microsoft.EntityFrameworkCore;
using UKPS.Api.Persistence.Entities.Email;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Entities.MedicinesRevisionContent;
using UKPS.Api.Persistence.Entities.RecordWorkflow;
using UKPS.Api.Persistence.Entities.ReferenceData;
using UKPS.Api.Persistence.Entities.Reporting;
using UKPS.Api.Persistence.Entities.SharedRevisionContent;
using UKPS.Api.Persistence.Entities.UserFeatures;
using UKPS.Api.Persistence.Entities.VaccinesRevisionContent;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Persistence;

internal sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    // Longer than Cognito's auth_session_validity (15 minutes), after which MFA cannot finish.
    private static readonly TimeSpan _passwordSessionRetention = TimeSpan.FromHours(1);

    // Longer than a Cognito request can take, including the SDK's timeouts and retries.
    private static readonly TimeSpan _passwordChangeMaxDuration = TimeSpan.FromMinutes(10);

    // ── Identity & Access Management ────────────────────────────────────────
    public DbSet<Organisation> Organisations => Set<Organisation>();
    public DbSet<TermsAcceptance> TermsAcceptances => Set<TermsAcceptance>();
    public DbSet<OrganisationRegistrationRequest> OrganisationRegistrationRequests =>
        Set<OrganisationRegistrationRequest>();
    public DbSet<OrganisationAudit> OrganisationAudits => Set<OrganisationAudit>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserOnboardingRecord> UserOnboardingRecords => Set<UserOnboardingRecord>();
    public DbSet<UserStepUpToken> UserStepUpTokens => Set<UserStepUpToken>();
    public DbSet<UserPasswordSession> UserPasswordSessions => Set<UserPasswordSession>();
    public DbSet<UserPendingPasswordChange> UserPendingPasswordChanges =>
        Set<UserPendingPasswordChange>();
    public DbSet<UserOrgMembership> UserOrgMemberships => Set<UserOrgMembership>();
    public DbSet<UserAudit> UserAudits => Set<UserAudit>();
    public DbSet<UserRegistrationRequest> UserRegistrationRequests =>
        Set<UserRegistrationRequest>();

    // ── Record Core Workflow ─────────────────────────────────────────────────
    public DbSet<Record> Records => Set<Record>();
    public DbSet<RecordRevision> RecordRevisions => Set<RecordRevision>();
    public DbSet<QaReview> QaReviews => Set<QaReview>();
    public DbSet<RecordStatusHistory> RecordStatusHistories => Set<RecordStatusHistory>();
    public DbSet<RecordEvent> RecordEvents => Set<RecordEvent>();
    public DbSet<RecordFieldAudit> RecordFieldAudits => Set<RecordFieldAudit>();

    // ── Shared Revision Content ──────────────────────────────────────────────
    public DbSet<RecordProductDetail> RecordProductDetails => Set<RecordProductDetail>();
    public DbSet<RecordNameAndIdentifier> RecordNamesAndIdentifiers =>
        Set<RecordNameAndIdentifier>();
    public DbSet<RegulatoryDate> RegulatoryDates => Set<RegulatoryDate>();
    public DbSet<RecordMhraProcedure> RecordMhraProcedures => Set<RecordMhraProcedure>();
    public DbSet<RecordMhraDate> RecordMhraDates => Set<RecordMhraDate>();
    public DbSet<RecordHta> RecordHtas => Set<RecordHta>();
    public DbSet<RecordClinicalTrial> RecordClinicalTrials => Set<RecordClinicalTrial>();
    public DbSet<RecordClinicalTrialInformation> RecordClinicalTrialInformation =>
        Set<RecordClinicalTrialInformation>();
    public DbSet<OtherClinicalTrialNumber> OtherClinicalTrialNumbers =>
        Set<OtherClinicalTrialNumber>();

    // ── Medicines Revision Content ───────────────────────────────────────────
    public DbSet<MedicinesIndicationDetail> MedicinesIndicationDetails =>
        Set<MedicinesIndicationDetail>();
    public DbSet<MedicinesIndicationDetailTherapeuticArea> MedicinesIndicationDetailTherapeuticAreas =>
        Set<MedicinesIndicationDetailTherapeuticArea>();
    public DbSet<MedicinesDevelopmentBackground> MedicinesDevelopmentBackgrounds =>
        Set<MedicinesDevelopmentBackground>();
    public DbSet<MedicinesEamsPim> MedicinesEamsPims => Set<MedicinesEamsPim>();
    public DbSet<MedicinesEuStatus> MedicinesEuStatuses => Set<MedicinesEuStatus>();
    public DbSet<MedicinesPatientIdentification> MedicinesPatientIdentifications =>
        Set<MedicinesPatientIdentification>();
    public DbSet<MedicinesLaboratoryTesting> MedicinesLaboratoryTestings =>
        Set<MedicinesLaboratoryTesting>();
    public DbSet<MedicinesTreatmentDetail> MedicinesTreatmentDetails =>
        Set<MedicinesTreatmentDetail>();
    public DbSet<MedicinesServiceImpact> MedicinesServiceImpacts => Set<MedicinesServiceImpact>();
    public DbSet<MedicinesBudgetImpact> MedicinesBudgetImpacts => Set<MedicinesBudgetImpact>();
    public DbSet<MedicinesIntlRecognition> MedicinesIntlRecognitions =>
        Set<MedicinesIntlRecognition>();
    public DbSet<MedicinesGlobalSubmission> MedicinesGlobalSubmissions =>
        Set<MedicinesGlobalSubmission>();

    // ── Vaccines Revision Content ────────────────────────────────────────────
    public DbSet<VaccinesCompanyInfo> VaccinesCompanyInfos => Set<VaccinesCompanyInfo>();
    public DbSet<VaccinesDiseaseDetail> VaccinesDiseaseDetails => Set<VaccinesDiseaseDetail>();
    public DbSet<VaccinesPathogen> VaccinesPathogens => Set<VaccinesPathogen>();
    public DbSet<VaccinesTechnology> VaccinesTechnologies => Set<VaccinesTechnology>();
    public DbSet<VaccinesAntigen> VaccinesAntigens => Set<VaccinesAntigen>();
    public DbSet<VaccinesAdjuvant> VaccinesAdjuvants => Set<VaccinesAdjuvant>();
    public DbSet<VaccinesAdministrationRoute> VaccinesAdministrationRoutes =>
        Set<VaccinesAdministrationRoute>();
    public DbSet<VaccinesServiceReadiness> VaccinesServiceReadinesses =>
        Set<VaccinesServiceReadiness>();
    public DbSet<VaccinesIntlSubmission> VaccinesIntlSubmissions => Set<VaccinesIntlSubmission>();

    // ── Reference Data ───────────────────────────────────────────────────────
    public DbSet<FormulationType> FormulationTypes => Set<FormulationType>();
    public DbSet<MhraProcedureType> MhraProcedureTypes => Set<MhraProcedureType>();
    public DbSet<IrpReferenceRegulator> IrpReferenceRegulators => Set<IrpReferenceRegulator>();
    public DbSet<IrpRoute> IrpRoutes => Set<IrpRoute>();
    public DbSet<AtmpClassification> AtmpClassifications => Set<AtmpClassification>();
    public DbSet<PatientPathwayPoint> PatientPathwayPoints => Set<PatientPathwayPoint>();
    public DbSet<UkPatientPopulationRange> UkPatientPopulationRanges =>
        Set<UkPatientPopulationRange>();
    public DbSet<VaccineAdministrationRoute> VaccineAdministrationRoutes =>
        Set<VaccineAdministrationRoute>();
    public DbSet<VaccineStorageRequirement> VaccineStorageRequirements =>
        Set<VaccineStorageRequirement>();
    public DbSet<VaccinePlatform> VaccinePlatforms => Set<VaccinePlatform>();
    public DbSet<BnfChapter> BnfChapters => Set<BnfChapter>();
    public DbSet<TherapeuticArea> TherapeuticAreas => Set<TherapeuticArea>();

    // ── Reporting & Email ────────────────────────────────────────────────────
    public DbSet<ReportPreset> ReportPresets => Set<ReportPreset>();
    public DbSet<ReportAudit> ReportAudits => Set<ReportAudit>();

    // ── Email ────────────────────────────────────────────────────────────────
    public DbSet<EmailTemplate> EmailTemplates => Set<EmailTemplate>();
    public DbSet<EmailAudit> EmailAudits => Set<EmailAudit>();

    // ── User Features ────────────────────────────────────────────────────────
    public DbSet<RecordWatchlist> RecordWatchlists => Set<RecordWatchlist>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("ukps");
        modelBuilder
            .HasDbFunction(
                typeof(EmailDbFunctions).GetMethod(
                    nameof(EmailDbFunctions.Normalise),
                    new[] { typeof(string) }
                )!
            )
            .HasName("normalise_email")
            .HasSchema("ukps");
        modelBuilder
            .HasDbFunction(
                typeof(OrganisationDbFunctions).GetMethod(
                    nameof(OrganisationDbFunctions.NormaliseName),
                    new[] { typeof(string) }
                )!
            )
            .HasName("normalise_organisation_name")
            .HasSchema("ukps");

        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    /// <summary>
    /// Ends every session authenticated up to now and deletes the step-up token. The only way to
    /// revoke, so the token cannot be missed. Done in SQL so neither a concurrent token delete nor
    /// a stale row version can fail it; a tracked User is left stale. Token timestamps only have
    /// whole-second precision, so the cutoff is truncated and sessions authenticated in that same
    /// second are also rejected.
    /// </summary>
    internal async Task RevokeIssuedTokens(
        int userId,
        DateTime dateTime,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await Database.BeginTransactionAsync(cancellationToken);
        await RevokeIssuedTokensInTransaction(userId, dateTime, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Revokes and resets together, so neither can be recorded without the other.
    /// </summary>
    internal Task RevokeIssuedTokensAndRecordPasswordChanged(
        int userId,
        Guid changeId,
        DateTime dateTime,
        CancellationToken cancellationToken
    ) =>
        CreatePasswordChangeRetryStrategy()
            .ExecuteAsync(
                async ct =>
                {
                    await using var transaction = await Database.BeginTransactionAsync(ct);
                    await RevokeIssuedTokensInTransaction(userId, dateTime, ct);
                    await ResetPasswordSignInState(userId, dateTime, ct);
                    await DeletePendingPasswordChange(changeId, ct);
                    await transaction.CommitAsync(ct);
                },
                cancellationToken
            );

    private async Task RevokeIssuedTokensInTransaction(
        int userId,
        DateTime dateTime,
        CancellationToken cancellationToken
    )
    {
        DateTime cutoff = new(
            dateTime.Ticks - (dateTime.Ticks % TimeSpan.TicksPerSecond),
            DateTimeKind.Utc
        );

        int updated = await Users
            .Where(x => x.Id == userId)
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(
                            x => x.TokensValidAfter,
                            x =>
                                x.TokensValidAfter == null || x.TokensValidAfter < cutoff
                                    ? cutoff
                                    : x.TokensValidAfter
                        )
                        .SetProperty(x => x.UpdatedAt, dateTime),
                cancellationToken
            );
        if (updated == 0)
        {
            throw new InvalidOperationException($"User {userId} not found.");
        }
        await UserStepUpTokens.Where(x => x.UserId == userId).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>
    /// Must succeed before Cognito is asked to change the password.
    /// </summary>
    internal async Task<Guid> BeginPasswordChange(
        int userId,
        DateTime dateTime,
        CancellationToken cancellationToken
    )
    {
        Guid changeId = Guid.CreateVersion7();
        await CreatePasswordChangeRetryStrategy()
            .ExecuteAsync(
                ct =>
                    Database.ExecuteSqlInterpolatedAsync(
                        $"""
                        INSERT INTO ukps.user_pending_password_change (id, user_id, started_at)
                        VALUES ({changeId}, {userId}, {dateTime})
                        ON CONFLICT (id) DO NOTHING
                        """,
                        ct
                    ),
                cancellationToken
            );
        return changeId;
    }

    /// <summary>For a change that Cognito definitely rejected.</summary>
    internal Task DiscardPasswordChange(Guid changeId, CancellationToken cancellationToken) =>
        CreatePasswordChangeRetryStrategy()
            .ExecuteAsync(ct => DeletePendingPasswordChange(changeId, ct), cancellationToken);

    /// <summary>
    /// SQL counterpart of <see cref="User.RecordPasswordChanged"/>. Ignores the row version so a
    /// concurrent sign-in cannot stop the reset and leave an old-password session able to count
    /// as a sign-in with the current password.
    /// </summary>
    internal Task RecordPasswordChanged(
        int userId,
        Guid changeId,
        DateTime dateTime,
        CancellationToken cancellationToken
    ) =>
        CreatePasswordChangeRetryStrategy()
            .ExecuteAsync(
                async ct =>
                {
                    await using var transaction = await Database.BeginTransactionAsync(ct);
                    await ResetPasswordSignInState(userId, dateTime, ct);
                    await DeletePendingPasswordChange(changeId, ct);
                    await transaction.CommitAsync(ct);
                },
                cancellationToken
            );

    // Cognito has already changed the password, so a transient failure must not lose the write.
    // Retrying is safe: at worst the password version increases twice.
    private PasswordChangeRetryStrategy CreatePasswordChangeRetryStrategy() => new(this);

    private Task<int> DeletePendingPasswordChange(
        Guid changeId,
        CancellationToken cancellationToken
    ) =>
        UserPendingPasswordChanges
            .Where(x => x.Id == changeId)
            .ExecuteDeleteAsync(cancellationToken);

    internal Task<bool> HasSignedInWithCurrentPassword(
        int userId,
        CancellationToken cancellationToken
    ) =>
        Users.AnyAsync(
            x =>
                x.Id == userId
                && x.PasswordSignInState == PasswordSignInState.SignedIn
                && !UserPendingPasswordChanges.Any(p => p.UserId == userId),
            cancellationToken
        );

    /// <summary>
    /// Records that the password was accepted for a session waiting on MFA. <paramref name="user"/>
    /// must have been loaded, and <paramref name="checkStartedAt"/> taken, before the password was
    /// checked.
    /// </summary>
    internal async Task RecordPasswordSession(
        User user,
        string authenticationSession,
        DateTime checkStartedAt,
        CancellationToken cancellationToken
    )
    {
        DateTime staleBefore = checkStartedAt - _passwordSessionRetention;
        await UserPasswordSessions
            .Where(x => x.UserId == user.Id && x.CheckStartedAt < staleBefore)
            .ExecuteDeleteAsync(cancellationToken);

        string sessionHash = UserPasswordSession.Hash(authenticationSession);
        await Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO ukps.user_password_session (user_id, session_hash, password_version, check_started_at)
            VALUES ({user.Id}, {sessionHash}, {user.PasswordVersion}, {checkStartedAt})
            ON CONFLICT (user_id, session_hash) DO NOTHING
            """,
            cancellationToken
        );
    }

    /// <summary>
    /// Marks <paramref name="user"/> as signed in with the current password, without saving, if the
    /// session was started with it. A change since the user was loaded fails the save on the row
    /// version.
    /// </summary>
    internal async Task MarkSignedInIfCurrentPasswordSession(
        User user,
        string authenticationSession,
        CancellationToken cancellationToken
    )
    {
        string sessionHash = UserPasswordSession.Hash(authenticationSession);
        UserPasswordSession? session = await UserPasswordSessions
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.UserId == user.Id && x.SessionHash == sessionHash,
                cancellationToken
            );

        if (
            session is not null
            && (
                session.PasswordVersion == user.PasswordVersion
                || session.CheckStartedAt > user.PasswordChangedAt
            )
        )
        {
            await MarkSignedInIfCurrentPassword(user, session.CheckStartedAt, cancellationToken);
        }
    }

    /// <summary>
    /// As <see cref="MarkSignedInIfCurrentPasswordSession"/>, for a password accepted without MFA.
    /// A pending change may have reached Cognito on either side of the password check, so the
    /// sign-in only counts, and settles that change, if the check started well after it.
    /// </summary>
    internal async Task MarkSignedInIfCurrentPassword(
        User user,
        DateTime checkStartedAt,
        CancellationToken cancellationToken
    )
    {
        List<UserPendingPasswordChange> pendingChanges = await UserPendingPasswordChanges
            .Where(x => x.UserId == user.Id)
            .ToListAsync(cancellationToken);
        DateTime settledBefore = checkStartedAt - _passwordChangeMaxDuration;
        if (pendingChanges.Any(x => x.StartedAt >= settledBefore))
        {
            return;
        }

        UserPendingPasswordChanges.RemoveRange(pendingChanges);
        user.RecordSignedInWithCurrentPassword();
    }

    private async Task ResetPasswordSignInState(
        int userId,
        DateTime dateTime,
        CancellationToken cancellationToken
    )
    {
        int updated = await Users
            .Where(x => x.Id == userId)
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(x => x.PasswordSignInState, PasswordSignInState.NotSignedIn)
                        .SetProperty(x => x.PasswordVersion, x => x.PasswordVersion + 1)
                        .SetProperty(x => x.PasswordChangedAt, dateTime)
                        .SetProperty(x => x.UpdatedAt, dateTime),
                cancellationToken
            );
        if (updated == 0)
        {
            throw new InvalidOperationException($"User {userId} not found.");
        }
    }
}
