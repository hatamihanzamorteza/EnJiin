using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.Infrastructure;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// Tests of the template provider: pack matching, pack loading validation
/// and markdown template loading.
/// </summary>
public sealed class TemplateProviderTests : IDisposable
{
    private readonly TemplateFixture _fixture = new();

    [Fact]
    public void FindPack_PrefersGenreAndScaleMatch()
    {
        TemplateProvider provider = _fixture.CreateProvider();

        TemplatePack? pack = provider.FindPack(new TemplateSelection(GameGenre.Rpg, GameScale.Aaa));

        Assert.NotNull(pack);
        Assert.Equal("fantasy-rpg-aaa", pack.Id);
    }

    [Fact]
    public void FindPack_FallsBackToWildcardBase()
    {
        TemplateProvider provider = _fixture.CreateProvider();

        TemplatePack? pack = provider.FindPack(new TemplateSelection(GameGenre.Horror, GameScale.SmallIndie));

        Assert.NotNull(pack);
        Assert.Equal("base", pack.Id);
    }

    [Fact]
    public void FindPack_GenreOnlyBeatsScaleOnly()
    {
        TemplateProvider provider = _fixture.CreateProvider();

        TemplatePack? pack = provider.FindPack(new TemplateSelection(GameGenre.Strategy, GameScale.Aaa));

        Assert.NotNull(pack);
        Assert.Equal("genre-only", pack.Id);
    }

    [Fact]
    public void GetMarkdownTemplate_MissingTemplate_ThrowsTemplateException()
    {
        TemplateProvider provider = _fixture.CreateProvider();

        Assert.Throws<TemplateException>(() => provider.GetMarkdownTemplate("missing_template"));
    }

    [Fact]
    public void LoadPacks_InvalidJson_ThrowsTemplateException()
    {
        File.WriteAllText(Path.Combine(_fixture.PacksDirectory, "broken.json"), "{ not valid json");
        TemplateProvider provider = _fixture.CreateProvider();

        Assert.Throws<TemplateException>(() => provider.ListPacks());
    }

    [Fact]
    public void LoadPacks_PackFileWithParentTraversal_ThrowsTemplateException()
    {
        File.WriteAllText(
            Path.Combine(_fixture.PacksDirectory, "evil.json"),
            """{"id":"evil","name":"Evil","match":{},"files":[{"path":"../escape.md","template":"architecture"}]}""");
        TemplateProvider provider = _fixture.CreateProvider();

        Assert.Throws<TemplateException>(() => provider.ListPacks());
    }

    [Fact]
    public void ListPacks_ReturnsAllSorted()
    {
        TemplateProvider provider = _fixture.CreateProvider();

        IReadOnlyList<TemplatePack> packs = provider.ListPacks();

        Assert.Equal(
            new[] { "base", "fantasy-rpg-aaa", "genre-only", "scale-only" },
            packs.Select(pack => pack.Id).ToArray());
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _fixture.Dispose();
    }
}
