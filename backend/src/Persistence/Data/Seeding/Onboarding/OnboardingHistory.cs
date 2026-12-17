using Bogus;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Persistence.Data.Seeding.Onboarding;

/// <summary>
/// Plays one organisation's onboarding forward, writing the registration requests, agreements,
/// audit rows and champion that each step writes (documentation/iam/lifecycle.md). Each approval
/// body action is checked against <see cref="RegistrationReviewPolicy"/>, so a history can't
/// do what the application wouldn't allow.
/// </summary>
// Each step happens at the time last set with At.
internal sealed class OnboardingHistory
{
    private const int AgreementLinkDays = 14;

    private static readonly string[] _rejectionReasons =
    [
        "The head office address could not be verified.",
        "The organisation does not appear to develop the products it registered for.",
        "The signing authority's details were incomplete.",
        "This duplicates a registration we have already received.",
    ];

    private readonly Organisation _organisation;
    private readonly OrganisationRegistrationType _finalScope;
    private readonly (OrganisationType Type, PharmaceuticalEntity Entity) _finalStored;
    private readonly Faker _faker;
    private readonly Func<ApprovalBody, DateTime, User> _reviewer;
    private readonly OnboardingPerson _champion;
    private readonly OnboardingPerson _signatory;
    private readonly DateTime _anchor;
    private DateTime _now;
    private OrganisationRegistrationRequest? _latest;
    private TermsAcceptance? _agreement;
    private UserOrgMembership? _championMembership;

    /// <summary>Starts an organisation's onboarding, before it has registered.</summary>
    /// <param name="organisation">
    /// The organisation, holding the scope it ends with. Its status and creation time are set by
    /// the steps.
    /// </param>
    /// <param name="anchor">The time <see cref="At"/> counts from.</param>
    /// <param name="faker">The seeded faker.</param>
    /// <param name="reviewer">Picks a member to act for an approval body at a time.</param>
    /// <param name="champion">The person who registers and becomes the champion.</param>
    /// <param name="signatory">The organisation's signing authority.</param>
    public OnboardingHistory(
        Organisation organisation,
        DateTime anchor,
        Faker faker,
        Func<ApprovalBody, DateTime, User> reviewer,
        OnboardingPerson champion,
        OnboardingPerson signatory
    )
    {
        _organisation = organisation;
        _finalStored = (organisation.OrganisationType, organisation.AllowedPharmaceuticalEntity);
        _finalScope = ScopeOf(_finalStored.Type, _finalStored.Entity);
        _anchor = anchor;
        _now = DateTime.MinValue;
        _faker = faker;
        _reviewer = reviewer;
        _champion = champion;
        _signatory = signatory;
    }

    /// <summary>The scope the organisation ends with.</summary>
    public OrganisationRegistrationType FinalScope => _finalScope;

    public List<OrganisationRegistrationRequest> Requests { get; } = [];
    public List<TermsAcceptance> Agreements { get; } = [];
    public List<OrganisationAudit> Audits { get; } = [];
    public List<User> Users { get; } = [];
    public List<UserOrgMembership> Memberships { get; } = [];

    private OrganisationRegistrationType Scope =>
        ScopeOf(_organisation.OrganisationType, _organisation.AllowedPharmaceuticalEntity);

    private OrganisationRegistrationRequest Latest =>
        _latest ?? throw Invalid("there is no registration request yet");

    /// <summary>Moves the clock to this many days and hours after (or before) the anchor.</summary>
    public OnboardingHistory At(int days, int hours = 0)
    {
        DateTime at = _anchor.AddDays(days).AddHours(hours);
        if (at < _now)
        {
            throw Invalid($"the step at {days} days and {hours} hours goes back in time");
        }
        _now = at;
        return this;
    }

    /// <summary>Stage 1: the organisation registers for the first time.</summary>
    public OnboardingHistory Register(OrganisationRegistrationType scope)
    {
        if (_latest is not null)
        {
            throw Invalid("it has already registered");
        }
        SetScope(scope);
        _organisation.Status = UserOrgStatus.RequestedAccess;
        _organisation.CreatedAt = _now;
        _latest = NewRequest();
        Audit(IamEventType.Created, updatedBy: null, request: _latest);
        return this;
    }

    /// <summary>
    /// Stage 3: a rejected organisation registers again. The rejected request is superseded.
    /// </summary>
    public OnboardingHistory RegisterAgain(OrganisationRegistrationType scope)
    {
        RequireStatus(UserOrgStatus.Rejected);
        (string FieldPath, string Value)[] before = AuditedFields();
        Latest.Status = RegistrationRequestStatus.Superseded;
        SetScope(scope);
        _organisation.Status = UserOrgStatus.RequestedAccess;
        _latest = NewRequest();
        StatusAudit(IamEventType.StatusChanged, UserOrgStatus.Rejected, null, _latest);
        foreach (
            ((string fieldPath, string oldValue), (_, string newValue)) in before.Zip(
                AuditedFields()
            )
        )
        {
            if (!string.Equals(oldValue, newValue, StringComparison.Ordinal))
            {
                Audit(
                    IamEventType.FieldUpdated,
                    updatedBy: null,
                    request: _latest,
                    fieldPath: fieldPath,
                    oldValue: oldValue,
                    newValue: newValue
                );
            }
        }
        return this;
    }

