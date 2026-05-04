namespace Recordiner.Core.Models;

public sealed record RecordingArtifact(string Label, string FilePath, long SizeBytes);

public sealed record RecordingResult(
    DateTime StartedAtLocal,
    DateTime EndedAtLocal,
    TimeSpan Duration,
    IReadOnlyList<RecordingArtifact> Artifacts,
    string? ErrorMessage = null)
{
    public bool Success => ErrorMessage is null;
}
