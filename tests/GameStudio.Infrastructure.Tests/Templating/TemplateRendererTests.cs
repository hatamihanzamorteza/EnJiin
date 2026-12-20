using Xunit;
namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// Tests of the template renderer token replacement and whitespace rules.
/// </summary>
public sealed class TemplateRendererTests
{
    [Fact]
    public void Render_ReplacesAllKnownTokens()
    {
        var tokens = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["CharacterName"] = "Aria",
            ["CharacterRole"] = "Protagonist",
        };

        string result = TemplateRenderer.Render(
            "Name: {{CharacterName}}\nRole: {{ CharacterRole }}!",
            tokens);

        Assert.Equal("Name: Aria\nRole: Protagonist!", result);
    }

    [Fact]
    public void Render_LeavesUnknownTokensUntouched()
    {
        var tokens = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Name"] = "Aria",
        };

        string result = TemplateRenderer.Render("{{Name}} and {{UnknownToken}}", tokens);

        Assert.Equal("Aria and {{UnknownToken}}", result);
    }

    [Fact]
    public void Render_CollapsesExcessBlankLines()
    {
        var tokens = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["First"] = "alpha",
            ["Second"] = "beta",
        };

        string result = TemplateRenderer.Render("{{First}}\n\n\n\n\n{{Second}}", tokens);

        Assert.Equal("alpha\n\n\nbeta", result);
    }
}
