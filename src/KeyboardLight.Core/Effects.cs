using System.Numerics;

namespace KeyboardLight.Core;

/// <summary>Colours an effect may use, each component 0..1.</summary>
public readonly record struct Palette(Vector3 Main, Vector3 Accent, Vector3 Background);

public abstract class Effect
{
    protected static readonly IReadOnlyList<Key> Keys = Layout.Keys;
    protected readonly Random Rng = new();

    /// <summary>Fills <paramref name="o"/> (one entry per key). t and dt are seconds, already speed-scaled.</summary>
    public abstract void Render(double t, double dt, in Palette p, Vector3[] o);

    protected static float Sat(double v) => (float)Math.Clamp(v, 0, 1);
    protected static double Wave(double v) => 0.5 + 0.5 * Math.Sin(v);
    protected static void Fill(Vector3[] o, Vector3 c) => Array.Fill(o, c);

    protected static Vector3 Hue(double h)
    {
        float C(double shift) => Sat(Math.Abs((h + shift - Math.Floor(h + shift)) * 6 - 3) - 1);
        return new Vector3(C(0), C(2 / 3.0), C(1 / 3.0));
    }

    protected static double Noise(double x, double y, double t) =>
        (Math.Sin(x * 0.9 + t) + Math.Sin(y * 1.7 - t * 0.7 + x * 0.35) + Math.Sin((x + y) * 0.55 + t * 1.3)) / 6 + 0.5;
}

[Flags]
public enum Slots { None = 0, Main = 1, Accent = 2, Background = 4, All = 7 }

/// <summary>User-adjustable appearance of one effect.</summary>
public sealed record Look(string Main, string Accent, string Background, double Speed = 1)
{
    public Palette ToPalette() => new(Colors.Parse(Main), Colors.Parse(Accent), Colors.Parse(Background));
}

/// <summary>A named set of colors that suit one effect.</summary>
public sealed record Preset(string Name, string Main, string Accent, string Background);

public sealed record EffectInfo(string Id, string Name, string Group, string Description, Slots Uses, Look Default, Func<Effect> Create, params Preset[] Extra)
{
    /// <summary>The effect's own colors followed by the alternatives. Empty if it has no adjustable colors.</summary>
    public IReadOnlyList<Preset> Presets { get; } =
        Uses == Slots.None ? [] : [new Preset("Original", Default.Main, Default.Accent, Default.Background), .. Extra];
}

