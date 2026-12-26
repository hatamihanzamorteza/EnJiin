using System.Runtime.CompilerServices;

// The desktop tests exercise the internal startup pieces (the merged
// component paths) that are not part of the public API surface.

[assembly: InternalsVisibleTo("GameStudio.Desktop.Tests")]
