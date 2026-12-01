namespace GitManager.Models;

public sealed record DiffRow(string BeforeNumber, string Before, string AfterNumber, string After, bool Removed = false, bool Added = false);

public sealed record DiffSegment(string Text, bool Highlight);

public enum UnifiedRowKind
{
    Context,
    Removed,
    Added,
    Fold
}

public sealed record UnifiedDiffRow(
    string OldNumber,
    string NewNumber,
    string Marker,
    string Text,
    UnifiedRowKind Kind,
    IReadOnlyList<DiffSegment>? Segments = null);

public sealed record SplitDiffRow(
    string BeforeNumber,
    string Before,
    string AfterNumber,
    string After,
    bool Removed,
    bool Added,
    bool IsFold,
    IReadOnlyList<DiffSegment>? BeforeSegments = null,
    IReadOnlyList<DiffSegment>? AfterSegments = null);