/// <summary>To add an effect: write an <see cref="Effect"/> class and list it here. The app picks up the rest.</summary>
public static class EffectCatalog
{
    public static readonly IReadOnlyList<EffectInfo> All =
    [
        new("shooting-stars", "Shooting stars", "Sky", "Meteors streak across a faint, twinkling sky.",
            Slots.All, new("#5AA0FF", "#B45CFF", "#00000C"), () => new ShootingStars(),
            new("Golden wish", "#FFC45A", "#FF7A3C", "#0C0400"),
            new("Emerald", "#46FFB0", "#3CC8FF", "#000C08"),
            new("Rose", "#FF7AB4", "#FFC8A0", "#10000A"),
            new("Ice", "#E0F4FF", "#7AC8FF", "#000A14"),
            new("Cosmic candy", "#FF5AE6", "#5AF0FF", "#08000F")),
        new("constellations", "Constellations", "Sky", "Orion, the Big Dipper and others are drawn star by star.",
            Slots.All, new("#9CC4FF", "#7A3CFF", "#00000C"), () => new Constellations(),
            new("Old gold", "#FFE0A0", "#C87828", "#0A0500"),
            new("Teal chart", "#B4FFF0", "#009C96", "#000A0C"),
            new("Rose", "#FFD2E6", "#E63C82", "#0E0008"),
            new("Frost", "#FFFFFF", "#5AA0DC", "#000A18"),
            new("Violet dusk", "#FFC8A0", "#A046FF", "#0A0014")),
        new("moonrise", "Moonrise", "Sky", "A glowing moon climbs, crosses the keys and sets.",
            Slots.All, new("#FFF6DC", "#7A9CFF", "#04081E"), () => new Moonrise(),
            new("Harvest moon", "#FFB450", "#FF6428", "#140600"),
            new("Blue moon", "#C8E6FF", "#2878FF", "#000A28"),
            new("Rose moon", "#FFDCE6", "#FF5A96", "#16040E"),
            new("Jade moon", "#E6FFDC", "#32C88C", "#001410"),
            new("Eclipse", "#FF5028", "#A01400", "#0A0002")),
        new("nebula", "Nebula", "Sky", "Clouds of color fold slowly through each other, dotted with stars.",
            Slots.All, new("#FF3CA0", "#3C64FF", "#08001A"), () => new Nebula(),
            new("Emerald cloud", "#00E696", "#0078C8", "#000C14"),
            new("Ember cloud", "#FF6428", "#B41E78", "#100008"),
            new("Ice cloud", "#78DCFF", "#7864FF", "#000A1E"),
            new("Golden dust", "#FFB43C", "#C83C5A", "#0E0406"),
            new("Orchid", "#D26EFF", "#FF82AA", "#0C0016")),
        new("twinkle", "Twinkling night", "Sky", "Every key is a star that brightens and fades at its own pace.",
            Slots.All, new("#A8C8FF", "#FFD9A0", "#00000A"), () => new Twinkle(),
            new("Fairy lights", "#FFC878", "#FF9650", "#0C0400"),
            new("Berry", "#FF64A0", "#A05AFF", "#0C0008"),
            new("Mint", "#96FFD2", "#64D2FF", "#000C0A"),
            new("Snow globe", "#FFFFFF", "#A0D2FF", "#06101E"),
            new("Festive", "#FF3228", "#28DC50", "#060400")),
        new("aurora", "Aurora", "Sky", "Slow curtains of light drift over the keys.",
            Slots.All, new("#00FF8C", "#7A2CFF", "#000008"), () => new Aurora(),
            new("Pink sky", "#FF50AA", "#7850FF", "#0A0010"),
            new("Polar blue", "#28C8FF", "#1E50FF", "#000814"),
            new("Sunrise", "#FF8C3C", "#FF3C78", "#0C0204"),
            new("Lagoon", "#00FFC8", "#0096FF", "#000A0C"),
            new("Citrus", "#C8FF3C", "#00C878", "#040A00")),
        new("fireflies", "Fireflies", "Nature", "Warm lights wander through a dark meadow.",
            Slots.All, new("#FFDC50", "#B4FF3C", "#021206"), () => new Fireflies(),
            new("Blue ghosts", "#64C8FF", "#A0FFFF", "#000A18"),
            new("Embers", "#FF8C28", "#FF4614", "#100300"),
            new("Fairies", "#FF8CDC", "#BE8CFF", "#0C0414"),
            new("Lanterns", "#FFB45A", "#FF6E5A", "#060A1E"),
            new("Moon moths", "#F0F5FF", "#AAD2FF", "#060E1A")),
        new("snowfall", "Snowfall", "Nature", "Soft flakes drift down and settle along the bottom rows.",
            Slots.All, new("#FFFFFF", "#82BEFF", "#0A1E3C"), () => new Drift(16, 0.25, 0.9, 0.9, 0.75, bed: true),
            new("Evening snow", "#FFE6D2", "#8C78FF", "#160E32"),
            new("Mint frost", "#E6FFFA", "#50DCC8", "#042823"),
            new("Pink snow", "#FFF0F8", "#FF8CBE", "#32081E"),
            new("Golden hour", "#FFF0D2", "#FFAA5A", "#321404"),
            new("Arctic night", "#DCF0FF", "#1E64DC", "#000A20")),
        new("blossom", "Cherry blossom", "Nature", "Petals float past on a gentle breeze.",
            Slots.All, new("#FF8CBE", "#FFE1EB", "#5F1639"), () => new Drift(20, 1.3, 0.8, 1.2, 0.85, bed: false),
            new("Autumn leaves", "#FF781E", "#FFC83C", "#280A00"),
            new("Lavender", "#B48CFF", "#E6D2FF", "#2D1455"),
            new("Spring leaves", "#78E650", "#E1FFA0", "#082008"),
            new("Bluebell", "#6EA0FF", "#C8E1FF", "#0C2364"),
            new("Peach", "#FFAA78", "#FFE6C8", "#5F2814")),
        new("rain", "Rain", "Nature", "Drops fall down the keyboard and leave a short trail.",
            Slots.All, new("#1E78FF", "#60F0FF", "#000008"), () => new Rain(),
            new("Neon rain", "#FF28C8", "#28F0FF", "#08000E"),
            new("Green code", "#00FF50", "#B4FFB4", "#000800"),
            new("Golden rain", "#FFB428", "#FFE6A0", "#0A0400"),
            new("Silver", "#B4C8E6", "#FFFFFF", "#060A10"),
            new("Violet storm", "#8246FF", "#DCB4FF", "#080010")),
        new("ripples", "Ripples", "Nature", "Rings spread out from random points.",
            Slots.All, new("#00B4FF", "#FF3C96", "#000008"), () => new Ripples(),
            new("Koi pond", "#FF7828", "#FFF0DC", "#001A1E"),
            new("Lily pad", "#3CDC78", "#FF96C8", "#00140C"),
            new("Moonlit", "#C8DCFF", "#5078FF", "#020A1E"),
            new("Lavender", "#AA78FF", "#FFB4E6", "#0C0418"),
            new("Citrus", "#FFD21E", "#5AE678", "#0A0A00")),
        new("ocean", "Ocean", "Nature", "A rolling swell with bright foam on top.",
            Slots.All, new("#0046FF", "#64FFF0", "#000006"), () => new Ocean(),
            new("Tropical", "#00B4AA", "#C8FFDC", "#001414"),
            new("Sunset sea", "#C8285A", "#FFB45A", "#0E0414"),
            new("Arctic", "#3C96DC", "#FFFFFF", "#000C1C"),
            new("Deep violet", "#5A1EDC", "#E696FF", "#06000F"),
            new("Emerald", "#008C50", "#B4FF96", "#000A06")),
        new("fire", "Fire", "Nature", "Flames lick up from the space bar.",
            Slots.All, new("#FF1E00", "#FFB428", "#000000"), () => new Fire(),
            new("Blue flame", "#0A3CFF", "#78DCFF", "#000004"),
            new("Green flame", "#00A028", "#C8FF50", "#000400"),
            new("Violet flame", "#8200FF", "#FF82F0", "#040008"),
            new("Pink flame", "#FF0A5A", "#FFB4A0", "#080002"),
            new("White heat", "#FF8C32", "#FFF5DC", "#0A0200")),
        new("silk", "Silk", "Ambient", "Three colors flow into each other like folds of fabric.",
            Slots.All, new("#FF6E9B", "#6E78FF", "#FFB478"), () => new Silk(),
            new("Seaside", "#28C8DC", "#2864F0", "#B4FFDC"),
            new("Meadow", "#50DC78", "#14A0A0", "#F0F078"),
            new("Berries", "#E63278", "#7828D2", "#FF96AA"),
            new("Dawn", "#FFAA64", "#FF6482", "#AA96FF"),
            new("Glacier", "#A0DCFF", "#5A8CFF", "#F0FAFF")),
        new("pearl", "Pearl", "Ambient", "Pale, shifting tints with a slow shimmer. Made for a white laptop.",
            Slots.All, new("#FF8CC8", "#78BEFF", "#FFD28C"), () => new Pearl(),
            new("Mint pearl", "#6EFFBE", "#82D7FF", "#DCFFA0"),
            new("Peach pearl", "#FFA570", "#FF8CA0", "#FFDC8C"),
            new("Lilac pearl", "#AA8CFF", "#FF9BDC", "#96C3FF"),
            new("Ice pearl", "#8CD2FF", "#D2F0FF", "#96AAFF"),
            new("Opal", "#64FFD2", "#FF8CD7", "#FFEB78")),
        new("lava-lamp", "Lava lamp", "Ambient", "Heavy blobs rise, merge and sink again.",
            Slots.All, new("#FF461E", "#FFBE3C", "#2D0528"), () => new LavaLamp(),
            new("Blue lagoon", "#1EB4FF", "#78FFE6", "#050A3C"),
            new("Lime", "#5AE61E", "#E6FF5A", "#002319"),
            new("Bubblegum", "#FF50B4", "#FFBEE6", "#1E0A46"),
            new("Grape", "#8C3CFF", "#FF8CF0", "#0A0A32"),
            new("Honey", "#FFA014", "#FFEB96", "#321000")),
        new("sunset", "Sunset", "Ambient", "The sun hangs low while the sky slowly changes.",
            Slots.All, new("#FF5A32", "#FFDC78", "#3C1478"), () => new Sunset(),
            new("Pink evening", "#FF6EA0", "#FFE1BE", "#2850B4"),
            new("Desert", "#E65014", "#FFC83C", "#641428"),
            new("Tropical", "#FF6E5A", "#FFF08C", "#A01E96"),
            new("Lavender dusk", "#C882FF", "#FFD2DC", "#1E1E78"),
            new("Nordic", "#78AAFF", "#FFF0D2", "#0A2D64")),
        new("candlelight", "Candlelight", "Ambient", "Three candles flicker gently.",
            Slots.All, new("#FF780F", "#FFDC8C", "#1E0600"), () => new Candlelight(),
            new("Rose candles", "#FF5A78", "#FFD2BE", "#1E0410"),
            new("Moon candles", "#5A96FF", "#E1F0FF", "#040C23"),
            new("Forest", "#50B43C", "#F0FFA0", "#041405"),
            new("Amethyst", "#A050FF", "#FFD2FF", "#100423"),
            new("Vanilla", "#FFB464", "#FFF5DC", "#231405")),
        new("rainbow", "Rainbow wave", "Classic", "The full spectrum sweeps from left to right.",
            Slots.None, new("#FFFFFF", "#FFFFFF", "#000000"), () => new RainbowWave()),
        new("breathing", "Breathing", "Classic", "All keys fade gently between two colors.",
            Slots.Main | Slots.Background, new("#7850FF", "#FFFFFF", "#000000"), () => new Breathing(),
            new("Calm sea", "#00C8DC", "#FFFFFF", "#00285A"),
            new("Rose", "#FF82AA", "#FFFFFF", "#500A32"),
            new("Candle", "#FFAA46", "#FFFFFF", "#461000"),
            new("Forest", "#64E678", "#FFFFFF", "#003223"),
            new("Cotton candy", "#FFAADC", "#FFFFFF", "#5AAAFF")),
        new("solid", "Solid", "Classic", "One steady color.",
            Slots.Main, new("#FFFFFF", "#FFFFFF", "#000000"), () => new Solid(),
            new("Warm white", "#FFC88C", "#FFFFFF", "#000000"),
            new("Sky", "#50B4FF", "#FFFFFF", "#000000"),
            new("Mint", "#64FFB4", "#FFFFFF", "#000000"),
            new("Blush", "#FF8CB4", "#FFFFFF", "#000000"),
            new("Lavender", "#AA82FF", "#FFFFFF", "#000000"),
            new("Amber", "#FF9614", "#FFFFFF", "#000000")),
    ];

