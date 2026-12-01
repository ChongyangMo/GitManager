using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using GitManager.Models;
using GitManager.Services.Diff;

namespace GitManager.Views;

public partial class DiffViewer : UserControl
{
    private const double RowHeight = 22, NumberWidth = 44, TextPadding = 22;

    public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(
        nameof(Rows), typeof(List<DiffRow>), typeof(DiffViewer), new PropertyMetadata(null, ContentPropertyChanged));
    public static readonly DependencyProperty ComparisonProperty = DependencyProperty.Register(
        nameof(Comparison), typeof(FileComparison), typeof(DiffViewer));
    public static readonly DependencyProperty FilePathProperty = DependencyProperty.Register(
        nameof(FilePath), typeof(string), typeof(DiffViewer), new PropertyMetadata(""));
    public static readonly DependencyProperty IsUnifiedProperty = DependencyProperty.Register(
        nameof(IsUnified), typeof(bool), typeof(DiffViewer), new PropertyMetadata(true, ContentPropertyChanged));
    public static readonly DependencyProperty ChangesOnlyProperty = DependencyProperty.Register(
        nameof(ChangesOnly), typeof(bool), typeof(DiffViewer), new PropertyMetadata(false, ContentPropertyChanged));
    public static readonly DependencyProperty IsExpandedProperty = DependencyProperty.Register(
        nameof(IsExpanded), typeof(bool), typeof(DiffViewer), new PropertyMetadata(false));

    public List<DiffRow>? Rows { get => (List<DiffRow>?)GetValue(RowsProperty); set => SetValue(RowsProperty, value); }
    public FileComparison? Comparison { get => (FileComparison?)GetValue(ComparisonProperty); set => SetValue(ComparisonProperty, value); }
    public string FilePath { get => (string)GetValue(FilePathProperty); set => SetValue(FilePathProperty, value); }
    public bool IsUnified { get => (bool)GetValue(IsUnifiedProperty); set => SetValue(IsUnifiedProperty, value); }
    public bool ChangesOnly { get => (bool)GetValue(ChangesOnlyProperty); set => SetValue(ChangesOnlyProperty, value); }
    public bool IsExpanded { get => (bool)GetValue(IsExpandedProperty); set => SetValue(IsExpandedProperty, value); }

    public TranslateTransform BeforeShift { get; } = new();
    public TranslateTransform AfterShift { get; } = new();
    private readonly List<int> _changes = [];
    private int _changeIndex;
    private double _beforeWidth, _afterWidth;

    public DiffViewer() => InitializeComponent();

    private static void ContentPropertyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        => ((DiffViewer)sender).RebuildView(scrollToFirst: e.Property == RowsProperty);