    /// <summary>Stage 2: the managing body rejects the latest request.</summary>
    public OnboardingHistory Reject()
    {
        ApprovalBody body = RegistrationReviewPolicy.GetManagingBody(Scope);
        User reviewer = Require(body, OrganisationRegistrationAction.Reject);
        Latest.Status = RegistrationRequestStatus.Rejected;
        Latest.RejectedAt = _now;
        Latest.RejectedByUser = reviewer;
        Latest.RejectedByApprovalBody = body;
        Latest.RejectionReason = _faker.PickRandom(_rejectionReasons);
        _organisation.Status = UserOrgStatus.Rejected;
        StatusAudit(
            IamEventType.RegistrationRejected,
            UserOrgStatus.RequestedAccess,
            reviewer,
            Latest
        );
        return this;
    }

    /// <summary>Stage 4: the managing body approves the latest request, sending the agreement.</summary>
    public OnboardingHistory Approve()
    {
        ApprovalBody body = RegistrationReviewPolicy.GetManagingBody(Scope);
        User reviewer = Require(body, OrganisationRegistrationAction.Approve);
        ApproveLatest(IamEventType.RegistrationApproved, body, reviewer);
        return this;
    }

    /// <summary>NICE approves a rejected request, sending the agreement.</summary>
    public OnboardingHistory OverturnRejection()
    {
        User reviewer = Require(
            ApprovalBody.Nice,
            OrganisationRegistrationAction.OverturnRejection
        );
        ApproveLatest(IamEventType.RejectionOverturned, ApprovalBody.Nice, reviewer);
        return this;
    }

    /// <summary>
    /// Changes the scope. While requested, the managing body hands the request to the body that
    /// manages the new scope. While rejected, NICE's change approves it. While active, NICE widens
    /// the organisation.
    /// </summary>
    public OnboardingHistory ChangeScope(OrganisationRegistrationType to)
    {
        UserOrgStatus status = _organisation.Status;
        ApprovalBody body =
            status == UserOrgStatus.RequestedAccess
                ? RegistrationReviewPolicy.GetManagingBody(Scope)
                : ApprovalBody.Nice;
        OrganisationRegistrationType from = Scope;
        if (!RegistrationReviewPolicy.CanChangeScope(body, from, status, to, null))
        {
            throw Invalid($"{body} can't change its scope from {from} to {to} while {status}");
        }
        User reviewer = _reviewer(body, _now);

        SetScope(to);
        // A request's scope follows the organisation's until it is approved.
        OrganisationRegistrationRequest? request = status == UserOrgStatus.Active ? null : Latest;
        if (request is not null)
        {
            request.OrganisationType = _organisation.OrganisationType;
            request.AllowedPharmaceuticalEntity = _organisation.AllowedPharmaceuticalEntity;
        }
        Audit(
            IamEventType.ScopeChanged,
            reviewer,
            request,
            fieldPath: OrganisationAuditFieldPaths.Scope,
            oldValue: from.ToString(),
            newValue: to.ToString()
        );

        if (status == UserOrgStatus.Rejected)
        {
            ApproveLatest(IamEventType.RegistrationApproved, body, reviewer);
        }
        return this;
    }

    /// <summary>
    /// Stage 5: the agreement link expired unsigned, so it is resent as a new agreement. How
    /// expiry is recorded is deferred, so it gets no audit row.
    /// </summary>
    public OnboardingHistory Resend()
    {
        RequireStatus(UserOrgStatus.ApprovedPendingSignature);
        TermsAcceptance expired = _agreement ?? throw Invalid("no agreement was sent");
        if (_now <= expired.LinkExpiresAt)
        {
            throw Invalid("the agreement link hasn't expired");
        }
        expired.Status = TermsAcceptanceStatus.Expired;
        SendAgreement(
            Latest.ApprovedByUser ?? throw Invalid("the request has no approving reviewer")
        );
        return this;
    }

