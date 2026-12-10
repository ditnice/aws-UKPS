using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Configurations;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Organisations;

// Type aliases for Result
using GetOrganisationResult = Result<OrganisationDetailsDto, GetOrganisationByIdError>;
using UpdateOrganisationResult = Result<OrganisationDetailsDto, UpdateOrganisationDetailsError>;

internal sealed class OrganisationService : IOrganisationService
{
    public IOrganisationMembershipService Memberships { get; }

    private readonly AppDbContext _dbContext;
    private readonly IOrganisationAuthoriser _organisationAuthoriser;
    private readonly ICurrentUserInfoService _currentUserInfoService;

    public OrganisationService(
        AppDbContext dbContext,
        IOrganisationMembershipService membershipService,
        IOrganisationAuthoriser organisationAuthoriser,
        ICurrentUserInfoService currentUserInfoService
    )
    {
        _dbContext = dbContext;
        Memberships = membershipService;
        _organisationAuthoriser = organisationAuthoriser;
        _currentUserInfoService = currentUserInfoService;
    }

    public async Task<GetOrganisationResult> GetOrganisationById(
        int id,
        CancellationToken cancellationToken
    )
    {
        _currentUserInfoService.ThrowIfOrganisationNotSelected(id);

        if (!_organisationAuthoriser.CanPerformOperationOnOrganisation(Operation.Read, id))
        {
            return GetOrganisationResult.Err(new GetOrganisationByIdError.NotAllowed(id));
        }
        var organisation = await _dbContext
            .Organisations.AsNoTracking()
            .SingleOrDefaultAsync(o => o.Id == id, cancellationToken);

        return organisation is null
            ? GetOrganisationResult.Err(new GetOrganisationByIdError.NotFound(id))
            : GetOrganisationResult.Ok(MapToDto(organisation));
    }

    public async Task<UpdateOrganisationResult> UpdateOrganisationDetails(
        int id,
        UpdateOrganisationDetailsDto organisationDetails,
        CancellationToken cancellationToken
    )
    {
        _currentUserInfoService.ThrowIfOrganisationNotSelected(id);

        if (!_organisationAuthoriser.CanPerformOperationOnOrganisation(Operation.Update, id))
        {
            return UpdateOrganisationResult.Err(new UpdateOrganisationDetailsError.NotAllowed(id));
        }
        var organisation = await _dbContext.Organisations.SingleOrDefaultAsync(
            o => o.Id == id,
            cancellationToken
        );

        if (organisation is null)
        {
            return UpdateOrganisationResult.Err(new UpdateOrganisationDetailsError.NotFound(id));
        }

        organisation.OrganisationName = organisationDetails.OrganisationName;
        organisation.HeadOfficeAddress = organisationDetails.HeadOfficeAddress;
        organisation.HeadOfficeEmail = organisationDetails.HeadOfficeEmail;
        organisation.HeadOfficeTelephone = organisationDetails.HeadOfficeTelephone;

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException updateException)
            when (ConstraintExceptions.IsUniqueOrganisationNameException(updateException))
        {
            return UpdateOrganisationResult.Err(
                new UpdateOrganisationDetailsError.OrganisationNameConflict()
            );
        }

        return UpdateOrganisationResult.Ok(MapToDto(organisation));
    }

    private static OrganisationDetailsDto MapToDto(Organisation organisation) =>
        new()
        {
            Id = organisation.Id,
            OrganisationName = organisation.OrganisationName,
            OrganisationType = organisation.OrganisationType,
            AllowedPharmaceuticalEntity = organisation.AllowedPharmaceuticalEntity,
            CountryOrRegion = organisation.CountryOrRegion,
            HeadOfficeAddress = organisation.HeadOfficeAddress,
            HeadOfficeEmail = organisation.HeadOfficeEmail,
            HeadOfficeTelephone = organisation.HeadOfficeTelephone,
            Status = organisation.Status,
            LastActive = organisation.LastActive,
            CreatedAt = organisation.CreatedAt,
        };

    public async Task<Result<OrganisationDetailsDto, CreateOrganisationError>> CreateOrganisation(
        CreateOrganisationDto command,
        CancellationToken cancellationToken
    )
    {
        if (
            command.OrganisationName == null
            || command.HeadOfficeEmail == null
            || command.HeadOfficeAddress == null
            || command.HeadOfficeTelephone == null
        )
        {
            return Result<OrganisationDetailsDto, CreateOrganisationError>.Err(
                new CreateOrganisationError.MissingFields()
            );
        }

        // Only an approved organisation holds its name, so a registration awaiting review cannot
        // block this one.
        bool OrganisationExists = await _dbContext
            .Organisations.WhereHoldsName(command.OrganisationName)
            .AnyAsync(cancellationToken);
        if (OrganisationExists)
        {
            return Result<OrganisationDetailsDto, CreateOrganisationError>.Err(
                new CreateOrganisationError.OrganisationNameConflict()
            );
        }

        var organisation = new Organisation()
        {
            OrganisationName = command.OrganisationName,
            OrganisationType = OrganisationType.PharmaCompany,
            AllowedPharmaceuticalEntity = PharmaceuticalEntity.Medicines,
            HeadOfficeAddress = command.HeadOfficeAddress,
            HeadOfficeEmail = command.HeadOfficeEmail,
            HeadOfficeTelephone = command.HeadOfficeTelephone,
            Status = UserOrgStatus.RequestedAccess, // Check with Williams
            CountryOrRegion = command.CountryOrRegion,
            CreatedAt = DateTime.UtcNow,
            // last active needs to be added
        };
        _dbContext.Organisations.Add(organisation);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException updateException)
            when (ConstraintExceptions.IsUniqueOrganisationNameException(updateException))
        {
            return Result<OrganisationDetailsDto, CreateOrganisationError>.Err(
                new CreateOrganisationError.OrganisationNameConflict()
            );
        }

        return Result<OrganisationDetailsDto, CreateOrganisationError>.Ok(MapToDto(organisation));
    }

    public async Task<IReadOnlyCollection<OrganisationListDto>> GetAllOrganisations(
        CancellationToken cancellationToken
    )
    {
        List<OrganisationListDto> organisations = await _dbContext
            .Organisations.Where(o => o.Status == UserOrgStatus.Active)
            .Select(o => new OrganisationListDto
            {
                Id = o.Id,
                OrganisationName = o.OrganisationName,
            })
            .ToListAsync(cancellationToken);

        return organisations
            .OrderBy(x => x.OrganisationName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