    public static EffectInfo? Find(string id) => All.FirstOrDefault(e => e.Id == id);
}

/// <summary>Dim stars that fade in and out; also the backdrop for the other sky effects.</summary>
sealed class StarField(double density, double peak)
{
    readonly double[] _phase = Layout.Keys.Select(_ => Random.Shared.NextDouble() * Math.Tau).ToArray();
    readonly double[] _rate = Layout.Keys.Select(_ => 0.5 + Random.Shared.NextDouble() * 1.5).ToArray();

    public void Add(double t, Vector3 color, Vector3[] o)
    {
        for (var i = 0; i < o.Length; i++)
        {
            var v = (Math.Sin(t * _rate[i] + _phase[i]) - (1 - density)) / density;
            if (v > 0) o[i] += color * (float)(v * v * peak);
        }
    }
}

sealed class ShootingStars : Effect
{
    sealed record Star(double X, double Y, double DX, double DY, double Speed, double Tail, Vector3 Color) { public double Dist; }

    readonly List<Star> _stars = [];
    readonly StarField _sky = new(0.25, 0.18);
    double _next;

    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        Fill(o, p.Background);
        _sky.Add(t, p.Main, o);

        if ((_next -= dt) <= 0)
        {
            _next = 0.5 + Rng.NextDouble() * 1.3;
            var angle = 0.2 + Rng.NextDouble() * 0.35;
            var dir = Rng.Next(4) == 0 ? -1 : 1;
            _stars.Add(new Star(dir > 0 ? Rng.NextDouble() * 12 - 4 : 11 + Rng.NextDouble() * 12, -1,
                dir * Math.Cos(angle), Math.Sin(angle), 13 + Rng.NextDouble() * 9, 4 + Rng.NextDouble() * 4,
                Rng.Next(3) == 0 ? p.Accent : p.Main));
        }

