using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace UKPS.Api.Application.Authentication.Dtos;

/// <summary>
/// Represents the details required to set up SMS multi-factor authentication for a user.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(SetupSmsMfaCommandWithSetupToken), "setupToken")]
[JsonDerivedType(typeof(SetupSmsMfaCommandWithWorkEmail), "workEmail")]
public abstract record SetupSmsMfaCommand
{
    /// <summary>
    /// Gets the phone number to assign to the user account.
    /// </summary>
    public required string PhoneNumber { get; init; }

    /// <summary>
    /// Gets the password used to authenticate with the identity provider.
    /// </summary>
    [Required]
    [RegularExpression(@".*\S.*", ErrorMessage = "Password cannot be empty or whitespace.")]
    public required string Password { get; init; }
}
