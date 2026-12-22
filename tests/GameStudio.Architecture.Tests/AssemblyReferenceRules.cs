using System.Reflection;
using Xunit;

namespace GameStudio.Architecture.Tests;

/// <summary>
/// Rules that NetArchTest's type-graph checks cannot express: package-level
/// bans (no UI/ORM/hosting frameworks inside the inner rings), the
/// base-class-library-only constraint on GameStudio.Platform, and a
/// completeness check that every shipped assembly is anchored by some rule
/// in this suite. All three walk the compiled assembly references.
/// </summary>
public sealed class AssemblyReferenceRules
{
    private const string SolutionPrefix = "GameStudio";

    /// <summary>
    /// Assemblies that must be inspectable by this suite. A new project
    /// that is not added here fails <see cref="Every_shipped_assembly_is_anchored"/>.
    /// </summary>
    private static readonly string[] AnchoredAssemblies =
    [
        "GameStudio.Api",
        "GameStudio.Application",
        "GameStudio.Components",
        "GameStudio.Contracts",
        "GameStudio.Desktop",
        "GameStudio.Domain",
        "GameStudio.Infrastructure",
        "GameStudio.Persistence",
        "GameStudio.Platform",
        "GameStudio.SharedKernel",
        "GameStudio.UI",
        "GameStudio.CatalogBuilder",
        "GameStudio.CatalogSigner",
        "GameStudio.FakeFeed",
        "GameStudio.TemplateValidator",
    ];

    /// <summary>Framework families that must never appear in the inner rings.</summary>
    private static readonly string[] BannedFrameworkPrefixes =
    [
        "Avalonia",
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
        "Microsoft.AspNetCore",
    ];

    public static TheoryData<string> InnerRingAssemblies => new()
    {
        "GameStudio.Domain",
        "GameStudio.SharedKernel",
    };

    [Theory]
    [MemberData(nameof(InnerRingAssemblies))]
    public void Inner_rings_do_not_reference_frameworks(string assemblyName)
    {
        // Microsoft.Extensions.* is also banned here: the domain and the
        // shared kernel define their own abstractions and stay dependency-
        // free (docs/architecture.md: "no EF, no IO, no Avalonia, no
        // ASP.NET types").
        string[] banned = [.. BannedFrameworkPrefixes, "Microsoft.Extensions"];

        string[] offenders = Load(assemblyName).GetReferencedAssemblies()
            .Select(name => name.Name!)
            .Where(name => banned.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        Assert.True(offenders.Length == 0,
            $"{assemblyName} references {string.Join(", ", offenders)}. " +
            "The domain and shared kernel must stay free of framework references.");
    }

    [Fact]
    public void Application_does_not_reference_ui_orm_or_hosting_frameworks()
    {
        // Application uses the Microsoft.Extensions abstraction packages
        // (DI, logging) by design; everything on the ban list is a leak.
        string[] offenders = Load("GameStudio.Application").GetReferencedAssemblies()
            .Select(name => name.Name!)
            .Where(name => BannedFrameworkPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        Assert.True(offenders.Length == 0,
            $"GameStudio.Application references {string.Join(", ", offenders)}. " +
            "Use cases must not know about UI, ORM or hosting frameworks.");
    }

    [Fact]
    public void Only_the_velopack_adapters_reference_velopack()
    {
        // The update subsystem is a port (IUpdateService) in Application;
        // Velopack's types may only appear in the Infrastructure adapter
        // and in the Desktop entry point (VelopackApp hook). Everything
        // else - especially UI, which renders the banner - stays free of
        // it, so the update framework can be replaced behind the port.
        string[] offenders = NonVelopackAssemblies
            .Where(name => Load(name).GetReferencedAssemblies()
                .Any(reference => reference.Name == "Velopack"))
            .ToArray();

        Assert.True(offenders.Length == 0,
            $"{string.Join(", ", offenders)} reference(s) Velopack. " +
            "Velopack belongs only in the Infrastructure adapter and the " +
            "Desktop entry point; everything else uses IUpdateService.");
    }

    private static readonly string[] NonVelopackAssemblies =
    [
        "GameStudio.Application",
        "GameStudio.Components",
        "GameStudio.Contracts",
        "GameStudio.Domain",
        "GameStudio.Persistence",
        "GameStudio.Platform",
        "GameStudio.SharedKernel",
        "GameStudio.UI",
    ];

    [Fact]
    public void Platform_references_only_the_base_class_library()
    {
        // GameStudio.Platform is the trustworthy bottom layer of the
        // component subsystem (storage, locks, processes, secrets). It must
        // stay free of third-party packages and of every GameStudio
        // project, so that nothing can pull a dependency through it.
        string[] offenders = Load("GameStudio.Platform").GetReferencedAssemblies()
            .Select(name => name.Name!)
            .Where(name => !IsBaseClassLibrary(name))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        Assert.True(offenders.Length == 0,
            $"GameStudio.Platform references {string.Join(", ", offenders)}. " +
            "Platform is only allowed to use the base class library " +
            "(System.*, netstandard). Third-party packages belong in adapters.");
    }

    [Fact]
    public void Components_references_only_platform_and_the_base_class_library()
    {
        // The component subsystem decides which downloads are trustworthy,
        // so it is only allowed to depend on GameStudio.Platform (itself
        // BCL-only) and the BCL. In particular, no Microsoft.Extensions
        // packages and no GameStudio project above Platform.
        string[] offenders = Load("GameStudio.Components").GetReferencedAssemblies()
            .Select(name => name.Name!)
            .Where(name => !IsBaseClassLibrary(name) && name != "GameStudio.Platform")
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        Assert.True(offenders.Length == 0,
            $"GameStudio.Components references {string.Join(", ", offenders)}. " +
            "Components may only depend on GameStudio.Platform and the base " +
            "class library; its dependency surface must stay auditable.");
    }

    [Fact]
    public void Every_shipped_assembly_is_anchored()
    {
        string[] shipped = Directory.GetFiles(AppContext.BaseDirectory, "*.dll")
            .Select(file => Path.GetFileNameWithoutExtension(file) ?? string.Empty)
            .Where(name => name.StartsWith(SolutionPrefix, StringComparison.Ordinal))
            .Where(name => name != "GameStudio.Architecture.Tests")
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        string[] unanchored = shipped
            .Where(name => !AnchoredAssemblies.Contains(name, StringComparer.Ordinal))
            .ToArray();

        Assert.True(unanchored.Length == 0,
            $"No architecture rule covers {string.Join(", ", unanchored)}. " +
            "Every shipped assembly must appear in AnchoredAssemblies " +
            "(and in a rule) before it can ship.");
    }

    private static bool IsBaseClassLibrary(string assemblyName)
    {
        return assemblyName.StartsWith("System.", StringComparison.Ordinal)
            || assemblyName == "netstandard"
            || assemblyName == "System";
    }

    private static Assembly Load(string assemblyName)
    {
        return Assembly.Load(new AssemblyName(assemblyName));
    }
}
