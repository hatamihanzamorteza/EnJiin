using GameStudio.SharedKernel;
using Xunit;

namespace GameStudio.Domain.Tests;

public class GameProjectTests
{
    private static readonly DateTimeOffset Timestamp = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LaterTimestamp = new(2026, 2, 1, 12, 0, 0, TimeSpan.Zero);

    private static GameProject CreateProject(
        string? name = null,
        string? slug = null,
        string? description = null,
        IReadOnlyCollection<Platform>? targetPlatforms = null)
    {
        return GameProject.Create(
            name ?? "My Game",
            slug ?? "my-game",
            description ?? "A dark fantasy roleplaying game.",
            GameGenre.Rpg,
            GameScale.Medium,
            GameEngine.Unity,
            CameraPerspective.ThirdPerson,
            MultiplayerMode.None,
            DevelopmentComplexity.Medium,
            VisualStyle.Stylized,
            "Teenagers and adults",
            "1080p at 60 FPS",
            targetPlatforms ?? [Platform.Windows, Platform.Linux],
            "founder",
            Timestamp);
    }

    [Fact]
    public void Create_ValidInput_RaisesGameProjectCreatedDomainEvent()
    {
        DateTimeOffset before = DateTimeOffset.UtcNow;

        GameProject project = CreateProject();

        DateTimeOffset after = DateTimeOffset.UtcNow;

        GameProjectCreatedDomainEvent created = Assert.IsType<GameProjectCreatedDomainEvent>(
            Assert.Single(project.DomainEvents));

        Assert.Equal(project.Id, created.ProjectId);
        Assert.Equal("My Game", created.Name);
        Assert.Equal("my-game", created.Slug);
        Assert.InRange(created.OccurredOnUtc, before, after);
    }

    [Fact]
    public void Create_ValidInput_SetsAllFields()
    {
        GameProject project = CreateProject();

        Assert.NotEqual(Guid.Empty, project.Id);
        Assert.Equal("My Game", project.Name);
        Assert.Equal("my-game", project.Slug.Value);
        Assert.Equal("A dark fantasy roleplaying game.", project.Description);
        Assert.Equal(GameGenre.Rpg, project.Genre);
        Assert.Equal(GameScale.Medium, project.Scale);
        Assert.Equal(GameEngine.Unity, project.Engine);
        Assert.Equal(CameraPerspective.ThirdPerson, project.Perspective);
        Assert.Equal(MultiplayerMode.None, project.Multiplayer);
        Assert.Equal(DevelopmentComplexity.Medium, project.Complexity);
        Assert.Equal(VisualStyle.Stylized, project.VisualStyle);
        Assert.Equal("Teenagers and adults", project.TargetAudience);
        Assert.Equal("1080p at 60 FPS", project.TargetPerformance);
        Assert.Equal(2, project.TargetPlatforms.Count);
        Assert.Contains(Platform.Windows, project.TargetPlatforms);
        Assert.Contains(Platform.Linux, project.TargetPlatforms);
    }

    [Fact]
    public void Create_ValidInput_SetsAuditFields()
    {
        GameProject project = CreateProject();

        Assert.Equal(Timestamp, project.CreatedUtc);
        Assert.Equal("founder", project.CreatedBy);
        Assert.Equal(Timestamp, project.ModifiedUtc);
        Assert.Equal("founder", project.ModifiedBy);
        Assert.False(project.IsDeleted);
        Assert.Null(project.DeletedUtc);
    }

