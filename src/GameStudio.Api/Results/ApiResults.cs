using GameStudio.SharedKernel;

namespace GameStudio.Api;

/// <summary>
/// Translates application-layer <see cref="Result"/> failures into HTTP error
/// responses. Not-found outcomes are decided in the endpoints themselves; this
/// helper renders the remaining failures as validation problems.
/// </summary>
internal static class ApiResults
{
    /// <summary>The stable code of the project-not-found error.</summary>
    internal const string ProjectNotFound = "Project.NotFound";

    /// <summary>The stable code of the character-not-found error.</summary>
    internal const string CharacterNotFound = "Character.NotFound";

    /// <summary>The stable code of the relationship-not-found error.</summary>
    internal const string RelationshipNotFound = "Relationship.NotFound";

    /// <summary>The stable code of the world-entry-not-found error.</summary>
    internal const string WorldNotFound = "World.NotFound";

    /// <summary>The stable code of the asset-not-found error.</summary>
    internal const string AssetNotFound = "Asset.NotFound";

    /// <summary>
    /// Renders a failed result as a 400 ProblemDetails response whose detail
    /// lists every error as a "Code: Description" line.
    /// </summary>
    /// <param name="result">The failed result to render.</param>
    /// <returns>The validation problem response.</returns>
    internal static IResult ToProblem(Result result)
    {
        return ToProblem(result.Errors);
    }

    /// <summary>
    /// Renders a failed result as a 400 ProblemDetails response whose detail
    /// lists every error as a "Code: Description" line.
    /// </summary>
    /// <param name="result">The failed result to render.</param>
    /// <typeparam name="T">The type of the value the result would carry.</typeparam>
    /// <returns>The validation problem response.</returns>
    internal static IResult ToProblem<T>(Result<T> result)
    {
        return ToProblem(result.Errors);
    }

    /// <summary>
    /// Determines whether a failed result carries nothing but the given stable
    /// error code, meaning the addressed entity does not exist.
    /// </summary>
    /// <param name="result">The result to inspect.</param>
    /// <param name="errorCode">The stable code of the not-found error.</param>
    /// <returns>True when the result failed with only the given code.</returns>
    internal static bool IsNotFound(Result result, string errorCode)
    {
        return result.IsFailure && result.Errors.All(error => error.Code == errorCode);
    }

    /// <summary>
    /// Determines whether a failed result carries nothing but the given stable
    /// error code, meaning the addressed entity does not exist.
    /// </summary>
    /// <param name="result">The result to inspect.</param>
    /// <param name="errorCode">The stable code of the not-found error.</param>
    /// <typeparam name="T">The type of the value the result would carry.</typeparam>
    /// <returns>True when the result failed with only the given code.</returns>
    internal static bool IsNotFound<T>(Result<T> result, string errorCode)
    {
        return result.IsFailure && result.Errors.All(error => error.Code == errorCode);
    }

    private static IResult ToProblem(IReadOnlyList<Error> errors)
    {
        string detail = string.Join(
            "\n",
            errors.Select(error => $"{error.Code}: {error.Description}"));

        return TypedResults.Problem(
            detail,
            statusCode: StatusCodes.Status400BadRequest,
            title: "Validation failed");
    }
}
