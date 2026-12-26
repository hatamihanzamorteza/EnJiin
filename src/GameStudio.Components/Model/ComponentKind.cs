namespace GameStudio.Components.Model;

/// <summary>
/// The lifecycle class of a component. The kind decides how a component
/// is detected, started and kept healthy; it never changes the
/// acquisition pipeline, which is identical for every kind.
/// </summary>
public enum ComponentKind
{
    /// <summary>A runtime the application executes inside or alongside (for example a database engine is not this; a .NET runtime is).</summary>
    Runtime,

    /// <summary>A long-running local service the application starts and stops (for example a PostgreSQL cluster).</summary>
    Service,

    /// <summary>A command-line tool invoked on demand (for example pg_dump).</summary>
    Tool,

    /// <summary>A model file consumed at runtime.</summary>
    Model,

    /// <summary>A data bundle consumed at runtime.</summary>
    Data,
}