        foreach (var s in _stars)
        {
            s.Dist += s.Speed * dt;
            for (var i = 0; i < o.Length; i++)
            {
                double rx = Keys[i].CX - s.X, ry = Keys[i].CY - s.Y;
                var along = rx * s.DX + ry * s.DY;
                var across = Math.Abs(rx * s.DY - ry * s.DX);
                var behind = s.Dist - along;
                if (across > 0.75 || behind < -0.6 || behind > s.Tail) continue;
                var tail = behind < 0 ? 1 + behind / 0.6 : 1 - behind / s.Tail;
                var v = tail * tail * (1 - across / 0.75 * 0.6);
                var head = Math.Max(0, 1 - Math.Abs(behind) / 0.9);
                o[i] += Vector3.Lerp(s.Color, Vector3.One, (float)head * 0.8f) * (float)v;
            }
        }
        _stars.RemoveAll(s => s.Dist - s.Tail > 26);
    }
}

sealed class Constellations : Effect
{
    // Star positions in key units, then the order in which lines are drawn.
    static readonly (string Name, double[][] Stars, int[][] Lines)[] Sky =
    [
        ("Orion", [[7, 0.5], [11.5, 0.7], [8.3, 2.6], [9.3, 3], [10.3, 3.4], [7.6, 5.4], [11.8, 5.4]],
            [[0, 2], [2, 3], [3, 4], [4, 1], [1, 0], [2, 5], [4, 6], [5, 6]]),
        ("Big Dipper", [[1, 1.5], [4, 1.5], [6.5, 2.5], [9, 3.4], [9.8, 5.4], [14.5, 5.4], [15.5, 2.5]],
            [[0, 1], [1, 2], [2, 3], [3, 4], [4, 5], [5, 6], [6, 3]]),
        ("Cassiopeia", [[2.5, 1.5], [5.5, 4.5], [9, 2.5], [12, 5.4], [16, 1.5]],
            [[0, 1], [1, 2], [2, 3], [3, 4]]),
        ("Cygnus", [[16.5, 0.5], [12, 2.5], [8, 3.5], [3, 5.4], [10, 0.5], [14.5, 5.4]],
            [[0, 1], [1, 2], [2, 3], [4, 1], [1, 5]]),
        ("Leo", [[3, 5.4], [3.5, 3.4], [5.5, 2.4], [5, 0.6], [3, 0.6], [13, 2.4], [16.5, 4], [13, 4.6]],
            [[4, 3], [3, 2], [2, 1], [1, 0], [0, 7], [7, 6], [6, 5], [5, 2]]),
    ];

