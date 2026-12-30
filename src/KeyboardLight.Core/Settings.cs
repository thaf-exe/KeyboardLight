using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace KeyboardLight.Core;

/// <summary>Colour and timing for one key. OffMs = 0 means always on.</summary>
public sealed record KeyStyle(string Color, int OnMs = 500, int OffMs = 0, int DelayMs = 0, bool Fade = false)
{
    public float LevelAt(double ms)
    {
        if (OffMs <= 0) return 1;
        double on = Math.Max(1, OnMs), cycle = on + OffMs;
        var at = (ms - DelayMs) % cycle;
        if (at < 0) at += cycle;
        if (at >= on) return 0;
        return Fade ? (float)Math.Sin(at / on * Math.PI) : 1;
    }
}

public static class Colors
{
    public static bool TryParse(string? hex, out Vector3 color)
    {
        color = default;
        var s = hex?.Trim().TrimStart('#');
        if (s?.Length != 6 || !int.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var v)) return false;
        color = new Vector3(v >> 16 & 255, v >> 8 & 255, v & 255) / 255f;
        return true;
    }

    public static string ToHex(Vector3 c)
    {
        c = Vector3.Clamp(c, Vector3.Zero, Vector3.One) * 255;
        return $"#{(int)MathF.Round(c.X):X2}{(int)MathF.Round(c.Y):X2}{(int)MathF.Round(c.Z):X2}";
    }

    public static Vector3 Parse(string? hex) => TryParse(hex, out var c) ? c : Vector3.Zero;
}

/// <summary>A user-made pattern: each key has its own colour and timing.</summary>
public sealed class Design
{
    public string Id { get; set; } = "design-" + Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Untitled";
    public string Background { get; set; } = "#000000";
    public double Speed { get; set; } = 1;
    public Dictionary<ushort, KeyStyle> Keys { get; set; } = [];

    public Design Copy(string name) => new() { Name = name, Background = Background, Speed = Speed, Keys = new(Keys) };
}

public sealed class Settings
{
    /// <summary>Id of the running effect or design.</summary>
    public string Active { get; set; } = EffectCatalog.All[0].Id;
    public bool LightsOn { get; set; } = true;
    public double Brightness { get; set; } = 1;
    public bool CloseVantage { get; set; } = true;
    public bool RestartVantageOnExit { get; set; } = true;
    /// <summary>Changed appearances by effect id; effects not listed use their default.</summary>
    public Dictionary<string, Look> Looks { get; set; } = [];
    public List<Design> Designs { get; set; } = [];

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    /// <summary>KEYBOARDLIGHT_DATA redirects this, so tests never touch real settings.</summary>
    public static string Folder => Environment.GetEnvironmentVariable("KEYBOARDLIGHT_DATA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KeyboardLight");
    public static string DefaultPath => Path.Combine(Folder, "settings.json");

    public Design? FindDesign(string id) => Designs.FirstOrDefault(d => d.Id == id);
    public Look LookFor(EffectInfo effect) => Looks.GetValueOrDefault(effect.Id, effect.Default);

    public string NewDesignName(string wanted)
    {
        var name = wanted;
        for (var n = 2; Designs.Any(d => d.Name == name); n++) name = $"{wanted} {n}";
        return name;
    }

    /// <summary>
    /// Falls back to the previous save if the file is damaged, and keeps the damaged one. Throws
    /// IOException if the file exists but can't be read: starting with defaults would overwrite it.
    /// </summary>
    public static Settings Load(string path)
    {
        if (File.Exists(path))
        {
            if (TryRead(path) is { } current) return current;
            File.Move(path, path + ".damaged", true); // out of the way, so the next save keeps the good backup
        }
        return File.Exists(path + ".bak") && TryRead(path + ".bak") is { } previous ? previous : new Settings();
    }

    static Settings? TryRead(string path)
    {
        try
        {
            var s = JsonSerializer.Deserialize<Settings>(ReadPatiently(path), Json);
            s?.Repair();
            return s;
        }
        catch (JsonException) { return null; }
    }

    // Backup and antivirus tools can hold a file for a moment.
    static string ReadPatiently(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return File.ReadAllText(path); }
            catch (IOException) when (attempt < 10) { Thread.Sleep(100); }
        }
    }

    void Repair()
    {
        Looks ??= [];
        Designs ??= [];
        Designs.RemoveAll(d => d is null);
        var ids = EffectCatalog.All.Select(e => e.Id).ToHashSet();
        foreach (var d in Designs)
        {
            if (string.IsNullOrEmpty(d.Id) || !ids.Add(d.Id)) ids.Add(d.Id = new Design().Id);
            d.Name = string.IsNullOrWhiteSpace(d.Name) ? "Untitled" : d.Name;
            d.Keys ??= [];
            foreach (var (code, style) in d.Keys.ToArray())
                if (style is null || !Colors.TryParse(style.Color, out _)) d.Keys.Remove(code);
            d.Speed = Math.Clamp(d.Speed, 0.1, 3);
        }
        foreach (var (id, look) in Looks.ToArray())
            if (look is null) Looks.Remove(id);
            else Looks[id] = look with { Speed = Math.Clamp(look.Speed, 0.1, 3) };
        Brightness = Math.Clamp(Brightness, 0.05, 1);
        Active ??= "";
        if (EffectCatalog.Find(Active) is null && FindDesign(Active) is null) Active = EffectCatalog.All[0].Id;
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        using (var file = new FileStream(temp, FileMode.Create))
        {
            JsonSerializer.Serialize(file, this, Json);
            file.Flush(flushToDisk: true); // so a power cut can't leave an empty file behind
        }
        if (File.Exists(path)) File.Move(path, path + ".bak", true);
        File.Move(temp, path, true);
    }
}
