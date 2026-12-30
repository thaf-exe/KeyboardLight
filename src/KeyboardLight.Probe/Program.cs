using System.Diagnostics;
using KeyboardLight.Core;

// Usage: probe            read-only: key map, profile, brightness
//        probe --frames   ~6 s light test: verifies colours by reading them back, measures frame rate
//        probe --selftest checks effects, timing and settings without touching the lights
//        probe --engine   ~6 s: runs the real engine and checks what the keyboard shows (exit the app first)
if (args.Contains("--selftest")) return SelfTest.Run();
if (args.Contains("--engine")) return SelfTest.RunEngine();
using var device = SpectrumDevice.Open();
Console.WriteLine($"profile={device.GetProfile()} brightness={device.GetBrightness()}");
var grid = device.ReadGrid();
Console.WriteLine($"grid {grid.Width}x{grid.Height}");
for (var y = 0; y < grid.Height; y++)
    Console.WriteLine(string.Join(' ', Enumerable.Range(0, grid.Width).Select(x => grid.Codes[x, y] == 0 ? " .." : $"{grid.Codes[x, y],3:X2}")));
Console.WriteLine("extra " + string.Join(' ', grid.Extra.Select(c => $"{c:X2}")));

var onDevice = grid.Codes.Cast<ushort>().Concat(grid.Extra).Where(c => c != 0).ToHashSet();
var inLayout = Layout.Keys.Select(k => k.Code).ToHashSet();
Console.WriteLine($"layout: {inLayout.Count} LEDs; missing from layout [{string.Join(' ', onDevice.Except(inLayout).Select(c => $"{c:X2}"))}], not on device [{string.Join(' ', inLayout.Except(onDevice).Select(c => $"{c:X2}"))}]");
Console.WriteLine($"outside the key grid: [{string.Join(' ', device.ReadColors().Keys.Except(onDevice).Select(c => $"{c:X2}"))}]");

if (!args.Contains("--frames")) return 0;

var codes = grid.Codes.Cast<ushort>().Concat(grid.Extra).Where(c => c != 0).Distinct().ToArray();
var colors = new Rgb[codes.Length];
device.SetDirectMode(true, device.GetProfile());
try
{
    for (var i = 0; i < codes.Length; i++) colors[i] = new Rgb((byte)(i * 2), 40, (byte)(255 - i * 2));
    device.SendFrame(codes, colors);
    Thread.Sleep(300);
    var shown = device.ReadColors();
    var match = codes.Where((c, i) => shown.TryGetValue(c, out var v) && v == colors[i]).Count();
    Console.WriteLine($"readback: {match}/{codes.Length} LEDs match, {shown.Count} reported");

    var times = new List<double>();
    var total = Stopwatch.StartNew();
    for (var f = 0; total.Elapsed.TotalSeconds < 5; f++)
    {
        for (var i = 0; i < codes.Length; i++) colors[i] = (i + f) % 12 == 0 ? new Rgb(255, 255, 255) : new Rgb(0, 0, 30);
        var start = Stopwatch.GetTimestamp();
        device.SendFrame(codes, colors);
        times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }
    times.Sort();
    Console.WriteLine($"{times.Count / total.Elapsed.TotalSeconds:F0} frames/s max; per frame median {times[times.Count / 2]:F1} ms, p99 {times[(int)(times.Count * .99)]:F1} ms");
}
finally { device.SetDirectMode(false, device.GetProfile()); }
Thread.Sleep(300);
Console.WriteLine($"direct mode off; profile={device.GetProfile()} brightness={device.GetBrightness()}");
return 0;