    const double LineTime = 0.55, Hold = 3.5, Fade = 1.2;
    readonly StarField _sky = new(0.2, 0.12);
    int _index = Random.Shared.Next(Sky.Length);
    double _clock;

    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        var (_, stars, lines) = Sky[_index];
        var drawn = lines.Length * LineTime;
        _clock += dt;
        if (_clock > drawn + Hold + Fade)
        {
            _clock = 0;
            _index = (_index + 1 + Rng.Next(Sky.Length - 1)) % Sky.Length;
            (_, stars, lines) = Sky[_index];
            drawn = lines.Length * LineTime;
        }

        Fill(o, p.Background);
        _sky.Add(t, p.Main, o);
        var fade = Sat((drawn + Hold + Fade - _clock) / Fade);

        for (var l = 0; l < lines.Length; l++)
        {
            var progress = Sat(_clock / LineTime - l);
            if (progress <= 0) break;
            double[] a = stars[lines[l][0]], b = stars[lines[l][1]];
            double dx = b[0] - a[0], dy = b[1] - a[1], len2 = dx * dx + dy * dy;
            for (var i = 0; i < o.Length; i++)
            {
                var u = ((Keys[i].CX - a[0]) * dx + (Keys[i].CY - a[1]) * dy) / len2;
                if (u < 0 || u > progress) continue;
                var d = Distance(Keys[i], a[0] + u * dx, a[1] + u * dy);
                if (d < 0.55) o[i] = Vector3.Max(o[i], p.Accent * (0.45f * fade));
            }
        }

        for (var s = 0; s < stars.Length; s++)
        {
            var first = Array.FindIndex(lines, l => l.Contains(s));
            var born = first * LineTime + (lines[first][0] == s ? 0 : LineTime);
            var on = Sat((_clock - born) / 0.25) * fade;
            if (on <= 0) continue;
            var key = Nearest(stars[s][0], stars[s][1]);
            var glow = 0.8 + 0.2 * Math.Sin(t * 3 + s * 2);
            o[key] = Vector3.Lerp(o[key], Vector3.Lerp(p.Main, Vector3.One, 0.5f) * (float)glow, on);
        }
    }

    static double Distance(Key k, double x, double y) =>
        Math.Max(Math.Abs(k.CX - x) - (k.W - 1) / 2, Math.Abs(k.CY - y));

    static int Nearest(double x, double y)
    {
        var best = 0;
        var bestDistance = double.MaxValue;
        for (var i = 0; i < Keys.Count; i++)
        {
            var d = Math.Pow(Keys[i].CX - x, 2) + Math.Pow(Keys[i].CY - y, 2);
            if (d < bestDistance) (best, bestDistance) = (i, d);
        }
        return best;
    }
}

sealed class Twinkle : Effect
{
    readonly StarField _a = new(0.5, 1), _b = new(0.3, 1);
    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        Fill(o, p.Background);
        _a.Add(t, p.Main, o);
        _b.Add(t, p.Accent, o);
    }
}

sealed class Aurora : Effect
{
    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        for (var i = 0; i < o.Length; i++)
        {
            double x = Keys[i].CX, y = Keys[i].CY;
            var curtain = Math.Pow(Noise(x * 0.7, y * 0.5, t * 0.6), 2) * 1.5;
            var mix = Sat(Noise(x * 0.4 + 9, y * 0.8, t * 0.35));
            o[i] = p.Background + Vector3.Lerp(p.Main, p.Accent, mix) * (float)curtain;
        }
    }
}

