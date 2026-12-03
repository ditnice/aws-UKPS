using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Shouldly;
using UKPS.Api.WebApi;
using UKPS.Api.WebApi.CustomResponses;

namespace UKPS.Api.Tests.WebApi.CustomResponses;

public class ControllerProblemExtensionsTests
{
    private sealed class TestController : ControllerBase;

    private static TestController CreateController() =>
        new()
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

    [Fact]
    public void ReauthenticationRequiredProblem_ReturnsUnauthorisedWithReauthenticationRequiredCode()
    {
        TestController controller = CreateController();

        UnauthorizedObjectResult result = controller.ReauthenticationRequiredProblem(
            TimeSpan.FromMinutes(15)
        );

        result.StatusCode.ShouldBe(StatusCodes.Status401Unauthorized);
        result
            .Value.ShouldBeOfType<AuthenticationProblemDetails>()
            .Code.ShouldBe(AuthenticationFailCode.ReauthenticationRequired);
    }

    [Fact]
    public void ReauthenticationRequiredProblem_SetsStepUpWwwAuthenticateHeaderWithMaxAgeInSeconds()
    {
        TestController controller = CreateController();

        controller.ReauthenticationRequiredProblem(TimeSpan.FromMinutes(15));

        string header = controller.Response.Headers.WWWAuthenticate.ToString();
        header.ShouldStartWith("Bearer ");
        header.ShouldContain("error=\"insufficient_user_authentication\"");
        header.ShouldContain("max_age=900");
    }
}