    /// <summary>
    /// Stage 6: the signing authority signs, and the champion is invited with an account awaiting
    /// setup: <paramref name="existingChampion"/>, if the champion's membership is seeded already.
    /// </summary>
    public OnboardingHistory Sign(UserOrgMembership? existingChampion = null)
    {
        RequireStatus(UserOrgStatus.ApprovedPendingSignature);
        TermsAcceptance agreement = _agreement ?? throw Invalid("no agreement was sent");
        if (_now > agreement.LinkExpiresAt)
        {
            throw Invalid("the agreement link expired before signing");
        }
        agreement.Status = TermsAcceptanceStatus.Signed;
        agreement.SignedAt = _now;
        agreement.SignedName = _signatory.FullName;
        agreement.IpAddress = $"203.0.113.{_faker.Random.Int(1, 254)}";

        _championMembership = existingChampion ?? InviteChampion();
        User champion = _championMembership.User!;
        if (champion.CreatedAt != _now || _championMembership.UserRole != UserRole.Champion)
        {
            throw Invalid("the champion must be a champion created when the agreement is signed");
        }
        Latest.ResultingChampionUser = champion;

        _organisation.Status = UserOrgStatus.AwaitingSetup;
        Audit(IamEventType.TermsSigned, updatedBy: null, agreement: agreement);
        StatusAudit(
            IamEventType.StatusChanged,
            UserOrgStatus.ApprovedPendingSignature,
            null,
            agreement: agreement
        );
        return this;
    }

    /// <summary>Stage 7: the champion sets up their account, making the organisation active.</summary>
    public OnboardingHistory SetUp()
    {
        RequireStatus(UserOrgStatus.AwaitingSetup);
        UserOrgMembership membership =
            _championMembership ?? throw Invalid("no champion was invited");
        if (!membership.TryFinaliseSetup().Success)
        {
            throw Invalid("the champion's membership can't finish setup");
        }
        _organisation.Status = UserOrgStatus.Active;
        StatusAudit(IamEventType.StatusChanged, UserOrgStatus.AwaitingSetup, membership.User);
        return this;
    }

    /// <summary>NICE revokes an active organisation's access.</summary>
    public OnboardingHistory RevokeAccess()
    {
        User reviewer = Require(ApprovalBody.Nice, OrganisationRegistrationAction.RevokeAccess);
        _organisation.Status = UserOrgStatus.Removed;
        StatusAudit(IamEventType.AccessRevoked, UserOrgStatus.Active, reviewer);
        return this;
    }

    /// <summary>NICE restores a removed organisation's access.</summary>
    public OnboardingHistory RestoreAccess()
    {
        User reviewer = Require(ApprovalBody.Nice, OrganisationRegistrationAction.RestoreAccess);
        _organisation.Status = UserOrgStatus.Active;
        StatusAudit(IamEventType.AccessRestored, UserOrgStatus.Removed, reviewer);
        return this;
    }

    /// <summary>Checks the history left the organisation with the scope it was given.</summary>
    public OnboardingHistory Finish()
    {
        if (
            _organisation.OrganisationType != _finalStored.Type
            || _organisation.AllowedPharmaceuticalEntity != _finalStored.Entity
        )
        {
            throw Invalid($"it ends as {Scope}, not {_finalScope}");
        }
        return this;
    }

    // The user and membership stage 6 inserts, from the request.
    private UserOrgMembership InviteChampion()
    {
        User champion = new UserFaker()
            .RuleFor(x => x.FullName, _ => _champion.FullName)
            .RuleFor(x => x.WorkEmail, _ => _champion.Email)
            .RuleFor(x => x.WorkTelephone, _ => _champion.Telephone)
            .RuleFor(x => x.UserType, _ => UserTypeOf(_organisation.OrganisationType))
            .RuleFor(x => x.Title, _ => null)
            .RuleFor(x => x.JobTitle, _ => null)
            .RuleFor(x => x.CreatedAt, _ => _now)
            .RuleFor(x => x.UpdatedAt, _ => null)
            .RuleFor(x => x.LastActive, _ => null)
            .Generate();
        UserOrgMembership membership = new()
        {
            User = champion,
            Organisation = _organisation,
            UserRole = UserRole.Champion,
            Status = UserOrgMembershipStatus.AwaitingSetup,
            CreatedAt = _now,
        };
        Users.Add(champion);
        Memberships.Add(membership);
        return membership;
    }

    private void ApproveLatest(IamEventType eventType, ApprovalBody body, User reviewer)
    {
        UserOrgStatus from = _organisation.Status;
        Latest.Status = RegistrationRequestStatus.Approved;
        Latest.ApprovedAt = _now;
        Latest.ApprovedByUser = reviewer;
        Latest.ApprovedByApprovalBody = body;
        _organisation.Status = UserOrgStatus.ApprovedPendingSignature;
        StatusAudit(eventType, from, reviewer, Latest);
        SendAgreement(reviewer);
    }

