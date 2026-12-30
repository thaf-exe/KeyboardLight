using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KeyboardLight.Core;
using Key = System.Windows.Input.Key;

namespace KeyboardLight.App;

public partial class MainWindow : Window
{
    readonly Engine _engine;
    readonly Settings _settings;
    readonly KeyboardView _board = new();
    readonly ColorButton _main = new("Main"), _accent = new("Accent"), _background = new("Background"), _keyColor = new("Key color");
    readonly Dictionary<string, LightMap> _thumbs = [];
    readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(600) };
    readonly DispatcherTimer _preview = new() { Interval = TimeSpan.FromMilliseconds(33) };
    readonly DispatcherTimer _slow = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly Stack<Dictionary<ushort, KeyStyle>> _undo = [];
    IReadOnlyList<Rgb>? _drawn;
    string _lastEdit = "";
    long _lastEditAt;
    bool _loading = true; // true while controls are being filled in, so their events are ignored
    string? _vantageNote, _saveProblem;

    /// <summary>Raised whenever the pattern, lights or name change.</summary>
    public event Action? StateApplied;

    public MainWindow(Engine engine, Settings settings)
    {
        (_engine, _settings) = (engine, settings);
        InitializeComponent();
        BoardHost.Child = _board;
        _board.SelectionChanged += LoadKeyControls;

        foreach (var b in new[] { _main, _accent, _background }) ColorPanel.Children.Add(b);
        KeyColorHost.Content = _keyColor;
        _main.Picked += c => EditLook(l => l with { Main = c });
        _accent.Picked += c => EditLook(l => l with { Accent = c });
        _background.Picked += c =>
        {
            if (CurrentDesign is { } d) { d.Background = c; Apply(); }
            else EditLook(l => l with { Background = c });
        };
        _keyColor.Picked += c => EditKeys("color", s => s with { Color = c });

        foreach (var (name, contains) in Layout.Groups)
        {
            var b = new Button { Content = name, Margin = new Thickness(0, 0, 6, 6) };
            b.Click += (_, _) =>
            {
                var codes = Layout.Keys.Where(contains).Select(k => k.Code);
                var add = (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0;
                _board.Select(add ? _board.Selected.Concat(codes) : codes);
            };
            GroupPanel.Children.Add(b);
        }

        _save.Tick += (_, _) => SaveNow();
        _preview.Tick += (_, _) => DrawPreview();
        _slow.Tick += (_, _) => RefreshStatus();
        // Nothing to draw while hidden in the tray.
        IsVisibleChanged += (_, _) => { _preview.IsEnabled = _slow.IsEnabled = IsVisible; if (IsVisible) RefreshStatus(); };
        // The full height does not fit on small or heavily scaled screens.
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        VersionText.Text = $"Keyboard Light {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}. Settings and designs are saved automatically.";

        BuildList();
        LoadPattern();
    }

    Design? CurrentDesign => _settings.FindDesign(_settings.Active);
    EffectInfo? CurrentEffect => EffectCatalog.Find(_settings.Active);

    public string? VantageNote { get => _vantageNote; set { _vantageNote = value; RefreshStatus(); } }

    // ---- Pattern list ----

    void BuildList()
    {
        _loading = true;
        PatternList.Items.Clear();
        foreach (var group in EffectCatalog.All.GroupBy(e => e.Group))
        {
            AddHeader(group.Key);
            foreach (var e in group) AddRow(e.Id, e.Name);
        }
        if (_settings.Designs.Count > 0) AddHeader("My designs");
        foreach (var d in _settings.Designs) AddRow(d.Id, d.Name);
        SelectRow();
        _loading = false;
    }

    void AddHeader(string text) => PatternList.Items.Add(new ListBoxItem
    {
        Content = new TextBlock { Text = text, Style = (Style)FindResource("Caption") },
        IsEnabled = false, Focusable = false, MinHeight = 0, Padding = new Thickness(8, 10, 0, 2),
    });

    void AddRow(string id, string name)
    {
        if (!_thumbs.TryGetValue(id, out var thumb)) { thumb = _thumbs[id] = new LightMap(glow: false); DrawThumb(id); }
        var picture = new Border
        {
            Width = 57, Height = 21, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 11, 0),
            Background = new ImageBrush(thumb.Image) { Stretch = Stretch.Fill }, BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1),
        };
        var row = new ListBoxItem
        {
            Tag = id, Padding = new Thickness(8, 7, 8, 7),
            Content = new DockPanel { Children = { picture, new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center } } },
        };
        AutomationProperties.SetName(row, name);
        PatternList.Items.Add(row);
    }

    void DrawThumb(string id)
    {
        if (!_thumbs.TryGetValue(id, out var thumb)) return;
        if (EffectCatalog.Find(id) is { } e) thumb.DrawThumbnail(e.Create(), _settings.LookFor(e).ToPalette());
        else if (_settings.FindDesign(id) is { } d) thumb.DrawThumbnail(new CustomEffect(d.Keys), new Palette(default, default, Core.Colors.Parse(d.Background)));
    }

    void SelectRow()
    {
        var row = PatternList.Items.Cast<ListBoxItem>().FirstOrDefault(i => (string?)i.Tag == _settings.Active);
        PatternList.SelectedItem = row;
        if (row is not null) PatternList.ScrollIntoView(row);
    }

    void OnPatternSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if ((PatternList.SelectedItem as ListBoxItem)?.Tag is string id) Activate(id);
        else ReselectRow(); // Ctrl+click clears the selection
    }

    void ReselectRow()
    {
        _loading = true;
        SelectRow();
        _loading = false;
    }

    public void Activate(string id)
    {
        CommitName();
        if (id != _settings.Active) _settings.LightsOn = true;
        _settings.Active = id;
        _undo.Clear();
        _board.Select([]);
        LoadPattern();
        Apply();
    }

    // ---- Showing the current state ----

    void LoadPattern()
    {
        _loading = true;
        var design = CurrentDesign;
        var effect = CurrentEffect;
        var look = effect is null ? null : _settings.LookFor(effect);

        ShowPage(settings: false);
        SelectRow();
        LightsBox.IsChecked = _settings.LightsOn;
        TitleText.Text = effect?.Name;
        TitleText.Visibility = Show(effect is not null);
        NameBox.Text = design?.Name ?? "";
        NameBox.Tag = design?.Id; // the design being named, which is not always the active one
        NameBox.Visibility = DesignActions.Visibility = KeyPanel.Visibility = Show(design is not null);
        AboutText.Text = effect?.Description ?? "Click a key or drag a box to select keys. Hold Ctrl to add more.";
        _board.Editing = design is not null;

        _main.Visibility = Show(effect?.Uses.HasFlag(Slots.Main) == true);
        _accent.Visibility = Show(effect?.Uses.HasFlag(Slots.Accent) == true);
        _background.Visibility = Show(design is not null || effect?.Uses.HasFlag(Slots.Background) == true);
        if (look is not null) (_main.Color, _accent.Color) = (look.Main, look.Accent);
        _background.Color = design?.Background ?? look!.Background;
        BuildPresets(effect);
        SpeedPanel.Visibility = Show(effect?.Id != "solid");
        SpeedSlider.Value = design?.Speed ?? look!.Speed;
        BrightnessSlider.Value = _settings.Brightness;
        CloseVantageBox.IsChecked = _settings.CloseVantage;
        RestartVantageBox.IsChecked = _settings.RestartVantageOnExit;
        _loading = false;
        LoadKeyControls();
        RefreshLabels();
    }

    void BuildPresets(EffectInfo? effect)
    {
        PresetPanel.Children.Clear();
        PresetPanel.Visibility = Show(effect?.Presets.Count > 0);
        foreach (var preset in effect?.Presets ?? [])
        {
            var swatch = new UniformGrid { Rows = 1, Height = 16, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            void Add(Slots slot, string color)
            {
                if (effect!.Uses.HasFlag(slot)) swatch.Children.Add(new Border { Width = 13, Background = (Brush)new BrushConverter().ConvertFromString(color)! });
            }
            Add(Slots.Main, preset.Main);
            Add(Slots.Accent, preset.Accent);
            Add(Slots.Background, preset.Background);
            var chip = new Button
            {
                Tag = preset, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(9, 5, 11, 5),
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { swatch, new TextBlock { Text = preset.Name, FontSize = 13 } } },
            };
            AutomationProperties.SetName(chip, preset.Name);
            chip.Click += (_, _) =>
            {
                (_main.Color, _accent.Color, _background.Color) = (preset.Main, preset.Accent, preset.Background);
                EditLook(l => l with { Main = preset.Main, Accent = preset.Accent, Background = preset.Background });
            };
            PresetPanel.Children.Add(chip);
        }
    }

    static Visibility Show(bool on) => on ? Visibility.Visible : Visibility.Collapsed;

    void RefreshLabels()
    {
        SpeedLabel.Text = $"Speed {SpeedSlider.Value:0.0}x";
        BrightnessLabel.Text = $"Brightness {_settings.Brightness:P0}";
        ResetButton.Visibility = Show(CurrentEffect is { } e && _settings.LookFor(e) != e.Default);
        if (CurrentEffect is { } effect)
        {
            var look = _settings.LookFor(effect);
            foreach (Button chip in PresetPanel.Children)
            {
                var on = chip.Tag is Preset p && (p.Main, p.Accent, p.Background) == (look.Main, look.Accent, look.Background);
                chip.BorderBrush = on ? Brushes.White : Brushes.Transparent;
                AutomationProperties.SetItemStatus(chip, on ? "Selected" : "");
            }
        }
        UndoButton.IsEnabled = _undo.Count > 0;
        OnLabel.Text = $"On {OnSlider.Value / 1000:0.00} s";
        OffLabel.Text = $"Off {OffSlider.Value / 1000:0.00} s";
        DelayLabel.Text = $"Start delay {DelaySlider.Value / 1000:0.00} s";
    }

    void LoadKeyControls()
    {
        if (CurrentDesign is not { } design) return;
        var count = _board.Selected.Count;
        KeyControls.IsEnabled = count > 0;
        SelectionText.Text = count switch
        {
            0 when design.Keys.Count == 0 => "This design is empty, so the keyboard is dark. Select some keys, then pick a color.",
            0 => "No keys selected.",
            1 => "1 key selected. Changes apply right away.",
            _ => $"{count} keys selected. Changes apply right away.",
        };
        var style = Layout.Keys.Where(k => _board.Selected.Contains(k.Code)).Select(k => design.Keys.GetValueOrDefault(k.Code)).FirstOrDefault(s => s is not null);
        _loading = true;
        if (style is not null)
        {
            _keyColor.Color = style.Color;
            OnSlider.Value = style.OnMs;
            if (style.OffMs > 0) OffSlider.Value = style.OffMs;
            DelaySlider.Value = style.DelayMs;
        }
        ModeBox.SelectedIndex = style is null || style.OffMs == 0 ? 0 : style.Fade ? 2 : 1;
        TimingPanel.Visibility = Show(ModeBox.SelectedIndex > 0);
        _loading = false;
        RefreshLabels();
    }

    void DrawPreview()
    {
        var frame = _engine.LastFrame;
        if (ReferenceEquals(frame, _drawn) || WindowState == WindowState.Minimized || PatternPage.Visibility != Visibility.Visible) return;
        _drawn = frame;
        _board.Show(frame);
    }

    void RefreshStatus()
    {
        if (_vantageNote is not null && !Vantage.IsRunning()) _vantageNote = null;
        var problem = _engine.Connected || _engine.Problem is null ? null : $"The keyboard is not responding. Retrying… ({_engine.Problem})";
        ProblemText.Text = string.Join("\n", new[] { _saveProblem, problem, _vantageNote }.Where(t => t is not null));
        ProblemText.Visibility = Show(ProblemText.Text != "");
        if (SettingsPage.Visibility != Visibility.Visible) return;
        VantageText.Text = _vantageNote ?? (Vantage.IsRunning()
            ? "Vantage is open. It may change the lights while Keyboard Light is running."
            : "Vantage is closed. Fn keys and performance modes keep working without it.");
    }

    // ---- Changes ----

    void Apply()
    {
        _engine.Apply(_settings);
        RefreshLabels();
        StateApplied?.Invoke();
        _save.Stop();
        _save.Start();
    }

    void EditLook(Func<Look, Look> change)
    {
        if (CurrentEffect is not { } e) return;
        var look = change(_settings.LookFor(e));
        if (look == e.Default) _settings.Looks.Remove(e.Id); else _settings.Looks[e.Id] = look;
        Apply();
    }

    /// <summary>Changes the selected keys. Repeated edits of the same kind, such as a slider drag, undo together.</summary>
    void EditKeys(string kind, Func<KeyStyle, KeyStyle>? change)
    {
        if (CurrentDesign is not { } design || _board.Selected.Count == 0) return;
        var now = Environment.TickCount64;
        if (kind != _lastEdit || now - _lastEditAt > 1000 || _undo.Count == 0) _undo.Push(new(design.Keys));
        (_lastEdit, _lastEditAt) = (kind, now);
        foreach (var code in _board.Selected)
            if (change is null) design.Keys.Remove(code);
            else design.Keys[code] = change(design.Keys.GetValueOrDefault(code) ?? new KeyStyle(_keyColor.Color));
        Apply();
    }

    public void SaveNow()
    {
        CommitName();
        _save.Stop();
        DrawThumb(_settings.Active);
        try
        {
            _settings.Save(Settings.DefaultPath);
            _saveProblem = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"Saving failed: {e}");
            _saveProblem = $"Your changes could not be saved: {e.Message}";
        }
        RefreshStatus();
    }

    public void SetLights(bool on)
    {
        _settings.LightsOn = on;
        _loading = true;
        LightsBox.IsChecked = on;
        _loading = false;
        Apply();
    }

    void OnLights(object sender, RoutedEventArgs e)
    {
        if (!_loading) SetLights(LightsBox.IsChecked == true);
    }

    void OnSpeed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        var speed = Math.Round(SpeedSlider.Value, 1);
        if (CurrentDesign is { } d) { d.Speed = speed; Apply(); }
        else EditLook(l => l with { Speed = speed });
    }

    void OnBrightness(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.Brightness = Math.Round(BrightnessSlider.Value, 2);
        Apply();
    }

    void OnReset(object sender, RoutedEventArgs e)
    {
        _settings.Looks.Remove(_settings.Active);
        LoadPattern();
        Apply();
    }

    void OnMode(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        var mode = ModeBox.SelectedIndex;
        TimingPanel.Visibility = Show(mode > 0);
        EditKeys("mode", s => s with
        {
            OnMs = (int)OnSlider.Value, DelayMs = (int)DelaySlider.Value,
            OffMs = mode == 0 ? 0 : (int)OffSlider.Value, Fade = mode == 2,
        });
    }

    void OnTiming(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        var ms = (int)Math.Round(e.NewValue);
        if (sender == OnSlider) EditKeys("on", s => s with { OnMs = ms });
        else if (sender == OffSlider) EditKeys("off", s => s with { OffMs = ms });
        else EditKeys("delay", s => s with { DelayMs = ms });
    }

    void OnClearKeys(object sender, RoutedEventArgs e)
    {
        EditKeys("clear", null);
        LoadKeyControls();
    }

    void OnUndo(object sender, RoutedEventArgs e)
    {
        if (CurrentDesign is not { } design || !_undo.TryPop(out var keys)) return;
        design.Keys = keys;
        _lastEdit = "";
        Apply();
        LoadKeyControls();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (CurrentDesign is null || Keyboard.FocusedElement is TextBox || PatternPage.Visibility != Visibility.Visible) return;
        var ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        if (ctrl && e.Key == Key.Z) OnUndo(this, e);
        else if (ctrl && e.Key == Key.A) _board.Select(Layout.Keys.Select(k => k.Code));
        else if (e.Key == Key.Delete) OnClearKeys(this, e);
        else if (e.Key == Key.Escape) _board.Select([]);
        else return;
        e.Handled = true;
    }

    // ---- Designs ----

    void AddDesign(Design design)
    {
        _settings.Designs.Add(design);
        BuildList();
        Activate(design.Id);
    }

    void OnNew(object sender, RoutedEventArgs e)
    {
        AddDesign(new Design { Name = _settings.NewDesignName("My design") });
        NameBox.Focus();
        NameBox.SelectAll();
    }

    void OnDuplicate(object sender, RoutedEventArgs e)
    {
        if (CurrentDesign is { } d) AddDesign(d.Copy(_settings.NewDesignName(d.Name + " copy")));
    }

    void OnDelete(object sender, RoutedEventArgs e)
    {
        if (CurrentDesign is not { } d) return;
        if (MessageBox.Show(this, $"Delete \"{d.Name}\"? This can't be undone.", "Delete design", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        _settings.Designs.Remove(d);
        _thumbs.Remove(d.Id);
        _settings.Active = _settings.Designs.LastOrDefault()?.Id ?? EffectCatalog.All[0].Id;
        BuildList();
        Activate(_settings.Active);
    }

    void OnRename(object sender, RoutedEventArgs e) => CommitName();

    /// <summary>
    /// Updates the row in place: rebuilding the list here would swallow the click that moved
    /// focus away from the name box.
    /// </summary>
    void CommitName()
    {
        if (NameBox.Tag is not string id || _settings.FindDesign(id) is not { } d) return;
        var name = NameBox.Text.Trim();
        if (name == "" || name == d.Name) { NameBox.Text = d.Name; return; }
        d.Name = NameBox.Text = name;
        var row = PatternList.Items.Cast<ListBoxItem>().First(i => (string?)i.Tag == d.Id);
        AutomationProperties.SetName(row, name);
        ((DockPanel)row.Content).Children.OfType<TextBlock>().Single().Text = name;
        Apply();
    }

    void OnNameKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) NameBox.Text = CurrentDesign?.Name ?? "";
        if (e.Key is Key.Enter or Key.Escape) { ReselectRow(); (PatternList.SelectedItem as ListBoxItem)?.Focus(); }
    }

    // ---- Settings page ----

    void ShowPage(bool settings)
    {
        SettingsPage.Visibility = Show(settings);
        PatternPage.Visibility = Show(!settings);
        SettingsButton.Content = settings ? "Back to pattern" : "Settings";
        if (settings) RefreshStatus();
    }

    void OnSettings(object sender, RoutedEventArgs e)
    {
        if (SettingsPage.Visibility == Visibility.Visible) { LoadPattern(); return; }
        ShowPage(true);
        // With nothing selected, clicking any pattern, even the current one, leaves this page.
        _loading = true;
        PatternList.SelectedItem = null;
        _loading = false;
        StartupBox.IsEnabled = StartupTasks.IsInstalled;
        SetStartupBox(StartupTasks.StartsAtLogon);
        StartupText.Text = StartupTasks.IsInstalled
            ? "Opens quietly at sign-in and restores your last pattern."
            : "Available once the app is installed. Run Install.cmd first.";
    }

    void OnOption(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.CloseVantage = CloseVantageBox.IsChecked == true;
        _settings.RestartVantageOnExit = RestartVantageBox.IsChecked == true;
        Apply();
    }

    void OnStartup(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var wanted = StartupBox.IsChecked == true;
        if (StartupTasks.SetStartAtLogon(wanted))
        {
            StartupText.Text = wanted ? "Opens quietly at sign-in and restores your last pattern." : "Keyboard Light no longer opens at sign-in.";
            return;
        }
        SetStartupBox(!wanted);
        StartupText.Text = "Windows did not accept the change. Please try again and allow the admin prompt.";
    }

    void SetStartupBox(bool on)
    {
        _loading = true;
        StartupBox.IsChecked = on;
        _loading = false;
    }

    void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(Settings.Folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Settings.Folder}\""))?.Dispose();
    }

    // Closing the window keeps the lights running; Exit is in the tray menu.
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!Dispatcher.HasShutdownStarted) { e.Cancel = true; Hide(); }
        base.OnClosing(e);
    }
}
