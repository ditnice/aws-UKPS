using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using NSubstitute;
using Shouldly;
using UKPS.Api.Persistence;

namespace UKPS.Api.Tests.Persistence;

public sealed class DatabaseDataSourceFactoryTests
{
    private const string SecretArn =
        "arn:aws:secretsmanager:eu-west-2:123456789012:secret:rds!cluster-abc";

    [Fact]
    public async Task ReadPasswordAsync_ShouldReturnPasswordFromRdsManagedSecret()
    {
        IAmazonSecretsManager secretsManager = Substitute.For<IAmazonSecretsManager>();
        secretsManager
            .GetSecretValueAsync(
                Arg.Is<GetSecretValueRequest>(request => request.SecretId == SecretArn),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                new GetSecretValueResponse
                {
                    SecretString = """{"username":"ukpsadmin","password":"rotated-password"}""",
                }
            );

        string password = await DatabaseDataSourceFactory.ReadPasswordAsync(
            secretsManager,
            SecretArn,
            TestContext.Current.CancellationToken
        );

        password.ShouldBe("rotated-password");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("""{"username":"ukpsadmin"}""")]
    [InlineData("""{"password":""}""")]
    [InlineData("""{"password":42}""")]
    [InlineData("""["password"]""")]
    public void ParsePassword_ShouldThrowWithoutRevealingSecret_WhenPasswordIsMissing(
        string? secretString
    )
    {
        InvalidOperationException exception = Should.Throw<InvalidOperationException>(() =>
            DatabaseDataSourceFactory.ParsePassword(secretString)
        );

        exception.Message.ShouldNotContain("ukpsadmin");
    }
}
