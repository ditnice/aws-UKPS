using System.ComponentModel.DataAnnotations;

namespace UKPS.Api.Application.Organisations.Dtos;

/// <summary>
/// Changes an organisation's scope to one of its registration request's scope change options.
/// </summary>
public record ChangeOrganisationRegistrationScopeCommand
{
    /// <summary>
    /// Gets the new scope.
    /// </summary>
    [Required]
    public OrganisationRegistrationType? Scope { get; init; }
}
