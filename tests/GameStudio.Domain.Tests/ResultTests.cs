using GameStudio.SharedKernel;
using Xunit;

namespace GameStudio.Domain.Tests;

public class ResultTests
{
    [Fact]
    public void Success_ReturnsSuccessfulResultWithoutErrors()
    {
        Result result = Result.Success();

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void Failure_SingleError_ReturnsFailedResultWithThatError()
    {
        Result result = Result.Failure(new Error("Project.NameRequired", "Name is required."));

        Assert.True(result.IsFailure);
        Assert.False(result.IsSuccess);
        Error error = Assert.Single(result.Errors);
        Assert.Equal("Project.NameRequired", error.Code);
        Assert.Equal("Name is required.", error.Description);
    }

    [Fact]
    public void Failure_MultipleErrors_ContainsAllErrorsInOrder()
    {
        Error first = new("First", "First failure.");
        Error second = new("Second", "Second failure.");

        Result result = Result.Failure(first, second);

        Assert.Equal(new[] { first, second }, result.Errors);
    }

    [Fact]
    public void Failure_NoErrors_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => Result.Failure());
    }

    [Fact]
    public void Failure_EmptyErrorArray_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => Result.Failure(Array.Empty<Error>()));
    }

    [Fact]
    public void Failure_EmptyErrorEnumerable_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => Result.Failure(Enumerable.Empty<Error>()));
    }

    [Fact]
    public void ResultOfT_Success_ExposesValueWithoutErrors()
    {
        Result<string> result = Result<string>.Success("value");

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Equal("value", result.Value);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void ResultOfT_Failure_ThrowsWhenValueAccessed()
    {
        Result<string> result = Result<string>.Failure(new Error("Project.NameRequired", "Name is required."));

        Assert.True(result.IsFailure);
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void ResultOfT_Failure_ContainsErrors()
    {
        Result<string> result = Result<string>.Failure(
            new Error("First", "First failure."),
            new Error("Second", "Second failure."));

        Assert.Equal(2, result.Errors.Count);
    }

    [Fact]
    public void ResultOfT_Failure_NoErrors_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => Result<string>.Failure());
    }
}
