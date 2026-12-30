using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using KeyboardLight.Core;
using Key = KeyboardLight.Core.Key;

namespace KeyboardLight.App;

/// <summary>Live keyboard preview. In edit mode keys are picked by click, Ctrl+click or dragging a box.</summary>
sealed class KeyboardView : Viewbox
{
    const double Unit = 52, Margin_ = LightMap.GlowPad * Unit;
    static readonly Color Cap = Color.FromRgb(27, 28, 35);
    static readonly Brush Edge = new SolidColorBrush(Color.FromRgb(52, 54, 65));

    readonly List<(Key Key, Border Box, SolidColorBrush Fill, SolidColorBrush Ink)> _keys = [];
    readonly LightMap _glow = new(glow: true);
    readonly Canvas _canvas = new() { Background = Brushes.Transparent, Focusable = true, FocusVisualStyle = null };
    readonly Rectangle _box = new() { Stroke = Brushes.White, StrokeThickness = 1.5, StrokeDashArray = [4, 3], Fill = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    Point? _start;
    HashSet<ushort> _before = [];
    bool _editing;

    public HashSet<ushort> Selected { get; private set; } = [];
    public event Action? SelectionChanged;

    public KeyboardView()
    {
        _canvas.Width = Layout.Width * Unit + Margin_ * 2;
        _canvas.Height = Layout.Height * Unit + Margin_ * 2;
        System.Windows.Automation.AutomationProperties.SetName(_canvas, "Keyboard preview");

        // The low-resolution map stretched smoothly behind the caps reads as light spilling out.
        var glow = new Image { Source = _glow.Image, Width = _canvas.Width, Height = _canvas.Height, Stretch = Stretch.Fill, IsHitTestVisible = false };
        RenderOptions.SetBitmapScalingMode(glow, BitmapScalingMode.Linear);
        Place(glow, 0, 0);

        foreach (var key in Layout.Keys)
        {
            SolidColorBrush fill = new(Cap), ink = new(System.Windows.Media.Colors.Gray);
            var box = new Border
            {
                Width = key.W * Unit - 6, Height = key.H * Unit - 6, CornerRadius = new CornerRadius(7),
                BorderThickness = new Thickness(1.5), BorderBrush = Edge, Background = fill, IsHitTestVisible = false,
                Child = new TextBlock { Text = key.Label, FontSize = 13, Foreground = ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            Place(box, Margin_ + key.X * Unit + 3, Margin_ + key.Y * Unit + 3);
            _keys.Add((key, box, fill, ink));
        }
        _canvas.Children.Add(_box);
        Child = _canvas;

        _canvas.MouseLeftButtonDown += OnDown;
        _canvas.MouseMove += OnMove;
        _canvas.MouseLeftButtonUp += (_, _) => _canvas.ReleaseMouseCapture();
        _canvas.LostMouseCapture += (_, _) => { _start = null; _box.Visibility = Visibility.Collapsed; };
    }

    void Place(UIElement e, double x, double y)
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        _canvas.Children.Add(e);
    }

    public bool Editing
    {
        get => _editing;
        set
        {
            _editing = value;
            _canvas.Cursor = value ? Cursors.Cross : null;
            if (!value) Select([]);
        }
    }

    public void Show(IReadOnlyList<Rgb> frame)
    {
        _glow.Draw(frame);
        for (var i = 0; i < _keys.Count; i++)
        {
            var c = frame[i];
            _keys[i].Fill.Color = Color.FromRgb(Mix(Cap.R, c.R), Mix(Cap.G, c.G), Mix(Cap.B, c.B));
            var bright = c.R * 0.3 + c.G * 0.59 + c.B * 0.11 > 140;
            _keys[i].Ink.Color = bright ? Color.FromRgb(12, 12, 16) : Color.FromRgb(205, 207, 218);
        }
        static byte Mix(byte cap, byte light) => (byte)Math.Min(255, cap * (1 - light / 255.0) + light * 0.95);
    }

    public void Select(IEnumerable<ushort> codes)
    {
        Selected = [.. codes];
        foreach (var k in _keys)
        {
            var on = Selected.Contains(k.Key.Code);
            k.Box.BorderBrush = on ? Brushes.White : Edge;
            k.Box.BorderThickness = new Thickness(on ? 3 : 1.5);
        }
        SelectionChanged?.Invoke();
    }

    void OnDown(object sender, MouseButtonEventArgs e)
    {
        if (!_editing) return;
        _canvas.Focus();
        var add = (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0;
        _before = add ? [.. Selected] : [];
        _start = e.GetPosition(_canvas);
        _canvas.CaptureMouse();
        if (At(_start.Value) is { } hit)
        {
            var next = new HashSet<ushort>(_before);
            if (!next.Remove(hit.Code)) next.Add(hit.Code);
            Select(next);
        }
        else Select(_before);
    }

    void OnMove(object sender, MouseEventArgs e)
    {
        if (_start is not { } start) return;
        var area = new Rect(start, e.GetPosition(_canvas));
        if (_box.Visibility != Visibility.Visible && area.Width < 6 && area.Height < 6) return;
        _box.Visibility = Visibility.Visible;
        (_box.Width, _box.Height) = (area.Width, area.Height);
        Canvas.SetLeft(_box, area.X);
        Canvas.SetTop(_box, area.Y);
        Select(_before.Concat(_keys.Where(k => area.IntersectsWith(Bounds(k.Key))).Select(k => k.Key.Code)));
    }

    static Rect Bounds(Key k) => new(Margin_ + k.X * Unit + 3, Margin_ + k.Y * Unit + 3, k.W * Unit - 6, k.H * Unit - 6);
    static Key? At(Point p) => Layout.Keys.FirstOrDefault(k => Bounds(k).Contains(p));
}