    private void RebuildView(bool scrollToFirst)
    {
        var rows = Rows ?? [];
        var (added, removed) = InlineDiffBuilder.CountChanges(rows);
        AddedStats.Text = "+" + added;
        AddedStats.Visibility = added > 0 ? Visibility.Visible : Visibility.Collapsed;
        RemovedStats.Text = "-" + removed;
        RemovedStats.Visibility = removed > 0 ? Visibility.Visible : Visibility.Collapsed;

        ModeToggle.Content = IsUnified ? "单栏" : "并排";
        UnifiedList.Visibility = IsUnified ? Visibility.Visible : Visibility.Collapsed;
        DiffList.Visibility = IsUnified ? Visibility.Collapsed : Visibility.Visible;
        SplitHeaderBar.Visibility = !IsUnified && Comparison is not null ? Visibility.Visible : Visibility.Collapsed;

        _changes.Clear();
        if (IsUnified)
        {
            var unified = InlineDiffBuilder.BuildUnified(rows, ChangesOnly);
            UnifiedList.ItemsSource = unified;
            DiffList.ItemsSource = null;
            ScrollGrid.Visibility = Visibility.Collapsed;
            bool wasChange = false;
            for (int i = 0; i < unified.Count; i++)
            {
                bool isChange = unified[i].Kind is UnifiedRowKind.Added or UnifiedRowKind.Removed;
                if (isChange && !wasChange) _changes.Add(i);
                wasChange = isChange;
            }
        }
        else
        {
            var split = InlineDiffBuilder.BuildSplit(rows, ChangesOnly);
            DiffList.ItemsSource = split;
            UnifiedList.ItemsSource = null;
            bool wasChange = false;
            for (int i = 0; i < split.Count; i++)
            {
                bool isChange = split[i].Added || split[i].Removed;
                if (isChange && !wasChange) _changes.Add(i);
                wasChange = isChange;
            }
            _beforeWidth = MeasureWidest(split.Select(row => row.Before));
            _afterWidth = MeasureWidest(split.Select(row => row.After));
            UpdateHorizontalRange();
        }

        _changeIndex = 0;
        if (scrollToFirst)
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(ScrollToChange));
    }

    private void ScrollToChange()
    {
        int row = _changes.Count == 0 ? 0 : Math.Max(0, _changes[_changeIndex] - 4);
        var activeList = IsUnified ? UnifiedList : DiffList;
        FindScrollViewer(activeList)?.ScrollToVerticalOffset(row * RowHeight);
    }

    private void PreviousChange(object sender, RoutedEventArgs e)
    {
        if (_changes.Count == 0) return;
        _changeIndex = (_changeIndex + _changes.Count - 1) % _changes.Count;
        ScrollToChange();
    }

    private void NextChange(object sender, RoutedEventArgs e)
    {
        if (_changes.Count == 0) return;
        _changeIndex = (_changeIndex + 1) % _changes.Count;
        ScrollToChange();
    }

    private void UnifiedRowDoubleClicked(object sender, MouseButtonEventArgs e)
    {
        if (UnifiedList.SelectedItem is UnifiedDiffRow { Kind: UnifiedRowKind.Fold })
            ChangesOnly = false;
    }

    private void ListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (IsUnified) CopySelectedUnified(sender, e);
            else CopySelectedSplit(sender, e);
            e.Handled = true;
        }
    }

    private void UnifiedMenuOpening(object sender, ContextMenuEventArgs e)
        => UnifiedCopySelectedItem.IsEnabled = UnifiedList.SelectedItems.Count > 0;

    private void CopySelectedUnified(object sender, RoutedEventArgs e)
    {
        if (UnifiedList.ItemsSource is not IList<UnifiedDiffRow> all || UnifiedList.SelectedItems.Count == 0) return;
        var selectedSet = UnifiedList.SelectedItems.OfType<UnifiedDiffRow>().ToHashSet();
        var lines = all.Where(row => selectedSet.Contains(row) && row.Kind != UnifiedRowKind.Fold).Select(row => row.Text);
        string text = string.Join(Environment.NewLine, lines);
        if (text.Length > 0) Clipboard.SetText(text);
    }

    private void CopySelectedSplit(object sender, RoutedEventArgs e)
    {
        if (DiffList.ItemsSource is not IList<SplitDiffRow> all || DiffList.SelectedItems.Count == 0) return;
        bool before = IsOverBefore(Mouse.PrimaryDevice);
        var selectedSet = DiffList.SelectedItems.OfType<SplitDiffRow>().ToHashSet();
        var lines = all.Where(row => selectedSet.Contains(row) && !row.IsFold)
            .Select(row => before ? row.Before : row.After);
        string text = string.Join(Environment.NewLine, lines);
        if (text.Length > 0) Clipboard.SetText(text);
    }

    private void DiffScrolled(object sender, ScrollChangedEventArgs e) { if (!IsUnified && e.ViewportWidthChange != 0) UpdateHorizontalRange(); }

    private double MeasureWidest(IEnumerable<string> lines)
    {
        var candidates = lines.Where(line => line.Length > 0).OrderByDescending(EstimateWidth).Take(24).ToList();
        if (candidates.Count == 0) return 0;
        var typeface = new Typeface(DiffList.FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var mode = TextOptions.GetTextFormattingMode(this);
        return candidates.Max(line => new FormattedText(line, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, DiffList.FontSize,
            Brushes.Black, null, mode, pixelsPerDip).WidthIncludingTrailingWhitespace) + TextPadding;
    }

    private static int EstimateWidth(string line)
    {
        int width = 0;
        foreach (char c in line) width += c == '\t' ? 8 : c >= 0x1100 ? 2 : 1;
        return width;
    }

    private void UpdateHorizontalRange()
    {
        if (IsUnified || FindScrollViewer(DiffList) is not { } scroll) return;
        double viewport = scroll.ViewportWidth > 0 ? scroll.ViewportWidth : DiffList.ActualWidth;
        var gutter = new Thickness(0, 0, Math.Max(0, DiffList.ActualWidth - viewport), 0);
        HeaderGrid.Margin = ScrollGrid.Margin = gutter;
        double textWidth = Math.Max(0, (viewport - 1) / 2 - NumberWidth);
        bool before = ConfigureScroll(BeforeScroll, _beforeWidth, textWidth), after = ConfigureScroll(AfterScroll, _afterWidth, textWidth);
        ScrollGrid.Visibility = before || after ? Visibility.Visible : Visibility.Collapsed;
    }

    private static bool ConfigureScroll(ScrollBar bar, double content, double viewport)
    {
        bar.ViewportSize = viewport;
        bar.LargeChange = Math.Max(1, viewport - 40);
        bar.SmallChange = 24;
        bar.Maximum = Math.Max(0, Math.Ceiling(content - viewport));
        bool needed = bar.Maximum > 0;
        bar.Visibility = needed ? Visibility.Visible : Visibility.Hidden;
        return needed;
    }

    private void BeforeScrolled(object sender, RoutedPropertyChangedEventArgs<double> e) => BeforeShift.X = -Math.Round(e.NewValue);
    private void AfterScrolled(object sender, RoutedPropertyChangedEventArgs<double> e) => AfterShift.X = -Math.Round(e.NewValue);
    private bool IsOverBefore(MouseDevice mouse) => mouse.GetPosition(DiffList).X < (FindScrollViewer(DiffList)?.ViewportWidth ?? DiffList.ActualWidth) / 2;

    private void DiffMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Shift) return;
        var bar = IsOverBefore(e.MouseDevice) ? BeforeScroll : AfterScroll;
        bar.Value -= e.Delta / 120.0 * bar.SmallChange * 2;
        e.Handled = true;
    }

    private void DiffMenuOpening(object sender, ContextMenuEventArgs e)
    {
        SplitCopySelectedItem.IsEnabled = DiffList.SelectedItems.Count > 0;
        bool keyboard = e.CursorLeft < 0 && e.CursorTop < 0, before = !keyboard && IsOverBefore(Mouse.PrimaryDevice);
        CopyBeforeItem.Visibility = keyboard || before ? Visibility.Visible : Visibility.Collapsed;
        CopyAfterItem.Visibility = keyboard || !before ? Visibility.Visible : Visibility.Collapsed;
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject element)
    {
        if (element is ScrollViewer viewer) return viewer;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            if (FindScrollViewer(VisualTreeHelper.GetChild(element, i)) is { } child) return child;
        return null;
    }

    private void CopyBefore(object sender, RoutedEventArgs e) { if (Comparison is not null) Clipboard.SetText(Comparison.Before); }
    private void CopyAfter(object sender, RoutedEventArgs e) { if (Comparison is not null) Clipboard.SetText(Comparison.After); }
}

// 让行文本按完整宽度排版并裁剪在本栏内，横向滚动时只平移不重新布局。
public sealed class DiffLinePanel : Panel
{
    public DiffLinePanel() => ClipToBounds = true;
    protected override Size MeasureOverride(Size availableSize)
    {
        double height = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(0, height);
    }
    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (UIElement child in InternalChildren) child.Arrange(new Rect(0, 0, child.DesiredSize.Width, finalSize.Height));
        return finalSize;
    }
}
