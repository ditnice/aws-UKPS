using System.ComponentModel.DataAnnotations;
using Shouldly;
using UKPS.Api.Application.Authentication.Dtos;

namespace UKPS.Api.Tests.Application.Authentication.Dtos;

public class RespondToMultiFactorAuthenticationSetupChallengeCommandTests
{
    private static readonly string ValidSession = new('a', 20);

    [Fact]
    public void Validate_WhenCommandIsValid_ReturnsNoErrors()
    {
        Validate(CreateCommand()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12345a")]
    [InlineData(" 123456")]
    public void Validate_WhenCodeIsNotSixDigits_ReturnsCodeError(string code)
    {
        List<ValidationResult> results = Validate(CreateCommand() with { Code = code });

        results.ShouldHaveSingleItem().MemberNames.ShouldBe(["Code"]);
    }

    [Theory]
    [InlineData(19)]
    [InlineData(4097)]
    public void Validate_WhenSessionLengthIsOutOfRange_ReturnsSessionError(int length)
    {
        List<ValidationResult> results = Validate(
            CreateCommand() with
            {
                AuthenticationSession = new string('a', length),
            }
        );

        results.ShouldHaveSingleItem().MemberNames.ShouldBe(["AuthenticationSession"]);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(4096)]
    public void Validate_WhenSessionLengthIsAtBoundary_ReturnsNoErrors(int length)
    {
        Validate(CreateCommand() with { AuthenticationSession = new string('a', length) })
            .ShouldBeEmpty();
    }

    private static RespondToMultiFactorAuthenticationSetupChallengeCommand CreateCommand() =>
        new()
        {
            Username = "user@example.com",
            Code = "123456",
            AuthenticationSession = ValidSession,
        };

    private static List<ValidationResult> Validate(object command)
    {
        List<ValidationResult> results = [];
        Validator.TryValidateObject(command, new ValidationContext(command), results, true);
        return results;
    }
}
