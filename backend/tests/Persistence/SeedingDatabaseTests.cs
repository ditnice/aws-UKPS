using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Records;
using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Application.Records.Errors;
using UKPS.Api.Persistence.Configurations.RecordWorkflow;
using UKPS.Api.Persistence.Data.Seeding;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.AssertionHelpers;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;
using Record = UKPS.Api.Persistence.Entities.RecordWorkflow.Record;

namespace UKPS.Api.Tests.Persistence;

[Collection(DatabaseCollection.Name)]
public sealed class SeedingDatabaseTests : DatabaseTestBase
{
    public SeedingDatabaseTests(PostgresFixture fixture)
        : base(fixture) { }

    [Fact]
    public async Task SeededData_ShouldSaveToTheDatabaseAndBeReadableByTheRecordServices()
    {
        var ct = TestContext.Current.CancellationToken;
        SeedingDataPayload payload = DataSeederInMemory.BuildPayload(new SeedingOptions());

        await payload.SaveAsync(Context, ct);
        Context.ChangeTracker.Clear();

        (
            await Context
                .Records.IgnoreQueryFilters([RecordConfiguration.DiscardedFilter])
                .CountAsync(ct)
        ).ShouldBe(586);
        Organisation first = await Context.Organisations.SingleAsync(o => o.Id == 1, ct);
        first.OrganisationType.ShouldBe(OrganisationType.Internal);
        Organisation[] approvalBodies = await Context
            .Organisations.Where(o => o.ApprovalBody != null)
            .OrderBy(o => o.ApprovalBody)
            .ToArrayAsync(ct);
        approvalBodies
            .Select(o => (o.ApprovalBody, o.OrganisationType, o.AllowedPharmaceuticalEntity))
            .ShouldBe([
                (
                    ApprovalBody.Nice,
                    OrganisationType.HorizonScanning,
                    PharmaceuticalEntity.Medicines
                ),
                (
                    ApprovalBody.Jcvi,
                    OrganisationType.HorizonScanning,
                    PharmaceuticalEntity.Vaccines
                ),
                (ApprovalBody.Abpi, OrganisationType.Strategic, PharmaceuticalEntity.Medicines),
            ]);
        approvalBodies.ShouldAllBe(o => o.Status == UserOrgStatus.Active);
        (await Context.UserRegistrationRequests.SingleAsync(ct)).WorkEmail.ShouldBe(
            E2eSubjectUsers.RegistrationRequestEmail
        );

        foreach (
            IGrouping<int, Record> organisationRecords in payload.Records.GroupBy(r =>
                r.OrganisationId
            )
        )
        {
            ServiceTestHarness<IRecordViewService> viewHarness = new(Context);
            viewHarness.UpdateCurrentUser(x =>
                x with
                {
                    OrganisationId = organisationRecords.Key,
                    UserRole = UserRole.Standard,
                }
            );
            await ShouldListEveryRecord(organisationRecords, ct);
            await ShouldShowEveryRecord(
                viewHarness.Service,
                organisationRecords.Where(r => r.RecordStatus != RecordStatus.Discarded),
                ct
            );
            await ShouldHideDiscardedRecords(
                viewHarness.Service,
                organisationRecords.Where(r => r.RecordStatus == RecordStatus.Discarded),
                ct
            );
        }

        await ShouldAuditReferenceAnswersAsTheStoredIds(ct);
        await ShouldListOnboardingForEachApprovalBody(payload, ct);
    }

    /// <summary>
    /// The onboarding history saves whole, and each approval body sees the requests it can view.
    /// </summary>
    private async Task ShouldListOnboardingForEachApprovalBody(
        SeedingDataPayload payload,
        CancellationToken ct
    )
    {
        (await Context.OrganisationRegistrationRequests.CountAsync(ct)).ShouldBe(
            payload.Onboarding.Requests.Count
        );
        (await Context.TermsAcceptances.CountAsync(ct)).ShouldBe(
            payload.Onboarding.Agreements.Count
        );
        (await Context.OrganisationAudits.CountAsync(ct)).ShouldBe(payload.Onboarding.Audits.Count);

        foreach (ApprovalBody body in Enum.GetValues<ApprovalBody>())
        {
            ServiceTestHarness<IOrganisationRegistrationReviewService> harness = new(Context);
            harness.UpdateCurrentUser(x => x with { ApprovalBody = body });
            PaginatedResponseDto<OrganisationRegistrationListItemDto> page = (
                await harness.Service.GetOrganisationRegistrations(
                    new GetOrganisationRegistrationsQueryDto { PageSize = 100 },
                    ct
                )
            ).ShouldBeSuccess();

            int visible = payload.Onboarding.Requests.Count(r =>
                RegistrationReviewPolicy.CanView(
                    body,
                    OrganisationRegistrationTypeMapping
                        .FromOrganisation(
                            r.Status == RegistrationRequestStatus.Superseded
                                ? r.OrganisationType
                                : r.Organisation!.OrganisationType,
                            r.Status == RegistrationRequestStatus.Superseded
                                ? r.AllowedPharmaceuticalEntity
                                : r.Organisation!.AllowedPharmaceuticalEntity
                        )!
                        .Value,
                    organisationApprovalBody: null
                )
            );
            page.TotalCount.ShouldBe(visible);
            page.Items.ShouldContain(i => i.CanManage);
        }
    }

