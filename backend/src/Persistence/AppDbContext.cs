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

namespace UKPS.Api.Persistence;

internal sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    // ── Identity & Access Management ────────────────────────────────────────
    public DbSet<Organisation> Organisations => Set<Organisation>();
    public DbSet<TermsAcceptance> TermsAcceptances => Set<TermsAcceptance>();
    public DbSet<OrganisationRegistrationRequest> OrganisationRegistrationRequests =>
        Set<OrganisationRegistrationRequest>();
    public DbSet<OrganisationAudit> OrganisationAudits => Set<OrganisationAudit>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserOnboardingRecord> UserOnboardingRecords => Set<UserOnboardingRecord>();
    public DbSet<UserStepUpToken> UserStepUpTokens => Set<UserStepUpToken>();
    public DbSet<UserPasswordSignIn> UserPasswordSignIns => Set<UserPasswordSignIn>();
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
        DateTime cutoff = new(
            dateTime.Ticks - (dateTime.Ticks % TimeSpan.TicksPerSecond),
            DateTimeKind.Utc
        );

        await using var transaction = await Database.BeginTransactionAsync(cancellationToken);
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
        await transaction.CommitAsync(cancellationToken);
    }

    // Upserts in SQL so concurrent sign-ins and password changes cannot conflict.
    internal Task RecordPasswordSignIn(
        int userId,
        DateTime dateTime,
        CancellationToken cancellationToken
    ) =>
        Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO ukps.user_password_sign_in (user_id, first_sign_in_at, last_sign_in_at)
            VALUES ({userId}, {dateTime}, {dateTime})
            ON CONFLICT (user_id) DO UPDATE SET
                -- A sign-in timed before the current password was set used the old one.
                first_sign_in_at = CASE
                    WHEN user_password_sign_in.first_sign_in_at IS NOT NULL
                        THEN user_password_sign_in.first_sign_in_at
                    WHEN user_password_sign_in.password_set_at IS NULL
                        OR EXCLUDED.first_sign_in_at >= user_password_sign_in.password_set_at
                        THEN EXCLUDED.first_sign_in_at
                END,
                last_sign_in_at = EXCLUDED.last_sign_in_at
            """,
            cancellationToken
        );

    internal Task RecordPasswordSet(
        int userId,
        DateTime dateTime,
        CancellationToken cancellationToken
    ) =>
        Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO ukps.user_password_sign_in (user_id, password_set_at)
            VALUES ({userId}, {dateTime})
            ON CONFLICT (user_id) DO UPDATE SET
                password_set_at = EXCLUDED.password_set_at,
                -- Keeps a sign-in with the new password recorded before this ran.
                first_sign_in_at = CASE
                    WHEN user_password_sign_in.first_sign_in_at >= EXCLUDED.password_set_at
                        THEN user_password_sign_in.first_sign_in_at
                END
            """,
            cancellationToken
        );
}
