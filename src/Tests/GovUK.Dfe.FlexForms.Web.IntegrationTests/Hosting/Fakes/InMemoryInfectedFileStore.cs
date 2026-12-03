using System.Collections.Concurrent;
using GovUK.Dfe.FlexForms.Application.Interfaces;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting.Fakes;

/// <summary>Infected-file markers that the scan-result consumer would otherwise keep in Redis.</summary>
public sealed class InMemoryInfectedFileStore : IInfectedFileStore
{
    private readonly ConcurrentDictionary<Guid, byte> _fileIds = new();
    private readonly ConcurrentDictionary<string, byte> _fileNames = new(StringComparer.Ordinal);

    public void MarkInfected(Guid fileId) => _fileIds[fileId] = 0;

    public void MarkInfected(string applicationId, string originalFileName) => _fileNames[Key(applicationId, originalFileName)] = 0;

    public bool IsFileInfected(Guid fileId) => _fileIds.ContainsKey(fileId);

    public bool IsFileNameInfected(string applicationId, string originalFileName)
        => _fileNames.ContainsKey(Key(applicationId, originalFileName));

    public IReadOnlySet<Guid> FindInfectedFiles(string? applicationId, IReadOnlyCollection<InfectedFileCandidate> files)
        => files
            .Where(f => IsFileInfected(f.FileId)
                        || (applicationId is not null
                            && f.OriginalFileName is not null
                            && IsFileNameInfected(applicationId, f.OriginalFileName)))
            .Select(f => f.FileId)
            .ToHashSet();

    private static string Key(string applicationId, string originalFileName) => $"{applicationId}:{originalFileName}";
}