sealed class Rain : Effect
{
    sealed class Drop { public double X, Y, Speed; public Vector3 Color; }
    readonly List<Drop> _drops = [];
    double _next;

    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        Fill(o, p.Background);
        if ((_next -= dt) <= 0)
        {
            _next = 0.04 + Rng.NextDouble() * 0.12;
            _drops.Add(new Drop { X = Rng.NextDouble() * Layout.Width, Y = -0.5, Speed = 6 + Rng.NextDouble() * 6, Color = Rng.Next(4) == 0 ? p.Accent : p.Main });
        }
        foreach (var d in _drops)
        {
            d.Y += d.Speed * dt;
            for (var i = 0; i < o.Length; i++)
            {
                var behind = d.Y - Keys[i].CY;
                if (behind < -0.4 || behind > 2.5 || d.X < Keys[i].X || d.X >= Keys[i].X + Keys[i].W) continue;
                o[i] = Vector3.Max(o[i], d.Color * (float)Math.Pow(1 - Math.Max(0, behind) / 2.5, 2));
            }
        }
        _drops.RemoveAll(d => d.Y > Layout.Height + 3);
    }
}

sealed class Ripples : Effect
{
    sealed class Ring { public double X, Y, Age; public Vector3 Color; }
    readonly List<Ring> _rings = [];
    double _next;

    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        Fill(o, p.Background);
        if ((_next -= dt) <= 0)
        {
            _next = 0.5 + Rng.NextDouble();
            _rings.Add(new Ring { X = Rng.NextDouble() * Layout.Width, Y = Rng.NextDouble() * Layout.Height, Color = Rng.Next(2) == 0 ? p.Accent : p.Main });
        }
        foreach (var r in _rings)
        {
            r.Age += dt;
            var strength = Math.Max(0, 1 - r.Age / 2);
            for (var i = 0; i < o.Length; i++)
            {
                var d = Math.Sqrt(Math.Pow(Keys[i].CX - r.X, 2) + Math.Pow(Keys[i].CY - r.Y, 2));
                o[i] += r.Color * (float)(Math.Max(0, 1 - Math.Abs(d - r.Age * 6)) * strength);
            }
        }
        _rings.RemoveAll(r => r.Age > 2);
    }
}

sealed class Fire : Effect
{
    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        for (var i = 0; i < o.Length; i++)
        {
            double x = Keys[i].CX, y = Keys[i].CY;
            var heat = y / Layout.Height * 1.1 + (Noise(x * 1.9, y * 1.3 + t * 5, t * 3) - 0.5) * 1.1;
            o[i] = p.Background + Vector3.Lerp(p.Main, p.Accent, Sat(heat * 1.5 - 0.6)) * Sat(heat * 1.7);
        }
    }
}

sealed class Ocean : Effect
{
    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        for (var i = 0; i < o.Length; i++)
        {
            double x = Keys[i].CX, y = Keys[i].CY;
            var surface = 2.6 + 1.3 * Math.Sin(x * 0.6 - t * 1.8) + 0.5 * Math.Sin(x * 1.1 + t * 1.1);
            var depth = y - surface;
            var water = Sat(depth + 0.5);
            var foam = Sat(1 - Math.Abs(depth) * 1.3);
            o[i] = p.Background + p.Main * (water * (float)(0.35 + 0.3 * Wave(x * 0.8 + y + t))) + p.Accent * (foam * 0.8f);
        }
    }
}

sealed class RainbowWave : Effect
{
    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        for (var i = 0; i < o.Length; i++) o[i] = Hue((Keys[i].CX + Keys[i].CY * 0.6) / Layout.Width - t * 0.2);
    }
}

sealed class Breathing : Effect
{
    public override void Render(double t, double dt, in Palette p, Vector3[] o) =>
        Fill(o, Vector3.Lerp(p.Background, p.Main, (float)Math.Pow(Wave(t * 1.6), 1.5)));
}

sealed class Solid : Effect
{
    public override void Render(double t, double dt, in Palette p, Vector3[] o) => Fill(o, p.Main);
}

/// <summary>User-made pattern: each key has its own colour and on/off cycle.</summary>
public sealed class CustomEffect(IReadOnlyDictionary<ushort, KeyStyle> design) : Effect
{
    readonly (Vector3 Color, KeyStyle? Style)[] _styles = Keys
        .Select(k => design.TryGetValue(k.Code, out var s) ? (Colors.Parse(s.Color), s) : (Vector3.Zero, (KeyStyle?)null))
        .ToArray();

    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        for (var i = 0; i < o.Length; i++)
            o[i] = _styles[i].Style is { } s ? _styles[i].Color * s.LevelAt(t * 1000) : p.Background;
    }
}

// ---- Ambient themes: slow, soft-edged movement ----

