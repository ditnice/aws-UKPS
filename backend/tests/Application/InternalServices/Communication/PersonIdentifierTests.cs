using System.Text.Json;
using Shouldly;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Tests.Application.InternalServices.Communication;

public sealed class PersonIdentifierTests
{
    public static TheoryData<PersonIdentifier, string> Identifiers =>
        new()
        {
            {
                PersonIdentifier.FromCognitoUsername(
                    CognitoUsername.Parse("1c9e5a6e-2f39-4d8e-9d0f-6f6f0b1d2c3a")
                ),
                "1c9e5a6e-2f39-4d8e-9d0f-6f6f0b1d2c3a"
            },
            { PersonIdentifier.FromRegistrationId(7), "membership-request-7" },
            { PersonIdentifier.FromOrganisationRegistrationId(5), "organisation-request-5" },
        };

    [Theory]
    [MemberData(nameof(Identifiers))]
    public void Serialize_WritesTheIdentifierAndReadsItBack(
        PersonIdentifier identifier,
        string expected
    )
    {
        string json = JsonSerializer.Serialize(identifier);

        json.ShouldBe($"\"{expected}\"");
        JsonSerializer.Deserialize<PersonIdentifier>(json).ShouldBe(identifier);
    }

    [Fact]
    public void Deserialize_InvalidOrganisationRequestId_Throws()
    {
        Should.Throw<JsonException>(() =>
            JsonSerializer.Deserialize<PersonIdentifier>("\"organisation-request-abc\"")
        );
    }
}
