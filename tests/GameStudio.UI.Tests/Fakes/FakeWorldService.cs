using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.SharedKernel;

namespace GameStudio.UI.Tests;

/// <summary>
/// In-memory implementation of <see cref="IWorldService"/> that records the
/// creation command and can be configured to fail.
/// </summary>
internal sealed class FakeWorldService : IWorldService
{
    private readonly Error? _createError;

    /// <summary>
    /// Initializes a new instance of the <see cref="FakeWorldService"/> class.
    /// </summary>
    /// <param name="createError">The error creations fail with, or null for success.</param>
    public FakeWorldService(Error? createError = null)
    {
        _createError = createError;
    }

    /// <summary>Gets the world entries returned by queries; seeded by tests.</summary>
    public List<WorldEntryDto> Entries { get; } = [];

    /// <summary>Gets the project identifier the last creation targeted, or null.</summary>
    public Guid? ReceivedCreateProjectId { get; private set; }

    /// <summary>Gets the world entry command the service received last, or null.</summary>
    public CreateWorldEntryCommand? ReceivedCreateCommand { get; private set; }

    /// <inheritdoc />
    public Task<Result<WorldEntryDto>> CreateWorldEntryAsync(Guid projectId, CreateWorldEntryCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        ReceivedCreateProjectId = projectId;
        ReceivedCreateCommand = command;

        if (_createError is not null)
        {
            return Task.FromResult(Result<WorldEntryDto>.Failure(_createError));
        }

        WorldEntryDto entry = new(
            Guid.NewGuid(),
            projectId,
            command.Kind,
            command.Name,
            Slug.Generate(command.Name),
            command.Summary,
            TestDtos.Now,
            TestDtos.Now,
            IsArchived: false);
        Entries.Add(entry);

        return Task.FromResult(Result<WorldEntryDto>.Success(entry));
    }

    /// <inheritdoc />
    public Task<Result<WorldEntryDto>> UpdateWorldEntryAsync(Guid entryId, UpdateWorldEntryCommand command, CancellationToken cancellationToken)
    {
        WorldEntryDto? entry = Entries.FirstOrDefault(candidate => candidate.Id == entryId);

        return Task.FromResult(entry is null
            ? Result<WorldEntryDto>.Failure(new Error("World.EntryNotFound", "The world entry does not exist."))
            : Result<WorldEntryDto>.Success(entry));
    }

    /// <inheritdoc />
    public Task<Result> ArchiveWorldEntryAsync(Guid entryId, CancellationToken cancellationToken)
    {
        WorldEntryDto? entry = Entries.FirstOrDefault(candidate => candidate.Id == entryId);
        if (entry is null)
        {
            return Task.FromResult(Result.Failure(new Error("World.EntryNotFound", "The world entry does not exist.")));
        }

        Entries.Remove(entry);

        return Task.FromResult(Result.Success());
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<WorldEntryDto>> ListWorldEntriesAsync(Guid projectId, WorldEntryKind? kind, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<WorldEntryDto>>(
            [.. Entries
                .Where(entry => entry.ProjectId == projectId)
                .Where(entry => kind is null || entry.Kind == kind)]);
    }

    /// <inheritdoc />
    public Task<WorldEntryDto?> GetWorldEntryAsync(Guid entryId, CancellationToken cancellationToken)
    {
        return Task.FromResult(Entries.FirstOrDefault(candidate => candidate.Id == entryId));
    }
}
