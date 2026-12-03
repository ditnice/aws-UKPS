using Microsoft.AspNetCore.Mvc;

namespace UKPS.Api.WebApi.CustomResponses;

/// <summary>
/// Problem responses shared by controllers, so each status is shaped the same way everywhere.
/// </summary>
internal static class ControllerProblemExtensions
{
    /// <summary>The problem details member that says which problem occurred.</summary>
    public const string CodeExtension = "code";

    /// <summary>A 403 problem with the given detail.</summary>
    /// <param name="controller">The controller handling the request.</param>
    /// <param name="detail">What the caller may not do.</param>
    /// <returns>The 403 result.</returns>
    public static ObjectResult ForbiddenProblem(this ControllerBase controller, string detail) =>
        controller.Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "Forbidden",
            detail: detail
        );

    /// <summary>A 404 problem with the given detail.</summary>
    /// <param name="controller">The controller handling the request.</param>
    /// <param name="detail">What could not be found.</param>
    /// <returns>The 404 result.</returns>
    public static ObjectResult NotFoundProblem(this ControllerBase controller, string detail) =>
        controller.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Not Found",
            detail: detail
        );

    /// <summary>A 409 problem with a <c>code</c> member saying which conflict occurred.</summary>
    /// <param name="controller">The controller handling the request.</param>
    /// <param name="code">The machine-readable conflict code.</param>
    /// <param name="detail">What conflicted.</param>
    /// <returns>The 409 result.</returns>
    public static ObjectResult ConflictProblem(
        this ControllerBase controller,
        string code,
        string detail
    )
    {
        ProblemDetails problem = controller.ProblemDetailsFactory.CreateProblemDetails(
            controller.HttpContext,
            statusCode: StatusCodes.Status409Conflict,
            title: "Conflict",
            detail: detail
        );
        problem.Extensions[CodeExtension] = code;
        return new ObjectResult(problem) { StatusCode = StatusCodes.Status409Conflict };
    }

    /// <summary>
    /// A 401 step-up response saying the user must sign in again before performing the action.
    /// </summary>
    /// <remarks>
    /// Sets a <c>WWW-Authenticate</c> header with <c>error="insufficient_user_authentication"</c>
    /// and <c>max_age</c> (RFC 9470), and returns an <see cref="AuthenticationProblemDetails"/>
    /// with the <see cref="AuthenticationFailCode.ReauthenticationRequired"/> code.
    /// </remarks>
    /// <param name="controller">The controller handling the request.</param>
    /// <param name="maxAge">The maximum time allowed since the user last authenticated.</param>
    /// <returns>The 401 result.</returns>
    public static UnauthorizedObjectResult ReauthenticationRequiredProblem(
        this ControllerBase controller,
        TimeSpan maxAge
    )
    {
        controller.Response.Headers.WWWAuthenticate =
            "Bearer error=\"insufficient_user_authentication\", "
            + "error_description=\"A fresh login is required for this action\", "
            + $"max_age={(long)maxAge.TotalSeconds}";

        return controller.Unauthorized(AuthenticationProblemDetails.ReauthenticationRequired());
    }
}
