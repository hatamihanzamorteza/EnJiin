using GameStudio.Api;
using GameStudio.Application;
using GameStudio.Contracts;
using GameStudio.Domain;
using GameStudio.Infrastructure;
using GameStudio.Persistence;
using GameStudio.SharedKernel;
using GameStudio.UI.ViewModels;
using NetArchTest.Rules;
using Xunit;

namespace GameStudio.Architecture.Tests;

/// <summary>
/// Dependency rules of the Clean Architecture. Every rule encodes the
/// allowed references of one layer; a violation fails the build, because
/// an outward-pointing reference is always a mistake introduced after the
/// fact, not a design decision.
/// </summary>
public sealed class LayerDependencyTests
{
    private const string Application = "GameStudio.Application";
    private const string Infrastructure = "GameStudio.Infrastructure";
    private const string Persistence = "GameStudio.Persistence";
    private const string Ui = "GameStudio.UI";
    private const string Api = "GameStudio.Api";
    private const string Desktop = "GameStudio.Desktop";

    private static void AssertPasses(TestResult result)
    {
        var failing = result.FailingTypeNames ?? [];
        Assert.True(result.IsSuccessful,
            "Layer dependency violation. Failing types: " + string.Join(", ", failing));
    }

    [Fact]
    public void Domain_has_no_outward_dependencies()
    {
        var result = Types.InAssembly(typeof(GameProject).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(Application, Infrastructure, Persistence, Ui, Api, Desktop)
            .GetResult();

        AssertPasses(result);
    }

    [Fact]
    public void SharedKernel_has_no_outward_dependencies()
    {
        var result = Types.InAssembly(typeof(Entity).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(Application, Infrastructure, Persistence, Ui, Api, Desktop)
            .GetResult();

        AssertPasses(result);
    }

    [Fact]
    public void Application_only_depends_on_domain_and_shared_kernel_and_contracts()
    {
        var result = Types.InAssembly(typeof(IUnitOfWork).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(Infrastructure, Persistence, Ui, Api, Desktop)
            .GetResult();

        AssertPasses(result);
    }

    [Fact]
    public void Contracts_only_depends_on_domain_and_shared_kernel()
    {
        var result = Types.InAssembly(typeof(ProjectResponse).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(Application, Infrastructure, Persistence, Ui, Api, Desktop)
            .GetResult();

        AssertPasses(result);
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_persistence_or_ui()
    {
        var result = Types.InAssembly(typeof(LocalFileStorage).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(Persistence, Ui, Api, Desktop)
            .GetResult();

        AssertPasses(result);
    }

    [Fact]
    public void Persistence_does_not_depend_on_infrastructure_or_ui()
    {
        var result = Types.InAssembly(typeof(GameStudioDbContext).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(Infrastructure, Ui, Api, Desktop)
            .GetResult();

        AssertPasses(result);
    }

    [Fact]
    public void Ui_does_not_depend_on_infrastructure_or_persistence()
    {
        var result = Types.InAssembly(typeof(MainWindowViewModel).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(Infrastructure, Persistence, Api, Desktop)
            .GetResult();

        AssertPasses(result);
    }

    [Fact]
    public void Composition_roots_are_never_referenced()
    {
        foreach (var assembly in new[]
        {
            typeof(GameProject).Assembly,
            typeof(Entity).Assembly,
            typeof(IUnitOfWork).Assembly,
            typeof(ProjectResponse).Assembly,
            typeof(LocalFileStorage).Assembly,
            typeof(GameStudioDbContext).Assembly,
            typeof(MainWindowViewModel).Assembly,
        })
        {
            var result = Types.InAssembly(assembly)
                .ShouldNot()
                .HaveDependencyOnAny(Api, Desktop)
                .GetResult();

            AssertPasses(result);
        }
    }
}
