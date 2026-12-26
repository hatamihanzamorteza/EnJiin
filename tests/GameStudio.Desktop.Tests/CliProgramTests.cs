using GameStudio.Desktop;
using GameStudio.Desktop.Cli;
using Xunit;

namespace GameStudio.Desktop.Tests;

/// <summary>
/// The command-line surface: which argument shapes run headlessly,
/// which start the GUI, and how the run modifiers parse.
/// </summary>
public class CliProgramTests
{
    [Theory]
    [InlineData("")]
    [InlineData("somefile.enjiin")]
    [InlineData("--offline")]
    public void Non_command_arguments_start_the_gui(string args)
    {
        var split = args.Length == 0 ? [] : args.Split(' ');
        Assert.Null(CliProgram.TryHandle(split));
    }

    [Fact]
    public void The_component_subcommands_are_recognized()
    {
        Assert.NotNull(CliProgram.TryHandle(["components", "list"]));
        Assert.NotNull(CliProgram.TryHandle(["components", "verify", "postgresql"]));
        Assert.NotNull(CliProgram.TryHandle(["components", "install"]));
        Assert.NotNull(CliProgram.TryHandle(["components", "gc"]));
        Assert.NotNull(CliProgram.TryHandle(["diagnose"]));
    }

    [Theory]
    [InlineData(new string[] { "update" }, 2)]
    [InlineData(new string[] { "update", "nonsense" }, 2)]
    [InlineData(new string[] { "update", "check", "--channel", "wrong" }, 2)]
    [InlineData(new string[] { "update", "check", "--unexpected" }, 2)]
    public void Malformed_update_commands_print_usage_before_anything_runs(string[] args, int expected)
    {
        // Usage errors are refused before a single service is built,
        // so an invalid invocation never touches the machine. Valid
        // invocations are exercised by the e2e workflow, not here.
        Assert.Equal(expected, CliProgram.TryHandle(args));
    }

    [Theory]
    [InlineData(new string[] { "components" }, 2)]
    [InlineData(new string[] { "components", "nonsense" }, 2)]
    [InlineData(new string[] { "components", "import", "postgresql" }, 2)]
    public void Malformed_commands_print_usage_and_fail(string[] args, int expected)
    {
        Assert.Equal(expected, CliProgram.TryHandle(args));
    }

    [Fact]
    public void Launch_options_parse_the_run_modifiers()
    {
        var none = LaunchOptions.Parse([]);
        Assert.False(none.AcceptDefaultsSilently);
        Assert.False(none.Offline);

        var unattended = LaunchOptions.Parse(["--first-run", "--accept-defaults"]);
        Assert.True(unattended.AcceptDefaultsSilently);

        var offline = LaunchOptions.Parse(["--offline"]);
        Assert.True(offline.Offline);
    }
}