    private void SendAgreement(User reviewer)
    {
        _agreement = new TermsAcceptance
        {
            Organisation = _organisation,
            RegistrationRequest = Latest,
            RelevantPharmaceuticalEntity = _organisation.AllowedPharmaceuticalEntity,
            SignatoryName = Latest.SignatoryName,
            SignatoryEmail = Latest.SignatoryEmail,
            SignatoryJobTitle = Latest.SignatoryJobTitle,
            LinkExpiresAt = _now.AddDays(AgreementLinkDays),
            Status = TermsAcceptanceStatus.Sent,
            CreatedAt = _now,
        };
        Agreements.Add(_agreement);
        Audit(IamEventType.TermsRequested, reviewer, agreement: _agreement);
    }

    // The final scope keeps the organisation's own stored values; others are stored as
    // registering for them would store them.
    private void SetScope(OrganisationRegistrationType scope) =>
        (_organisation.OrganisationType, _organisation.AllowedPharmaceuticalEntity) =
            scope == _finalScope
                ? _finalStored
                : OrganisationRegistrationTypeMapping.ToOrganisation(scope);

    private OrganisationRegistrationRequest NewRequest()
    {
        OrganisationRegistrationRequest request = new()
        {
            Organisation = _organisation,
            OrganisationType = _organisation.OrganisationType,
            AllowedPharmaceuticalEntity = _organisation.AllowedPharmaceuticalEntity,
            ChampionFullName = _champion.FullName,
            ChampionEmail = _champion.Email,
            ChampionTelephone = _champion.Telephone,
            SignatoryName = _signatory.FullName,
            SignatoryEmail = _signatory.Email,
            SignatoryJobTitle = _signatory.JobTitle,
            Status = RegistrationRequestStatus.Pending,
            CreatedAt = _now,
        };
        Requests.Add(request);
        return request;
    }

    private User Require(ApprovalBody body, OrganisationRegistrationAction action)
    {
        if (
            !RegistrationReviewPolicy
                .GetPermittedActions(body, Scope, _organisation.Status, _organisation.ApprovalBody)
                .Contains(action)
        )
        {
            throw Invalid($"{body} can't {action} while {_organisation.Status} as {Scope}");
        }
        return _reviewer(body, _now);
    }

    private void RequireStatus(UserOrgStatus status)
    {
        if (_organisation.Status != status)
        {
            throw Invalid($"it is {_organisation.Status}, not {status}");
        }
    }

    private void StatusAudit(
        IamEventType eventType,
        UserOrgStatus from,
        User? updatedBy,
        OrganisationRegistrationRequest? request = null,
        TermsAcceptance? agreement = null
    ) =>
        Audit(
            eventType,
            updatedBy,
            request,
            agreement,
            OrganisationAuditFieldPaths.Status,
            from.ToString(),
            _organisation.Status.ToString()
        );

    private void Audit(
        IamEventType eventType,
        User? updatedBy,
        OrganisationRegistrationRequest? request = null,
        TermsAcceptance? agreement = null,
        string? fieldPath = null,
        string? oldValue = null,
        string? newValue = null
    ) =>
        Audits.Add(
            new OrganisationAudit
            {
                Organisation = _organisation,
                EventType = eventType,
                UpdatedByUser = updatedBy,
                UpdatedAt = _now,
                RegistrationRequest = request,
                TermsAcceptance = agreement,
                FieldPath = fieldPath,
                OldValue = oldValue,
                NewValue = newValue,
            }
        );

    // The details a registration sets, as audit text, as OrganisationRegistrationService writes them.
    private (string FieldPath, string Value)[] AuditedFields() =>
        [
            (OrganisationAuditFieldPaths.OrganisationName, _organisation.OrganisationName),
            (
                OrganisationAuditFieldPaths.OrganisationType,
                _organisation.OrganisationType.ToString()
            ),
            (
                OrganisationAuditFieldPaths.AllowedPharmaceuticalEntity,
                _organisation.AllowedPharmaceuticalEntity.ToString()
            ),
            (OrganisationAuditFieldPaths.HeadOfficeAddress, _organisation.HeadOfficeAddress),
            (OrganisationAuditFieldPaths.HeadOfficeEmail, _organisation.HeadOfficeEmail),
            (OrganisationAuditFieldPaths.HeadOfficeTelephone, _organisation.HeadOfficeTelephone),
        ];

    private InvalidOperationException Invalid(string problem) =>
        new($"Seeded onboarding for {_organisation.OrganisationName}: {problem}.");

    private static OrganisationRegistrationType ScopeOf(
        OrganisationType type,
        PharmaceuticalEntity entity
    ) =>
        OrganisationRegistrationTypeMapping.FromOrganisation(type, entity)
        ?? throw new InvalidOperationException($"{type} organisations never register.");

    internal static UserType UserTypeOf(OrganisationType type) =>
        type switch
        {
            OrganisationType.PharmaCompany => UserType.PharmaUser,
            OrganisationType.HorizonScanning => UserType.HorizonScanner,
            OrganisationType.Strategic => UserType.StrategicUser,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
        };
}
