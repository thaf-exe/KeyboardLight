using System.Numerics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace KeyboardLight.App;

/// <summary>A color swatch that opens a picker: shade square, hue bar, hex box and presets.</summary>
sealed class ColorButton : Button
{
    const double Size = 200, HueWidth = 20;
    static readonly string[] Presets =
        ["#FFFFFF", "#FF2020", "#FF7A00", "#FFD000", "#30FF40", "#00FFC8", "#00A8FF", "#3040FF", "#9A30FF", "#FF30B0", "#000000"];

    readonly SolidColorBrush _swatch = new();
    readonly SolidColorBrush _hueBrush = new();
    readonly Border _shadeDot = Dot(14, 7), _hueMark = Dot(HueWidth + 6, 3);
    readonly TextBox _hex = new() { Width = 140, MaxLength = 7, HorizontalAlignment = HorizontalAlignment.Left };
    readonly Popup _popup;
    double _h, _s, _v;
    string _color = "#FFFFFF";
    bool _writing;

    /// <summary>Raised only when the user picks a color.</summary>
    public event Action<string>? Picked;

    public ColorButton(string label)
    {
        SetResourceReference(StyleProperty, typeof(Button)); // derived controls don't pick up the theme style by themselves
        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        var square = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(5), Background = _swatch, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 9, 0) };
        Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { square, text } };
        AutomationProperties.SetName(this, label);
        Margin = new Thickness(0, 0, 10, 8);

        _popup = new Popup { PlacementTarget = this, Placement = PlacementMode.Top, VerticalOffset = -6, StaysOpen = false, AllowsTransparency = true, Child = BuildPicker() };
        // The click that dismisses the popup also reaches this button, so toggle on the state before it.
        var wasOpen = false;
        PreviewMouseLeftButtonDown += (_, _) => wasOpen = _popup.IsOpen;
        Click += (_, _) => { _popup.IsOpen = !wasOpen; wasOpen = false; };
        _popup.Opened += (_, _) => { _hex.Focus(); _hex.SelectAll(); };
        _popup.Closed += (_, _) => Refresh(); // drops a half-typed hex value
        Color = _color;
    }

    public string Color
    {
        get => _color;
        set
        {
            var c = Core.Colors.Parse(value);
            _color = Core.Colors.ToHex(c);
            (_h, _s, _v) = ToHsv(c, _h);
            Refresh();
        }
    }

    static Border Dot(double width, double radius) => new()
    {
        Width = width, Height = radius * 2, CornerRadius = new CornerRadius(radius), IsHitTestVisible = false,
        BorderBrush = Brushes.White, BorderThickness = new Thickness(2),
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 3, ShadowDepth = 0 },
    };

    Border BuildPicker()
    {
        var shade = new Canvas { Width = Size, Height = Size, Background = Brushes.Transparent, Cursor = Cursors.Cross };
        void Layer(Brush b) => shade.Children.Add(new System.Windows.Shapes.Rectangle { Width = Size, Height = Size, RadiusX = 6, RadiusY = 6, Fill = b, IsHitTestVisible = false });
        Layer(_hueBrush);
        Layer(new LinearGradientBrush(System.Windows.Media.Colors.White, System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 0));
        Layer(new LinearGradientBrush(System.Windows.Media.Color.FromArgb(0, 0, 0, 0), System.Windows.Media.Colors.Black, 90));
        shade.Children.Add(_shadeDot);
        Drag(shade, p => { _s = p.X / Size; _v = 1 - p.Y / Size; });

        var stops = new GradientStopCollection(Enumerable.Range(0, 7).Select(i => new GradientStop(ToColor(FromHsv(i / 6.0, 1, 1)), i / 6.0)));
        var hue = new Canvas { Width = HueWidth, Height = Size, Margin = new Thickness(14, 0, 3, 0), Background = Brushes.Transparent, Cursor = Cursors.SizeNS };
        hue.Children.Add(new System.Windows.Shapes.Rectangle { Width = HueWidth, Height = Size, RadiusX = 5, RadiusY = 5, Fill = new LinearGradientBrush(stops, 90), IsHitTestVisible = false });
        hue.Children.Add(_hueMark);
        Drag(hue, p => _h = Math.Min(p.Y / Size, 0.9999));

        AutomationProperties.SetName(_hex, "Hex color");
        _hex.TextChanged += (_, _) =>
        {
            if (_writing || !Core.Colors.TryParse(_hex.Text, out var c)) return;
            (_h, _s, _v) = ToHsv(c, _h);
            Commit(keepText: true);
        };
        _hex.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Escape) _popup.IsOpen = false; };

        var presets = new UniformGrid { Columns = Presets.Length, Margin = new Thickness(0, 12, 0, 12) };
        foreach (var p in Presets)
        {
            var b = new Border { Height = 18, CornerRadius = new CornerRadius(4), Margin = new Thickness(1.5, 0, 1.5, 0), Background = new SolidColorBrush(ToColor(Core.Colors.Parse(p))), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
            b.MouseLeftButtonDown += (_, _) => { (_h, _s, _v) = ToHsv(Core.Colors.Parse(p), _h); Commit(); };
            presets.Children.Add(b);
        }

        return new Border
        {
            Background = (Brush)Application.Current.Resources["Panel"], BorderBrush = (Brush)Application.Current.Resources["Line"],
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14),
            Child = new StackPanel { Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { shade, hue } }, presets, _hex } },
        };
    }

    void Drag(Canvas area, Action<Point> set)
    {
        void Move(MouseEventArgs e)
        {
            var p = e.GetPosition(area);
            set(new Point(Math.Clamp(p.X, 0, Size), Math.Clamp(p.Y, 0, Size)));
            Commit();
        }
        area.MouseLeftButtonDown += (_, e) => { area.CaptureMouse(); Move(e); e.Handled = true; };
        area.MouseMove += (_, e) => { if (area.IsMouseCaptured) Move(e); };
        area.MouseLeftButtonUp += (_, _) => area.ReleaseMouseCapture();
    }

    void Commit(bool keepText = false)
    {
        _color = Core.Colors.ToHex(FromHsv(_h, _s, _v));
        Refresh(keepText);
        Picked?.Invoke(_color);
    }

    void Refresh(bool keepText = false)
    {
        _swatch.Color = ToColor(Core.Colors.Parse(_color));
        _hueBrush.Color = ToColor(FromHsv(_h, 1, 1));
        Canvas.SetLeft(_shadeDot, _s * Size - 7);
        Canvas.SetTop(_shadeDot, (1 - _v) * Size - 7);
        Canvas.SetLeft(_hueMark, -3);
        Canvas.SetTop(_hueMark, _h * Size - 3);
        if (keepText) return;
        _writing = true;
        _hex.Text = _color;
        _writing = false;
    }

    static Color ToColor(Vector3 c) => System.Windows.Media.Color.FromRgb((byte)MathF.Round(c.X * 255), (byte)MathF.Round(c.Y * 255), (byte)MathF.Round(c.Z * 255));

    static Vector3 FromHsv(double h, double s, double v)
    {
        double C(double n)
        {
            var k = (n + h * 6) % 6;
            return v - v * s * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1));
        }
        return new Vector3((float)C(5), (float)C(3), (float)C(1));
    }

    /// <summary>Greys have no hue of their own, so the previous one is kept.</summary>
    static (double, double, double) ToHsv(Vector3 c, double oldHue)
    {
        double max = Math.Max(c.X, Math.Max(c.Y, c.Z)), range = max - Math.Min(c.X, Math.Min(c.Y, c.Z));
        if (range < 1e-6) return (oldHue, 0, max);
        var h = max == c.X ? (c.Y - c.Z) / range : max == c.Y ? (c.Z - c.X) / range + 2 : (c.X - c.Y) / range + 4;
        return ((h / 6 + 1) % 1, range / max, max);
    }
}