    [Fact]
    public void Create_EmptyName_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => CreateProject(name: "   "));
    }

    [Fact]
    public void Create_NameExceedingMaxLength_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => CreateProject(name: new string('n', 101)));
    }

    [Theory]
    [InlineData("My Slug")]
    [InlineData("my_game")]
    [InlineData("Aaa")]
    [InlineData("a--")]
    [InlineData("")]
    public void Create_InvalidSlug_ThrowsDomainException(string slug)
    {
        Assert.Throws<DomainException>(() => CreateProject(slug: slug));
    }

    [Fact]
    public void Create_EmptyTargetPlatforms_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => CreateProject(targetPlatforms: []));
    }

    [Fact]
    public void Create_ValidInput_ExposesTargetPlatformsAsReadOnlyView()
    {
        GameProject project = CreateProject();

        IReadOnlyCollection<Platform> platforms = project.TargetPlatforms;

        Assert.Equal(2, platforms.Count);
        Assert.Contains(Platform.Windows, platforms);
        Assert.Contains(Platform.Linux, platforms);
    }

    [Fact]
    public void Create_ValidInput_StoresTargetPlatformsIndependentlyFromCaller()
    {
        var platforms = new List<Platform> { Platform.Windows, Platform.Linux };

        GameProject project = CreateProject(targetPlatforms: platforms);

        platforms.Clear();

        Assert.Equal(2, project.TargetPlatforms.Count);
    }

    [Fact]
    public void UpdateBasics_ValidInput_UpdatesFieldsAndAudit()
    {
        GameProject project = CreateProject();

        project.UpdateBasics(
            "New Name",
            "A brighter fantasy game.",
            GameGenre.Strategy,
            GameScale.Large,
            "Adults",
            "tester",
            LaterTimestamp);

        Assert.Equal("New Name", project.Name);
        Assert.Equal("A brighter fantasy game.", project.Description);
        Assert.Equal(GameGenre.Strategy, project.Genre);
        Assert.Equal(GameScale.Large, project.Scale);
        Assert.Equal("Adults", project.TargetAudience);
        Assert.Equal("tester", project.ModifiedBy);
        Assert.Equal(LaterTimestamp, project.ModifiedUtc);
        Assert.Equal(Timestamp, project.CreatedUtc);
        Assert.Equal("founder", project.CreatedBy);
    }

    [Fact]
    public void UpdateBasics_EmptyName_ThrowsDomainException()
    {
        GameProject project = CreateProject();

        Assert.Throws<DomainException>(() => project.UpdateBasics(
            "   ",
            "Description.",
            GameGenre.Rpg,
            GameScale.Medium,
            "Audience",
            "tester",
            LaterTimestamp));
    }

    [Fact]
    public void UpdateTechnical_ValidInput_UpdatesTechnicalFieldsAndAudit()
    {
        GameProject project = CreateProject();

        project.UpdateTechnical(
            GameEngine.UnrealEngine,
            CameraPerspective.FirstPerson,
            MultiplayerMode.Cooperative,
            DevelopmentComplexity.VeryHigh,
            VisualStyle.PixelArt,
            "1440p at 120 FPS",
            [Platform.PlayStation],
            "engineer",
            LaterTimestamp);

        Assert.Equal(GameEngine.UnrealEngine, project.Engine);
        Assert.Equal(CameraPerspective.FirstPerson, project.Perspective);
        Assert.Equal(MultiplayerMode.Cooperative, project.Multiplayer);
        Assert.Equal(DevelopmentComplexity.VeryHigh, project.Complexity);
        Assert.Equal(VisualStyle.PixelArt, project.VisualStyle);
        Assert.Equal("1440p at 120 FPS", project.TargetPerformance);
        Assert.Single(project.TargetPlatforms, Platform.PlayStation);
        Assert.Equal("engineer", project.ModifiedBy);
        Assert.Equal(LaterTimestamp, project.ModifiedUtc);
        Assert.Equal(Timestamp, project.CreatedUtc);
    }

    [Fact]
    public void UpdateTechnical_EmptyTargetPlatforms_ThrowsDomainException()
    {
        GameProject project = CreateProject();

        Assert.Throws<DomainException>(() => project.UpdateTechnical(
            GameEngine.Unity,
            CameraPerspective.ThirdPerson,
            MultiplayerMode.None,
            DevelopmentComplexity.Medium,
            VisualStyle.Stylized,
            "1080p at 60 FPS",
            [],
            "engineer",
            LaterTimestamp));
    }

    [Fact]
    public void AddTargetPlatform_NewPlatform_AddsPlatform()
    {
        GameProject project = CreateProject();

        project.AddTargetPlatform(Platform.PlayStation);

        Assert.Equal(3, project.TargetPlatforms.Count);
        Assert.Contains(Platform.PlayStation, project.TargetPlatforms);
    }

    [Fact]
    public void AddTargetPlatform_AlreadyTargetedPlatform_IgnoresDuplicate()
    {
        GameProject project = CreateProject();

        project.AddTargetPlatform(Platform.Windows);

        Assert.Equal(2, project.TargetPlatforms.Count);
    }

    [Fact]
    public void RemoveTargetPlatform_ExistingPlatform_RemovesPlatform()
    {
        GameProject project = CreateProject();

        project.RemoveTargetPlatform(Platform.Windows);

        Assert.Single(project.TargetPlatforms, Platform.Linux);
    }

    [Fact]
    public void Archive_ValidInput_SetsDeletedStateAndAudit()
    {
        GameProject project = CreateProject();

        project.Archive("admin", LaterTimestamp);

        Assert.True(project.IsDeleted);
        Assert.Equal(LaterTimestamp, project.DeletedUtc);
        Assert.Equal("admin", project.ModifiedBy);
        Assert.Equal(LaterTimestamp, project.ModifiedUtc);
    }

    [Fact]
    public void Restore_ArchivedProject_ClearsDeletedStateAndAudit()
    {
        GameProject project = CreateProject();
        project.Archive("admin", LaterTimestamp);

        project.Restore("owner", Timestamp);

        Assert.False(project.IsDeleted);
        Assert.Null(project.DeletedUtc);
        Assert.Equal("owner", project.ModifiedBy);
        Assert.Equal(Timestamp, project.ModifiedUtc);
    }
}