sealed class Moonrise : Effect
{
    const double Crossing = 45;
    readonly StarField _sky = new(0.2, 0.2);

    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        Fill(o, p.Background);
        _sky.Add(t * 0.6, p.Main, o);
        var way = (t / Crossing + 0.3) % 1;
        double height = Math.Sin(way * Math.PI), x = -3 + 25 * way, y = 6 - 4.5 * height;
        var fade = Sat(height * 3);
        for (var i = 0; i < o.Length; i++)
        {
            var d2 = Math.Pow(Keys[i].CX - x, 2) + Math.Pow(Keys[i].CY - y, 2);
            o[i] += p.Accent * (float)(0.6 * Math.Exp(-d2 / 22)) * fade;
            o[i] = Vector3.Lerp(o[i], p.Main, (float)Math.Exp(-d2 / 2.6) * fade);
        }
    }
}

sealed class Nebula : Effect
{
    readonly StarField _sky = new(0.2, 0.5);

    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        for (var i = 0; i < o.Length; i++)
        {
            double x = Keys[i].CX, y = Keys[i].CY;
            var a = Math.Pow(Noise(x * 0.45, y * 0.45, t * 0.35), 2);
            var b = Math.Pow(Noise(x * 0.4 + 11, y * 0.55 + 4, -t * 0.28), 2);
            o[i] = p.Background + p.Main * (float)a + p.Accent * (float)b;
        }
        _sky.Add(t * 0.7, new Vector3(0.9f), o);
    }
}

sealed class Fireflies : Effect
{
    // Each fly loops on its own path, so none ever jumps.
    readonly double[][] _flies = [.. Enumerable.Range(0, 11).Select(_ => Enumerable.Range(0, 7).Select(_ => Random.Shared.NextDouble()).ToArray())];

    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        for (var i = 0; i < o.Length; i++)
            o[i] = p.Background * (float)(0.7 + 0.6 * Noise(Keys[i].CX * 0.5, Keys[i].CY * 0.6, t * 0.4));

        for (var f = 0; f < _flies.Length; f++)
        {
            var r = _flies[f];
            var x = 9.5 + 9.5 * Math.Sin(t * (0.05 + r[0] * 0.08) + r[1] * Math.Tau) + 1.2 * Math.Sin(t * 0.7 + r[2] * Math.Tau);
            var y = 3 + 3 * Math.Sin(t * (0.09 + r[3] * 0.12) + r[4] * Math.Tau);
            var glow = Math.Pow(Wave(t * (0.8 + r[5] * 0.8) + r[6] * Math.Tau), 2);
            for (var i = 0; i < o.Length; i++)
            {
                var d2 = Math.Pow(Keys[i].CX - x, 2) + Math.Pow(Keys[i].CY - y, 2);
                o[i] += (f % 3 == 0 ? p.Accent : p.Main) * (float)(glow * Math.Exp(-d2 / 0.9));
            }
        }
    }
}

/// <summary>Things that float down: snow (with a glowing bed at the bottom) and petals.</summary>
sealed class Drift(int count, double wind, double fall, double sway, double size, bool bed) : Effect
{
    readonly double[][] _bits = [.. Enumerable.Range(0, count).Select(n => new[]
        { (n + Random.Shared.NextDouble()) / count, Random.Shared.NextDouble(), Random.Shared.NextDouble(), Random.Shared.NextDouble() })];

    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        for (var i = 0; i < o.Length; i++)
        {
            double x = Keys[i].CX, y = Keys[i].CY;
            o[i] = p.Background * (float)(0.75 + 0.5 * Noise(x * 0.4, y * 0.5, t * 0.4));
            if (bed) o[i] += p.Accent * (Sat((y - 3.6) / 3) * (float)(0.45 + 0.25 * Noise(x * 0.6, y, t * 0.3)));
        }

        for (var n = 0; n < _bits.Length; n++)
        {
            var r = _bits[n];
            // Wraps well outside the keyboard, where nothing shows.
            var x = Wrap(r[0] * (Layout.Width + 6) + wind * (0.7 + 0.6 * r[1]) * t, Layout.Width + 6) - 3 + sway * Math.Sin(t * (0.5 + r[2] * 0.5) + r[3] * Math.Tau);
            var y = Wrap(r[1] * (Layout.Height + 5) + fall * (0.7 + 0.6 * r[2]) * t, Layout.Height + 5) - 2.5;
            var color = !bed && n % 3 == 0 ? p.Accent : p.Main;
            for (var i = 0; i < o.Length; i++)
            {
                var d2 = Math.Pow(Keys[i].CX - x, 2) + Math.Pow(Keys[i].CY - y, 2);
                o[i] = Vector3.Lerp(o[i], color, (float)Math.Exp(-d2 / size));
            }
        }
    }

    static double Wrap(double v, double range) => v - Math.Floor(v / range) * range;
}

