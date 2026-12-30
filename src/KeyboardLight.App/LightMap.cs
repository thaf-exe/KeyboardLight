using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KeyboardLight.Core;

namespace KeyboardLight.App;

/// <summary>
/// A tiny picture of the keyboard's light, two pixels per key unit. The glow version has an empty
/// margin so light fades out past the edge; the thumbnail version fills gaps with the nearest key.
/// </summary>
sealed class LightMap
{
    public const double GlowPad = 1;
    static readonly Rgb Floor = new(12, 13, 17); // matches the board background

    readonly int _w, _h;
    readonly int[] _keyAt;
    readonly byte[] _pixels;
    public WriteableBitmap Image { get; }

    public LightMap(bool glow)
    {
        var pad = glow ? GlowPad : 0;
        _w = (int)((Layout.Width + pad * 2) * 2);
        _h = (int)(((glow ? Layout.Height : 6) + pad * 2) * 2);
        _pixels = new byte[_w * _h * 4];
        _keyAt = new int[_w * _h];
        Image = new WriteableBitmap(_w, _h, 96, 96, PixelFormats.Bgr32, null);

        for (var i = 0; i < _keyAt.Length; i++)
        {
            double x = (i % _w + 0.5) / 2 - pad, y = (i / _w + 0.5) / 2 - pad;
            var key = Enumerable.Range(0, Layout.Keys.Count).MinBy(k => Distance(Layout.Keys[k], x, y));
            _keyAt[i] = !glow || Distance(Layout.Keys[key], x, y) == 0 ? key : -1;
        }
    }

    static double Distance(Key k, double x, double y)
    {
        double dx = Math.Max(0, Math.Max(k.X - x, x - k.X - k.W)), dy = Math.Max(0, Math.Max(k.Y - y, y - k.Y - k.H));
        return dx * dx + dy * dy;
    }

    public void Draw(IReadOnlyList<Rgb> colors)
    {
        for (var i = 0; i < _keyAt.Length; i++)
        {
            var c = _keyAt[i] < 0 ? Floor : colors[_keyAt[i]];
            _pixels[i * 4] = Math.Max(c.B, Floor.B);
            _pixels[i * 4 + 1] = Math.Max(c.G, Floor.G);
            _pixels[i * 4 + 2] = Math.Max(c.R, Floor.R);
        }
        Image.WritePixels(new System.Windows.Int32Rect(0, 0, _w, _h), _pixels, _w * 4, 0);
    }

    /// <summary>Runs an effect ahead a few seconds and keeps its brightest moment.</summary>
    public void DrawThumbnail(Effect effect, Palette palette)
    {
        var frame = new Vector3[Layout.Keys.Count];
        var best = new Vector3[frame.Length];
        var most = -1f;
        for (var i = 0; i < 140; i++)
        {
            effect.Render(i / 20.0, 1 / 20.0, palette, frame);
            var light = 0f;
            foreach (var c in frame) light += Math.Min(1, c.Length());
            if (i < 30 || light <= most) continue;
            most = light;
            frame.CopyTo(best, 0);
        }
        Draw([.. best.Select(ToRgb)]);
    }

    static Rgb ToRgb(Vector3 c)
    {
        c = Vector3.Clamp(c, Vector3.Zero, Vector3.One) * 255;
        return new Rgb((byte)c.X, (byte)c.Y, (byte)c.Z);
    }
}
