using System.ComponentModel;
using System.Diagnostics;
using System.Numerics;

namespace KeyboardLight.Core;

/// <summary>
/// Renders the current effect and streams it to the keyboard. Crossfades between effects,
/// and reconnects after sleep or errors.
/// </summary>
public sealed class Engine : IDisposable
{
    const int FrameMs = 25; // 40 fps
    const double CrossfadeSeconds = 0.5, DimSeconds = 0.35;

    /// <summary>What to show. Id changes trigger a crossfade; other changes apply at once.</summary>
    sealed record Scene(string Id, Effect Effect, Palette Palette, double Speed, double Level);

    readonly CancellationTokenSource _stop = new();
    readonly ushort[] _codes = [.. Layout.Keys.Select(k => k.Code)];
    readonly Thread _thread;
    volatile Scene _scene = new("", new Solid(), default, 1, 0);
    volatile Rgb[] _last = new Rgb[Layout.Keys.Count];
    volatile bool _reconnect, _connected;
    volatile string? _problem;

    public Engine() => _thread = new Thread(Run) { IsBackground = true, Name = "Lighting", Priority = ThreadPriority.AboveNormal };

    /// <summary>Raised on the lighting thread for errors that are not simply a missing keyboard.</summary>
    public event Action<Exception>? Failed;

    public bool Connected => _connected;
    public string? Problem => _problem;
    public IReadOnlyList<Rgb> LastFrame => _last;

    public void Start() => _thread.Start();

    /// <summary>Call after resume from sleep: the controller may have dropped direct mode.</summary>
    public void Reconnect() => _reconnect = true;

    public void Apply(Settings s)
    {
        var level = s.LightsOn ? s.Brightness : 0;
        if (s.FindDesign(s.Active) is { } design)
        {
            var palette = new Palette(default, default, Colors.Parse(design.Background));
            _scene = new Scene(design.Id, new CustomEffect(design.Keys), palette, design.Speed, level);
        }
        else if (EffectCatalog.Find(s.Active) is { } info)
        {
            var look = s.LookFor(info);
            var effect = _scene.Id == info.Id ? _scene.Effect : info.Create();
            _scene = new Scene(info.Id, effect, look.ToPalette(), look.Speed, level);
        }
    }

    void Run()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                using var device = SpectrumDevice.Open();
                Stream(device);
            }
            catch (Exception e)
            {
                // Unplugged, asleep, or a bug in one effect: report it and keep trying rather than take the app down.
                if (e is not (IOException or Win32Exception)) Failed?.Invoke(e);
                _connected = false;
                _problem = e.Message;
                _stop.Token.WaitHandle.WaitOne(1000);
            }
        }
        _connected = false;
    }

    void Stream(SpectrumDevice device)
    {
        var buffer = new Vector3[_codes.Length];
        var from = new Vector3[_codes.Length];
        var shownId = _scene.Id;
        _reconnect = false;
        var profile = device.GetProfile();
        device.SetDirectMode(true, profile);
        _connected = true;
        _problem = null;
        try
        {
            var clock = Stopwatch.StartNew();
            double time = 0, last = 0, nextCheck = 0.5, sent = -1, fade = 1, level = 0;
            while (!_stop.IsCancellationRequested && !_reconnect)
            {
                var now = clock.Elapsed.TotalSeconds;
                var scene = _scene;
                var real = Math.Min(now - last, 0.1);
                var dt = real * scene.Speed;
                last = now;
                time += dt;

                if (scene.Id != shownId)
                {
                    shownId = scene.Id;
                    buffer.CopyTo(from, 0);
                    fade = 0;
                }
                scene.Effect.Render(time, dt, scene.Palette, buffer);
                for (var i = 0; i < buffer.Length; i++) buffer[i] = Vector3.Clamp(buffer[i], Vector3.Zero, Vector3.One);
                if (fade < 1)
                {
                    fade = Math.Min(1, fade + real / CrossfadeSeconds);
                    for (var i = 0; i < buffer.Length; i++) buffer[i] = Vector3.Lerp(from[i], buffer[i], (float)fade);
                }
                var step = real / DimSeconds;
                level += Math.Clamp(scene.Level - level, -step, step);

                var frame = new Rgb[_codes.Length];
                for (var i = 0; i < frame.Length; i++) frame[i] = ToRgb(buffer[i], level);
                // Unchanged frames are resent once a second only, so still pictures cost almost nothing.
                if (now - sent > 1 || !frame.AsSpan().SequenceEqual(_last))
                {
                    device.SendFrame(_codes, frame);
                    sent = now;
                    _last = frame;
                }

                // Fn+Space switches the onboard profile, which leaves direct mode: take it back.
                if (now > nextCheck)
                {
                    nextCheck = now + 0.5;
                    if (device.TryGetProfile() is { } current && current != profile)
                    {
                        profile = current;
                        device.SetDirectMode(true, profile);
                        sent = -1;
                    }
                }

                var wait = FrameMs - (int)((clock.Elapsed.TotalSeconds - now) * 1000);
                if (wait > 0) _stop.Token.WaitHandle.WaitOne(wait);
            }
        }
        finally
        {
            try { device.SetDirectMode(false, profile); } catch (Win32Exception) { }
        }
    }

    static Rgb ToRgb(Vector3 c, double level)
    {
        c *= (float)(level * 255);
        return new Rgb((byte)MathF.Round(c.X), (byte)MathF.Round(c.Y), (byte)MathF.Round(c.Z));
    }

    /// <summary>Stops streaming and hands the keyboard back to its stored profile.</summary>
    public void Dispose()
    {
        _stop.Cancel();
        if (_thread.IsAlive) _thread.Join(3000);
    }
}
