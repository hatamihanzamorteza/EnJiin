using GameStudio.Desktop.Startup;
using Xunit;

namespace GameStudio.Desktop.Tests;

public sealed class StartupPipelineTests
{
    private sealed record FakeStep(string Name, StartupStepResult Result) : IStartupStep
    {
        public int RunCount;

        public Task<StartupStepResult> RunAsync(StartupContext context)
        {
            RunCount++;
            return Task.FromResult(Result);
        }
    }

    [Fact]
    public async Task Steps_run_in_registration_order()
    {
        var steps = new[]
        {
            new FakeStep("one", StartupStepResult.Success),
            new FakeStep("two", StartupStepResult.Success),
            new FakeStep("three", StartupStepResult.Success),
        };
        var pipeline = new StartupPipeline(steps);
        var observed = new List<string>();

        var result = await pipeline.RunAsync(new StartupContext(), (index, name) => observed.Add(name));

        Assert.True(result.Succeeded);
        Assert.Equal(["one", "two", "three"], observed);
        Assert.All(steps, step => Assert.Equal(1, step.RunCount));
    }

    [Fact]
    public async Task A_failing_step_stops_the_pipeline()
    {
        var failing = new FakeStep("two", StartupStepResult.Failure("boom"));
        var later = new FakeStep("three", StartupStepResult.Success);
        var pipeline = new StartupPipeline([
            new FakeStep("one", StartupStepResult.Success),
            failing,
            later,
        ]);

        var result = await pipeline.RunAsync(new StartupContext());

        Assert.False(result.Succeeded);
        Assert.Equal("two", result.FailedStep);
        Assert.Equal("boom", result.Failure?.FailureMessage);
        Assert.Equal(0, later.RunCount);
    }

    [Fact]
    public async Task A_throwing_step_is_captured_as_a_failure()
    {
        var throwing = new ThrowingStep();
        var pipeline = new StartupPipeline([throwing]);

        var result = await pipeline.RunAsync(new StartupContext());

        Assert.False(result.Succeeded);
        Assert.Equal("explodes", result.FailedStep);
        Assert.NotNull(result.Failure?.Exception);

        Assert.Contains("kaboom", result.Failure?.FailureMessage);
    }

    private sealed class ThrowingStep : IStartupStep
    {
        public string Name => "explodes";

        public Task<StartupStepResult> RunAsync(StartupContext context)
        {
            throw new InvalidOperationException("kaboom");
        }
    }
}
