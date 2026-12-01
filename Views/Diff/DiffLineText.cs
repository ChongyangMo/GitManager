using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using GitManager.Models;

namespace GitManager.Views.Diff;

// 在虚拟化列表行中高效渲染行内词级高亮片段，未改动行直接设置 Text，避免多余 Run 对象。
public sealed class DiffLineText : TextBlock
{
    public static readonly DependencyProperty LineTextProperty = DependencyProperty.Register(
        nameof(LineText), typeof(string), typeof(DiffLineText), new PropertyMetadata("", ContentChanged));

    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(
        nameof(Segments), typeof(IReadOnlyList<DiffSegment>), typeof(DiffLineText), new PropertyMetadata(null, ContentChanged));

    public static readonly DependencyProperty HighlightBrushKeyProperty = DependencyProperty.Register(
        nameof(HighlightBrushKey), typeof(string), typeof(DiffLineText), new PropertyMetadata("", ContentChanged));

    public string LineText { get => (string)GetValue(LineTextProperty); set => SetValue(LineTextProperty, value); }
    public IReadOnlyList<DiffSegment>? Segments { get => (IReadOnlyList<DiffSegment>?)GetValue(SegmentsProperty); set => SetValue(SegmentsProperty, value); }
    public string HighlightBrushKey { get => (string)GetValue(HighlightBrushKeyProperty); set => SetValue(HighlightBrushKeyProperty, value); }

    private static void ContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((DiffLineText)d).RenderLine();

    private void RenderLine()
    {
        var segments = Segments;
        if (segments is null || segments.Count == 0 || string.IsNullOrEmpty(HighlightBrushKey))
        {
            Inlines.Clear();
            Text = LineText ?? "";
            return;
        }
        Inlines.Clear();
        foreach (var seg in segments)
        {
            var run = new Run(seg.Text);
            if (seg.Highlight)
                run.SetResourceReference(TextElement.BackgroundProperty, HighlightBrushKey);
            Inlines.Add(run);
        }
    }
}
