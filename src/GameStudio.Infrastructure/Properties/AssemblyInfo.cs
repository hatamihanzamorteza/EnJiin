using System.Runtime.CompilerServices;

// Exposes the internal template rendering helpers to the test project so the
// renderer and its token factories can be tested directly.
[assembly: InternalsVisibleTo("GameStudio.Infrastructure.Tests")]
