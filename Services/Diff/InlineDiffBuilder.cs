using GitManager.Models;

namespace GitManager.Services.Diff;

// 负责构建单栏/并排差异行、行内词级高亮片段、仅看改动折叠行以及增删统计。
public static class InlineDiffBuilder
{
    public const int DefaultContextLines = 3;

    public static (int Added, int Removed) CountChanges(IReadOnlyList<DiffRow> rows)
    {
        int added = 0, removed = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Added) added++;
            if (rows[i].Removed) removed++;
        }
        return (added, removed);
    }

    public static List<SplitDiffRow> BuildSplit(IReadOnlyList<DiffRow> rows, bool changesOnly, int contextLines = DefaultContextLines)
    {
        List<SplitDiffRow> result = [];
        if (rows.Count == 0) return result;
        bool[] visible = BuildVisibilityMask(rows, changesOnly, contextLines);
        int i = 0;
        while (i < rows.Count)
        {
            if (!visible[i])
            {
                int start = i;
                while (i < rows.Count && !visible[i]) i++;
                int hidden = i - start;
                string label = $"··· 省略 {hidden} 行未改动代码 ···";
                result.Add(new("", label, "", label, false, false, true));
                continue;
            }
            var row = rows[i++];
            if (row.Removed && row.Added)
            {
                var (beforeSegs, afterSegs) = ComputeInlineSegments(row.Before, row.After);
                result.Add(new(row.BeforeNumber, row.Before, row.AfterNumber, row.After, true, true, false, beforeSegs, afterSegs));
            }
            else
            {
                result.Add(new(row.BeforeNumber, row.Before, row.AfterNumber, row.After, row.Removed, row.Added, false));
            }
        }
        return result;
    }

    public static List<UnifiedDiffRow> BuildUnified(IReadOnlyList<DiffRow> rows, bool changesOnly, int contextLines = DefaultContextLines)
    {
        List<UnifiedDiffRow> result = [];
        if (rows.Count == 0) return result;
        bool[] visible = BuildVisibilityMask(rows, changesOnly, contextLines);
        int i = 0;
        while (i < rows.Count)
        {
            if (!visible[i])
            {
                int start = i;
                while (i < rows.Count && !visible[i]) i++;
                int hidden = i - start;
                result.Add(new("", "", "⋯", $"省略 {hidden} 行未改动代码", UnifiedRowKind.Fold));
                continue;
            }
            if (!rows[i].Removed && !rows[i].Added)
            {
                var row = rows[i++];
                result.Add(new(row.BeforeNumber, row.AfterNumber, " ", row.After.Length > 0 ? row.After : row.Before, UnifiedRowKind.Context));
                continue;
            }
            // 把连续的一块改动按先删后增输出，并对成对修改行做行内高亮。
            int blockStart = i;
            while (i < rows.Count && visible[i] && (rows[i].Removed || rows[i].Added)) i++;
            var removed = new List<(DiffRow Row, IReadOnlyList<DiffSegment>? Segments)>();
            var added = new List<(DiffRow Row, IReadOnlyList<DiffSegment>? Segments)>();
            for (int k = blockStart; k < i; k++)
            {
                var r = rows[k];
                if (r.Removed && r.Added)
                {
                    var (beforeSegs, afterSegs) = ComputeInlineSegments(r.Before, r.After);
                    removed.Add((r, beforeSegs));
                    added.Add((r, afterSegs));
                }
                else if (r.Removed) removed.Add((r, null));
                else if (r.Added) added.Add((r, null));
            }
            foreach (var item in removed)
                result.Add(new(item.Row.BeforeNumber, "", "-", item.Row.Before, UnifiedRowKind.Removed, item.Segments));
            foreach (var item in added)
                result.Add(new("", item.Row.AfterNumber, "+", item.Row.After, UnifiedRowKind.Added, item.Segments));
        }
        return result;
    }

    private static bool[] BuildVisibilityMask(IReadOnlyList<DiffRow> rows, bool changesOnly, int contextLines)
    {
        bool[] visible = new bool[rows.Count];
        if (!changesOnly)
        {
            Array.Fill(visible, true);
            return visible;
        }
        bool anyChange = false;
        for (int i = 0; i < rows.Count; i++)
        {
            if (!rows[i].Added && !rows[i].Removed) continue;
            anyChange = true;
            int from = Math.Max(0, i - contextLines);
            int to = Math.Min(rows.Count - 1, i + contextLines);
            for (int j = from; j <= to; j++) visible[j] = true;
        }
        if (!anyChange) Array.Fill(visible, true);
        return visible;
    }

    // 计算两行文本的公共前后缀，精准标出真正变化的中段。
    public static (IReadOnlyList<DiffSegment>? Before, IReadOnlyList<DiffSegment>? After) ComputeInlineSegments(string before, string after)
    {
        if (before.Length == 0 || after.Length == 0 || string.Equals(before, after, StringComparison.Ordinal))
            return (null, null);
        // 超长单行跳过精细计算，避免渲染卡顿。
        if (before.Length > 2000 || after.Length > 2000) return (null, null);

        int prefix = 0;
        int minLen = Math.Min(before.Length, after.Length);
        while (prefix < minLen && before[prefix] == after[prefix]) prefix++;

        int suffix = 0;
        int maxSuffix = minLen - prefix;
        while (suffix < maxSuffix && before[before.Length - 1 - suffix] == after[after.Length - 1 - suffix]) suffix++;

        if (prefix == 0 && suffix == 0) return (null, null);

        return (SliceSegments(before, prefix, before.Length - suffix), SliceSegments(after, prefix, after.Length - suffix));
    }

    private static IReadOnlyList<DiffSegment> SliceSegments(string text, int changeStart, int changeEnd)
    {
        List<DiffSegment> list = new(3);
        if (changeStart > 0) list.Add(new(text[..changeStart], false));
        if (changeEnd > changeStart) list.Add(new(text[changeStart..changeEnd], true));
        if (changeEnd < text.Length) list.Add(new(text[changeEnd..], false));
        return list;
    }
}
