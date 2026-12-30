namespace KeyboardLight.Core;

/// <summary>One LED. X/Y/W/H are in key units (a letter key is 1 x 1).</summary>
public sealed record Key(ushort Code, string Label, double X, double Y, double W, double H)
{
    public double CX => X + W / 2;
    public double CY => Y + H / 2;
}

/// <summary>Physical layout of the Legion 7 16IRX9 US keyboard, keyed by controller LED code.</summary>
public static class Layout
{
    public const double Width = 19, Height = 7;

    public static readonly IReadOnlyList<Key> Keys = Build();

    static List<Key> Build()
    {
        var keys = new List<Key>();

        void Row(double x, double y, params (ushort Code, string Label, double W)[] row)
        {
            foreach (var (code, label, w) in row) { keys.Add(new Key(code, label, x, y, w, 1)); x += w; }
        }
        (ushort, string, double)[] Run(string labels, params ushort[] codes) =>
            labels.Split(' ').Zip(codes, (l, c) => (c, l, 1.0)).ToArray();

        string[] top = ["Esc", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12",
                        "Ins", "PrtSc", "Del", "Home", "End", "PgUp", "PgDn"];
        Row(0, 0, top.Select((l, i) => ((ushort)(i + 1), l, Width / top.Length)).ToArray());

        Row(0, 1, [.. Run("` 1 2 3 4 5 6 7 8 9 0 - =", 0x16, 0x17, 0x18, 0x19, 0x1A, 0x1B, 0x1C, 0x1D, 0x1E, 0x1F, 0x20, 0x21, 0x22), (0x38, "Bksp", 2)]);
        Row(15, 1, Run("Num / * -", 0x26, 0x27, 0x28, 0x29));

        Row(0, 2, [(0x40, "Tab", 1.5), .. Run("Q W E R T Y U I O P [ ]", 0x42, 0x43, 0x44, 0x45, 0x46, 0x47, 0x48, 0x49, 0x4A, 0x4B, 0x4C, 0x4D), (0x4E, "\\", 1.5)]);
        Row(15, 2, Run("7 8 9", 0x4F, 0x50, 0x51));
        keys.Add(new Key(0x68, "+", 18, 2, 1, 2));

        Row(0, 3, [(0x55, "Caps", 1.75), .. Run("A S D F G H J K L ; '", 0x6D, 0x6E, 0x58, 0x59, 0x5A, 0x71, 0x72, 0x5B, 0x5C, 0x5D, 0x5F), (0x77, "Enter", 2.25)]);
        Row(15, 3, Run("4 5 6", 0x79, 0x7B, 0x7C));

        Row(0, 4, [(0x6A, "Shift", 2.25), .. Run("Z X C V B N M , . /", 0x82, 0x83, 0x6F, 0x70, 0x87, 0x88, 0x73, 0x74, 0x75, 0x76), (0x8D, "Shift", 2.75)]);
        Row(15, 4, Run("1 2 3", 0x8E, 0x90, 0x92));
        keys.Add(new Key(0xA7, "Ent", 18, 4, 1, 2));

        Row(0, 5, [(0x7F, "Ctrl", 1.25), .. Run("Fn Win Alt", 0x80, 0x96, 0x97), (0x98, "Space", 5), .. Run("Alt Ctrl", 0x9A, 0x9B)]);
        Row(13, 5, (0x9D, "↑", 1));
        Row(15, 5, (0xA3, "0", 2), (0xA5, ".", 1));
        Row(12, 6, Run("← ↓ →", 0x9C, 0x9F, 0xA1));

        return keys;
    }

    /// <summary>Named groups offered as quick selections in the designer.</summary>
    public static readonly IReadOnlyList<(string Name, Func<Key, bool> Contains)> Groups =
    [
        ("All", _ => true),
        ("Letters", k => k.Label.Length == 1 && char.IsAsciiLetter(k.Label[0])),
        ("Numbers", k => k.Y == 1 && k.Label.Length == 1 && char.IsAsciiDigit(k.Label[0])),
        ("WASD", k => k.Label is "W" or "A" or "S" or "D"),
        ("F keys", k => k.Label.Length > 1 && k.Label[0] == 'F' && char.IsAsciiDigit(k.Label[1])),
        ("Arrows", k => k.Label is "↑" or "↓" or "←" or "→"),
        ("Numpad", k => k.X >= 15 && k.Y >= 1),
    ];
}