sealed class Silk : Effect
{
    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        for (var i = 0; i < o.Length; i++)
        {
            double x = Keys[i].CX, y = Keys[i].CY;
            var phase = x * 0.3 + y * 0.35 + 1.3 * Math.Sin(x * 0.22 - y * 0.3 + t * 0.3) - t * 0.4;
            var fold = 0.9 + 0.1 * Math.Sin(phase * 2 + y * 0.5);
            o[i] = Blend(p, phase) * (float)fold;
        }
    }

    /// <summary>Moves smoothly through all three colors as the phase goes round.</summary>
    internal static Vector3 Blend(in Palette p, double phase)
    {
        float W(double shift) => (float)Math.Pow(Wave(phase + shift * Math.Tau / 3), 2);
        float a = W(0), b = W(1), c = W(2);
        return (p.Main * a + p.Accent * b + p.Background * c) / (a + b + c);
    }
}

sealed class Pearl : Effect
{
    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        for (var i = 0; i < o.Length; i++)
        {
            double x = Keys[i].CX, y = Keys[i].CY;
            var tint = Silk.Blend(p, Noise(x * 0.35, y * 0.4, t * 0.3) * 7 + t * 0.15);
            var shine = Math.Exp(-Math.Pow(x + y * 0.8 - (t * 1.8 % 46 - 10), 2) / 6);
            o[i] = Vector3.Lerp(tint * 0.94f, Vector3.One, (float)shine * 0.6f);
        }
    }
}

sealed class LavaLamp : Effect
{
    readonly double[][] _blobs = [.. Enumerable.Range(0, 6).Select(n => new[]
        { 1.6 + n * 3.2, Random.Shared.NextDouble() * Math.Tau, 0.13 + Random.Shared.NextDouble() * 0.12, 1.3 + Random.Shared.NextDouble() * 0.7 })];

    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        for (var i = 0; i < o.Length; i++)
        {
            double field = 0;
            foreach (var b in _blobs)
            {
                double x = b[0] + 1.6 * Math.Sin(t * b[2] * 0.7 + b[1] * 2), y = 3.2 + 3.4 * Math.Sin(t * b[2] * 1.6 + b[1]);
                field += b[3] * b[3] / (Math.Pow(Keys[i].CX - x, 2) + Math.Pow(Keys[i].CY - y, 2) + 0.4);
            }
            var wax = Sat((field - 0.55) / 0.6);
            var warm = Vector3.Lerp(p.Main, p.Accent, Sat((field - 1.3) / 2.2));
            o[i] = Vector3.Lerp(p.Background, warm, wax * wax * (3 - 2 * wax));
        }
    }
}

sealed class Sunset : Effect
{
    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        double sunX = 9.5 + 5 * Math.Sin(t * 0.07), sunY = 4.6 + 0.8 * Math.Sin(t * 0.11), glow = 0.12 * Math.Sin(t * 0.17);
        for (var i = 0; i < o.Length; i++)
        {
            double x = Keys[i].CX, y = Keys[i].CY;
            var cloud = (Noise(x * 0.35, y * 1.1, t * 0.25) - 0.5) * 0.5;
            var sky = Vector3.Lerp(p.Background, p.Main, Sat((y - 0.8) / 4.6 + cloud + glow));
            var d2 = Math.Pow((x - sunX) / 1.5, 2) + Math.Pow(y - sunY, 2);
            o[i] = Vector3.Lerp(sky, p.Accent, (float)Math.Exp(-d2 / 2.4));
        }
    }
}

sealed class Candlelight : Effect
{
    static readonly double[] Candles = [3.2, 9.5, 15.8];

    public override void Render(double t, double dt, in Palette p, Vector3[] o)
    {
        Fill(o, p.Background);
        for (var c = 0; c < Candles.Length; c++)
        {
            double s = t + c * 37.7;
            var flicker = 0.82 + 0.1 * Math.Sin(s * 2.3) * Math.Sin(s * 1.1) + 0.08 * Math.Sin(s * 5.1 + Math.Sin(s * 1.7) * 2);
            double x = Candles[c] + 0.25 * Math.Sin(s * 1.3), y = 3.6 - 0.3 * flicker;
            for (var i = 0; i < o.Length; i++)
            {
                double dx = Keys[i].CX - x, dy = Keys[i].CY - y;
                o[i] += p.Main * (float)(0.8 * flicker * Math.Exp(-(dx * dx / 7 + dy * dy / 6)));
                o[i] = Vector3.Lerp(o[i], p.Accent, (float)(flicker * Math.Exp(-(dx * dx / 0.9 + dy * dy / 2.2))));
            }
        }
    }
}
