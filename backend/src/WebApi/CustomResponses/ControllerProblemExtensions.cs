using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;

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
    /// <param name="title">The problem title.</param>
    /// <returns>The 409 result.</returns>
    public static ObjectResult ConflictProblem(
        this ControllerBase controller,
        string code,
        string detail,
        string title = "Conflict"
    )
    {
        ProblemDetails problem = controller.ProblemDetailsFactory.CreateProblemDetails(
            controller.HttpContext,
            statusCode: StatusCodes.Status409Conflict,
            title: title,
            detail: detail
        );
        problem.Extensions[CodeExtension] = code;
        return new ObjectResult(problem) { StatusCode = StatusCodes.Status409Conflict };
    }

    /// <summary>
    /// The given problem, with any type, instance and extensions it lacks filled in from the
    /// <see cref="ProblemDetailsFactory"/> defaults, so it matches problems the framework builds.
    /// </summary>
    /// <param name="controller">The controller handling the request.</param>
    /// <param name="problem">The problem to return; filled in and returned as given.</param>
    /// <returns>The result, with the problem's status.</returns>
    public static ObjectResult ProblemResult(this ControllerBase controller, ProblemDetails problem)
    {
        ProblemDetails defaults = controller.ProblemDetailsFactory.CreateProblemDetails(
            controller.HttpContext,
            statusCode: problem.Status,
            title: problem.Title,
            detail: problem.Detail
        );
        problem.Type ??= defaults.Type;
        problem.Instance ??= defaults.Instance;
        foreach ((string key, object? value) in defaults.Extensions)
        {
            problem.Extensions.TryAdd(key, value);
        }

        return new ObjectResult(problem) { StatusCode = problem.Status };
    }
}