    /// <summary>
    /// The latest audit of each indication reference answer holds what the record's latest
    /// revision stores, as the form would read it.
    /// </summary>
    private async Task ShouldAuditReferenceAnswersAsTheStoredIds(CancellationToken ct)
    {
        Dictionary<(int RecordId, string FieldPath), string?> latestAudits = (
            await Context
                .RecordFieldAudits.Where(a =>
                    a.FieldPath == "medicines_indication_detail.bnf_chapter_id"
                    || a.FieldPath == "medicines_indication_detail_therapeutic_area"
                )
                .ToArrayAsync(ct)
        )
            .GroupBy(a => (a.RecordId, a.FieldPath))
            .ToDictionary(
                g => g.Key,
                g => g.OrderBy(a => a.ChangedAt).ThenBy(a => a.Id).Last().NewValue
            );
        latestAudits.ShouldNotBeEmpty();

        var latestRows = await Context
            .MedicinesIndicationDetails.Where(d =>
                d.RevisionId
                == Context
                    .RecordRevisions.Where(r => r.RecordId == d.Revision!.RecordId)
                    .OrderByDescending(r => r.CreatedAt)
                    .ThenByDescending(r => r.Id)
                    .Select(r => r.Id)
                    .First()
            )
            .Select(d => new
            {
                d.Revision!.RecordId,
                d.BnfChapterId,
                TherapeuticAreaIds = d.TherapeuticAreas.Select(t => t.TherapeuticAreaId).ToArray(),
            })
            .ToArrayAsync(ct);

        foreach (var row in latestRows)
        {
            latestAudits
                .GetValueOrDefault((row.RecordId, "medicines_indication_detail.bnf_chapter_id"))
                .ShouldBe(row.BnfChapterId?.ToString(CultureInfo.InvariantCulture));
            latestAudits
                .GetValueOrDefault((row.RecordId, "medicines_indication_detail_therapeutic_area"))
                .ShouldBe(
                    row.TherapeuticAreaIds.Length == 0
                        ? null
                        : JsonSerializer.Serialize(
                            row.TherapeuticAreaIds.Select(id =>
                                    id.ToString(CultureInfo.InvariantCulture)
                                )
                                .Order(StringComparer.Ordinal)
                        )
                );
        }
    }

    private async Task ShouldListEveryRecord(
        IGrouping<int, Record> organisationRecords,
        CancellationToken ct
    )
    {
        ServiceTestHarness<IRecordService> listHarness = new(Context);
        listHarness.UpdateCurrentUser(x =>
            x with
            {
                OrganisationId = organisationRecords.Key,
                UserRole = UserRole.Standard,
            }
        );

        Result<PaginatedResponseDto<RecordListItemDto>, GetRecordsError> result =
            await listHarness.Service.GetOrganisationRecords(
                organisationRecords.Key,
                new GetRecordsQueryDto(),
                ct
            );

        result
            .ShouldBeSuccess()
            .TotalCount.ShouldBe(
                organisationRecords.Count(r => r.RecordStatus != RecordStatus.Discarded)
            );
    }

    private static async Task ShouldHideDiscardedRecords(
        IRecordViewService service,
        IEnumerable<Record> records,
        CancellationToken ct
    )
    {
        foreach (Record record in records)
        {
            Result<RecordDetailDto, GetRecordError> result = await service.GetRecordDetail(
                record.Id,
                RecordType.Medicine,
                record.OrganisationId,
                ct
            );

            result.ShouldBeError().ShouldBeOfType<GetRecordError.NotFound>();
        }
    }

    private static async Task ShouldShowEveryRecord(
        IRecordViewService service,
        IEnumerable<Record> records,
        CancellationToken ct
    )
    {
        foreach (Record record in records)
        {
            Result<RecordDetailDto, GetRecordError> result = await service.GetRecordDetail(
                record.Id,
                RecordType.Medicine,
                record.OrganisationId,
                ct
            );

            RecordDetailDto dto = result.ShouldBeSuccess();
            dto.Overview.RecordTitle.ShouldNotBeNull();
            dto.Sections.SelectMany(static s => s.Tasks)
                .SelectMany(static t => t.Questions)
                .Single(static q =>
                    string.Equals(
                        q.Id,
                        "medicines_indication_detail_therapeutic_area",
                        StringComparison.Ordinal
                    )
                )
                .SelectedOptions.ShouldNotBeNull()
                .ShouldNotBeEmpty();
        }
    }
}
