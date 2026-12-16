using System.Diagnostics;
using W = System.Windows;
using C = System.Windows.Controls;

namespace CodexTaskbar;

internal sealed class DetailsWindow : GlassWindow
{
    private readonly TaskbarContext _context;
    private bool _closeForTheme;
    private bool _positioning;
    private readonly C.StackPanel _body;
    private readonly List<(C.TextBlock Text, CodexBoardWidget.UsageWindow Window)> _resetTimes = new();
    private readonly List<Action<DateTimeOffset>> _paceUpdates = new();
    private readonly C.Button _codexTab, _cursorTab;
    internal DetailsWindow(TaskbarContext context) : base(context.IsDark)
    {
        _context = context;
        Title = "AI 用量";
        Width = 410; SizeToContent = W.SizeToContent.Height;
        ShowInTaskbar = false; Topmost = false; ShowActivated = true; ResizeMode = W.ResizeMode.CanMinimize;
        IsVisibleChanged += (_, _) => context.WriteStatus();
        StateChanged += (_, _) =>
        {
            if (WindowState == W.WindowState.Minimized) Dismiss();
            context.WriteStatus();
        };
        Deactivated += (_, _) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
        {
            // Deactivation may precede minimization; wait for the final window state.
            if (!context.IsQuitting && !_closeForTheme && !IsDisposed && !IsClosing && IsVisible && !IsActive && WindowState == W.WindowState.Normal) Dismiss();
        }));
        SizeChanged += (_, _) => context.PositionDetails(this);
        ContentRendered += (_, _) => context.PositionDetails(this);
        WindowStartupLocation = W.WindowStartupLocation.Manual;
        var layout = new C.StackPanel { Margin = new W.Thickness(22, 16, 22, 20) };
        Surface.Child = new C.ScrollViewer { Content = layout, VerticalScrollBarVisibility = C.ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = C.ScrollBarVisibility.Disabled };
        var header = new C.Grid { Margin = new W.Thickness(0, 0, 0, 12) };
        header.Children.Add(new C.TextBlock { Text = "AI 用量", FontSize = 20, FontWeight = W.FontWeights.SemiBold, VerticalAlignment = W.VerticalAlignment.Center });
        C.Button Caption(string name, string glyph, Action action)
        {
            var button = Button(name, Colors, action);
            button.Width = 32; button.Height = 32; button.Padding = new W.Thickness(0); button.ToolTip = name;
            button.Content = new C.TextBlock { Text = glyph, FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons"), FontSize = 14, HorizontalAlignment = W.HorizontalAlignment.Center, VerticalAlignment = W.VerticalAlignment.Center };
            return button;
        }
        var captions = new C.StackPanel { Orientation = C.Orientation.Horizontal, HorizontalAlignment = W.HorizontalAlignment.Right };
        captions.Children.Add(Caption("最小化到系统托盘", "\uE921", Dismiss));
        captions.Children.Add(Caption("关闭到系统托盘", "\uE8BB", Dismiss));
        header.Children.Add(captions);
        Closing += (_, e) => { if (!context.IsQuitting && !_closeForTheme) { e.Cancel = true; Dismiss(); } };
        layout.Children.Add(header);
        var tabs = new C.Grid { Margin = new W.Thickness(0, 0, 0, 8) };
        tabs.ColumnDefinitions.Add(new C.ColumnDefinition()); tabs.ColumnDefinitions.Add(new C.ColumnDefinition());
        var codex = _codexTab = Button("Codex", Colors, () => { context.CursorDetails = false; UpdateValues(); }, "\uE945");
        var cursor = _cursorTab = Button("Cursor", Colors, () => { context.CursorDetails = true; UpdateValues(); }, "\uE8B0");
        var codexContent=(C.Grid)codex.Content; codexContent.Children.RemoveAt(0); codexContent.Children.Insert(0, ProductIcons.Create(false, Colors.Muted));
        var cursorContent=(C.Grid)cursor.Content; cursorContent.Children.RemoveAt(0); cursorContent.Children.Insert(0, ProductIcons.Create(true, Colors.Muted));
        C.Grid.SetColumn(cursor, 1); tabs.Children.Add(codex); tabs.Children.Add(cursor); layout.Children.Add(tabs);
        _body = new C.StackPanel(); layout.Children.Add(_body);
        var footer = new C.StackPanel { Margin = new W.Thickness(0, 12, 0, 0) };
        footer.Children.Add(Button("刷新额度", Colors, () => _ = context.RefreshAsync(), "\uE72C"));
        footer.Children.Add(Button("打开当前平台用量页", Colors, () => Process.Start(new ProcessStartInfo(context.CursorDetails ? "https://cursor.com/dashboard/usage" : "https://chatgpt.com/settings/usage") { UseShellExecute = true }), "\uE774"));
        layout.Children.Add(footer);
    }
    internal void Dismiss()
    {
        if (IsDisposed || IsClosing || _context.IsQuitting) return;
        Hide();
        _context.RestoreDockLayer();
    }
    internal void PositionAbove(Rectangle anchor, Rectangle workArea, double scale)
    {
        if (_positioning || IsDisposed || !IsVisible || WindowState != W.WindowState.Normal || anchor.IsEmpty) return;
        _positioning = true;
        try
        {
            var margin = (int)Math.Round(8 * scale);
            var gap = (int)Math.Round(10 * scale);
            MaxWidth = Math.Max(1, (workArea.Width - 2 * margin) / scale);
            MaxHeight = Math.Max(1, (Math.Min(workArea.Bottom, anchor.Top - gap) - workArea.Top - margin) / scale);
            UpdateLayout();
            var rect = DetailsPlacement.Above(anchor, workArea, new Size((int)Math.Ceiling(ActualWidth * scale), (int)Math.Ceiling(ActualHeight * scale)), gap, margin);
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            Native.SetWindowPos(handle, IntPtr.Zero, rect.Left, rect.Top, rect.Width, rect.Height, 0x0014);
        }
        finally { _positioning = false; }
    }
    internal void CloseForTheme() { _closeForTheme = true; Close(); }
    internal void UpdateCountdowns()
    {
        foreach(var (text, window) in _resetTimes) text.Text = UsageLabels.Reset(window.ResetsAt, window.Duration, _context.CountdownNow);
        foreach(var update in _paceUpdates) update(_context.CountdownNow);
    }
    internal void UpdateValues()
    {
        var settings = _context.Settings;
        _codexTab.Visibility = settings.ShowCodex ? W.Visibility.Visible : W.Visibility.Collapsed;
        _cursorTab.Visibility = _context.ShowCursor ? W.Visibility.Visible : W.Visibility.Collapsed;
        C.Grid.SetColumnSpan(_codexTab, _context.ShowCursor ? 1 : 2);
        C.Grid.SetColumn(_cursorTab, settings.ShowCodex ? 1 : 0);
        C.Grid.SetColumnSpan(_cursorTab, settings.ShowCodex ? 1 : 2);
        _codexTab.Background = _context.CursorDetails ? System.Windows.Media.Brushes.Transparent : Colors.Hover;
        _cursorTab.Background = _context.CursorDetails ? Colors.Hover : System.Windows.Media.Brushes.Transparent;
        _resetTimes.Clear(); _paceUpdates.Clear(); _body.Children.Clear();
        var error = _context.CursorDetails ? _context.CursorError : _context.Error;
        if ((_context.CursorDetails ? _context.CursorSnapshot : _context.Snapshot) is not { } snapshot)
        {
            _body.Children.Add(new C.TextBlock { Text = error ?? "正在读取额度…", TextWrapping = W.TextWrapping.Wrap, Foreground = Colors.Muted, Margin = new W.Thickness(0, 8, 0, 8) });
            return;
        }
        _body.Children.Add(new C.TextBlock { Text = "当前套餐  ·  " + UsageLabels.Plan(snapshot.Plan), FontSize = 14, FontWeight = W.FontWeights.SemiBold, Foreground = Colors.Text, Margin = new W.Thickness(1, 2, 1, 10) });
        foreach (var w in snapshot.Windows)
        {
            var content = new C.StackPanel { Margin = new W.Thickness(15, 12, 15, 12) };
            content.Children.Add(new C.TextBlock { Text = w.Name, Foreground = Colors.Muted, FontSize = 13 });
            var amount = new C.StackPanel { Orientation = C.Orientation.Horizontal, Margin = new W.Thickness(0, 5, 0, 10) };
            var valueText = new C.TextBlock { Text = $"{w.Remaining:0.#}%", FontFamily = new System.Windows.Media.FontFamily("Segoe UI"), FontSize = 30, FontWeight = W.FontWeights.SemiBold, Foreground = Colors.Accent };
            amount.Children.Add(valueText);
            amount.Children.Add(new C.TextBlock { Text = "剩余", FontSize = 12, Foreground = Colors.Muted, Margin = new W.Thickness(9, 0, 0, 5), VerticalAlignment = W.VerticalAlignment.Bottom });
            content.Children.Add(amount);
            var track = new C.Grid { Height = w.Duration == 10080 ? 11 : 5, Margin = new W.Thickness(0, 0, 0, 9) };
            track.Children.Add(new C.Border { Height = 5, VerticalAlignment = W.VerticalAlignment.Center, CornerRadius = new W.CornerRadius(3), Background = Colors.Stroke });
            var fill = new C.Border { Height = 5, VerticalAlignment = W.VerticalAlignment.Center, CornerRadius = new W.CornerRadius(3), Background = Colors.Accent, HorizontalAlignment = W.HorizontalAlignment.Left };
            track.SizeChanged += (_, _) => fill.Width = track.ActualWidth * Math.Clamp(w.Remaining / 100, 0, 1);
            track.Children.Add(fill); content.Children.Add(track);
            var resetText = new C.TextBlock { Text = UsageLabels.Reset(w.ResetsAt, w.Duration, _context.CountdownNow), FontSize = 12, Foreground = Colors.Muted, TextWrapping = W.TextWrapping.Wrap };
            content.Children.Add(resetText); _resetTimes.Add((resetText, w));
            if (w.Duration == 10080)
            {
                var marker = new WeeklyPaceMark(w, Colors, 11);
                track.Children.Add(marker);
                var paceText = new C.TextBlock { FontSize = 12, TextWrapping = W.TextWrapping.Wrap, Margin = new W.Thickness(0, 7, 0, 0) };
                content.Children.Add(paceText);
                void UpdatePace(DateTimeOffset now)
                {
                    var pace = marker.Update(now, track.ActualWidth);
                    var ink = pace?.IsAhead == true ? Colors.Warning : Colors.Accent;
                    fill.Background = ink; valueText.Foreground = ink;
                    paceText.Visibility = pace is null ? W.Visibility.Collapsed : W.Visibility.Visible;
                    paceText.Text = pace is null ? "" : $"预期应剩 {pace.ExpectedRemainingPercent:0.#}%\n{pace.ComparisonDetail}";
                    paceText.Foreground = pace?.IsAhead == true ? Colors.Warning : Colors.Muted;
                    track.ToolTip = paceText.ToolTip = pace?.Tooltip;
                }
                track.SizeChanged += (_, _) => marker.Position(track.ActualWidth);
                _paceUpdates.Add(UpdatePace); UpdatePace(_context.CountdownNow);
            }
            _body.Children.Add(new C.Border { Background = Colors.Card, BorderBrush = Colors.Stroke, BorderThickness = new W.Thickness(1), CornerRadius = new W.CornerRadius(8), Margin = new W.Thickness(0, 4, 0, 4), Child = content });
        }
        if (_context.CursorDetails)
        {
            var credit = new C.StackPanel { Margin = new W.Thickness(15, 12, 15, 12) };
            credit.Children.Add(new C.TextBlock { Text = snapshot.Credits ?? "暂不可用", FontFamily = new System.Windows.Media.FontFamily("Segoe UI"), FontSize = 28, FontWeight = W.FontWeights.SemiBold, Foreground = Colors.Text, Margin = new W.Thickness(0, 4, 0, 8) });
            credit.Children.Add(new C.TextBlock { Text = "独立余额 · 不随每周额度重置", FontSize = 12, Foreground = Colors.Muted });
            var creditPanel = new C.Expander
            {
                Header = "Credit 余额", IsExpanded = settings.ShowCursorCredit,
                Foreground = Colors.Text, FontSize = 13,
                Content = credit, Padding = new W.Thickness(10, 6, 10, 6)
            };
            creditPanel.Expanded += (_, _) => _context.SetCreditVisible(true, updateDetails: false);
            creditPanel.Collapsed += (_, _) => _context.SetCreditVisible(false, updateDetails: false);
            _body.Children.Add(new C.Border { Background = Colors.Card, BorderBrush = Colors.Stroke, BorderThickness = new W.Thickness(1), CornerRadius = new W.CornerRadius(8), Margin = new W.Thickness(0, 4, 0, 4), Child = creditPanel });
        }
        if (!_context.CursorDetails)
        {
            var resetCards = new C.StackPanel { Margin = new W.Thickness(15, 10, 15, 10) };
            resetCards.Children.Add(new C.TextBlock
            {
                Text = snapshot.ResetCardCount is int count ? $"重置卡 · 剩余 {count} 张" : "重置卡 · 暂无数据",
                Foreground = Colors.Text,
                FontSize = 13
            });
            if (snapshot.ResetCardCount > 0)
            {
                var expiryLabel = snapshot.ResetCardCount == 1 ? "到期时间" : "最近到期";
                resetCards.Children.Add(new C.TextBlock
                {
                    Text = snapshot.NextResetCardExpiry is { } expiry
                        ? $"{expiryLabel} · {expiry.ToLocalTime():yyyy-MM-dd HH:mm:ss}"
                        : "到期时间暂未返回",
                    Foreground = Colors.Muted,
                    FontSize = 12,
                    Margin = new W.Thickness(0, 4, 0, 0)
                });
            }
            _body.Children.Add(new C.Border { Background = Colors.Card, BorderBrush = Colors.Stroke, BorderThickness = new W.Thickness(1), CornerRadius = new W.CornerRadius(8), Margin = new W.Thickness(0, 4, 0, 4), Child = resetCards });
        }
        var status = $"更新于 {snapshot.FetchedAt:HH:mm:ss} · 每 1 分钟刷新";

        if (error is not null) status += "\n本次刷新失败，以上为上次数据。";
        _body.Children.Add(new C.TextBlock { Text = status, FontSize = 12, Foreground = Colors.Muted, TextWrapping = W.TextWrapping.Wrap, Margin = new W.Thickness(1, 12, 1, 0) });
    }
}
