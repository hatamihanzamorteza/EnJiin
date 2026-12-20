using GameStudio.SharedKernel;
using Xunit;

namespace GameStudio.Application.Tests;

/// <summary>
/// Assertion helpers for <see cref="Result"/> and <see cref="Result{T}"/>.
/// </summary>
internal static class ResultAssert
{
    /// <summary>
    /// Asserts that the result failed and carries an error with the given
    /// stable code.
    /// </summary>
    /// <param name="result">The result to inspect.</param>
    /// <param name="expectedCode">The stable error code that must be present.</param>
    internal static void FailedWithError(Result result, string expectedCode)
    {
        Assert.True(result.IsFailure);
        Assert.Contains(result.Errors, error => error.Code == expectedCode);
    }

    /// <summary>
    /// Asserts that the result failed and carries an error with the given
    /// stable code.
    /// </summary>
    /// <typeparam name="T">The type of the produced value.</typeparam>
    /// <param name="result">The result to inspect.</param>
    /// <param name="expectedCode">The stable error code that must be present.</param>
    internal static void FailedWithError<T>(Result<T> result, string expectedCode)
    {
        Assert.True(result.IsFailure);
        Assert.Contains(result.Errors, error => error.Code == expectedCode);
    }
}
