using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace KeyboardLight.Core;

public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static readonly Rgb Black = new(0, 0, 0);
}

/// <summary>The controller's own key grid. Code 0 means "no LED in this cell".</summary>
public sealed record KeyGrid(int Width, int Height, ushort[,] Codes, ushort[] Extra);

/// <summary>
/// Talks to the ITE lighting controller through 960-byte HID feature reports.
/// Only queries, the temporary "direct" mode and choosing the active profile are implemented:
/// nothing here can change the contents of the profiles stored on the keyboard.
/// </summary>
public sealed class SpectrumDevice : IDisposable
{
    const int ReportSize = 960;
    const byte ReportId = 7;
    public const int MaxLeds = (ReportSize - 4) / 5;

    enum Op : byte
    {
        SetDirectColors = 0xA1,
        KeyCount = 0xC4,
        KeyPage = 0xC5,
        SwitchProfile = 0xC8,
        GetProfile = 0xCA,
        GetBrightness = 0xCD,
        DirectMode = 0xD0,
        Compatibility = 0xD1,
    }

    readonly SafeFileHandle _handle;
    readonly Lock _io = new();
    readonly byte[] _frame = new byte[ReportSize];

    SpectrumDevice(SafeFileHandle handle) => _handle = handle;

    public static SpectrumDevice Open()
    {
        HidD_GetHidGuid(out var guid);
        if (CM_Get_Device_Interface_List_Size(out var length, ref guid, null, 0) != 0)
            throw new IOException("Could not list HID devices.");
        var buffer = new char[length];
        if (CM_Get_Device_Interface_List(ref guid, null, buffer, length, 0) != 0)
            throw new IOException("Could not list HID devices.");

        foreach (var path in new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!path.Contains("vid_048d&pid_c997", StringComparison.OrdinalIgnoreCase)) continue;
            var handle = CreateFile(path, 0xC0000000, 3, 0, 3, 0, 0);
            if (handle.IsInvalid || FeatureLength(handle) != ReportSize) { handle.Dispose(); continue; }

            var device = new SpectrumDevice(handle);
            try
            {
                if (device.Query(Op.Compatibility)[4] == 0) return device;
            }
            catch (Exception e) when (e is Win32Exception or IOException) { }
            device.Dispose();
        }
        throw new IOException("Legion Spectrum keyboard (048D:C997) was not found or did not respond.");
    }

    public int GetProfile() => Query(Op.GetProfile)[4];

    /// <summary>For routine checks: null if another program kept getting in the way.</summary>
    public int? TryGetProfile()
    {
        try { return GetProfile(); }
        catch (IOException) { return null; }
    }

    public int GetBrightness() => Query(Op.GetBrightness)[4];

    public KeyGrid ReadGrid()
    {
        var count = Query(Op.KeyCount, 7);
        int height = count[5], width = count[6];
        if (width is 0 or > 64 || height is 0 or > 32)
            throw new IOException($"Unexpected key grid size {width}x{height}.");

        var codes = new ushort[width, height];
        for (var y = 0; y < height; y++)
        {
            var row = ReadPage(7, (byte)y, width);
            for (var x = 0; x < width; x++) codes[x, y] = row[x];
        }
        return new KeyGrid(width, height, codes, ReadPage(8, 0, width));
    }

    ushort[] ReadPage(byte kind, byte index, int width)
    {
        var page = Query(Op.KeyPage, kind, index);
        var row = new ushort[width];
        for (var x = 0; x < width; x++) row[x] = BitConverter.ToUInt16(page, 6 + x * 3 + 1);
        return row;
    }

    /// <summary>Colours currently shown by the controller, by key code.</summary>
    public Dictionary<ushort, Rgb> ReadColors()
    {
        var report = Ask(null, StateReply);
        var result = new Dictionary<ushort, Rgb>();
        for (var i = 4; i + 5 <= ReportSize; i += 5)
        {
            var code = BitConverter.ToUInt16(report, i);
            if (code != 0) result.TryAdd(code, new Rgb(report[i + 2], report[i + 3], report[i + 4]));
        }
        return result;
    }

    /// <summary>The same as pressing Fn+Space until this profile comes up. Used by tests only.</summary>
    public void SwitchProfile(int profile) => Send(Op.SwitchProfile, (byte)profile);

    public void SetDirectMode(bool on, int profile) => Send(Op.DirectMode, on ? (byte)1 : (byte)2, (byte)profile);

    public void SendFrame(IReadOnlyList<ushort> codes, ReadOnlySpan<Rgb> colors)
    {
        if (codes.Count > MaxLeds || codes.Count != colors.Length)
            throw new ArgumentException("Frame does not fit in one report.");
        lock (_io)
        {
            Array.Clear(_frame);
            WriteHeader(_frame, Op.SetDirectColors);
            for (int i = 0, p = 4; i < codes.Count; i++, p += 5)
            {
                _frame[p] = (byte)codes[i];
                _frame[p + 1] = (byte)(codes[i] >> 8);
                _frame[p + 2] = colors[i].R;
                _frame[p + 3] = colors[i].G;
                _frame[p + 4] = colors[i].B;
            }
            SetFeature(_frame);
        }
    }

    static void WriteHeader(byte[] report, Op op)
    {
        report[0] = ReportId;
        report[1] = (byte)op;
        report[2] = 0xC0; // low byte of 960
        report[3] = 0x03; // high byte of 960
    }

    void Send(Op op, params ReadOnlySpan<byte> payload)
    {
        var report = new byte[ReportSize];
        WriteHeader(report, op);
        payload.CopyTo(report.AsSpan(4));
        lock (_io) SetFeature(report);
    }

    byte[] Query(Op op, params ReadOnlySpan<byte> payload)
    {
        var report = new byte[ReportSize];
        WriteHeader(report, op);
        payload.CopyTo(report.AsSpan(4));
        return Ask(report, (byte)op);
    }

    const byte StateReply = 0x03;

    /// <summary>
    /// The controller has a single reply slot shared by every program, so Vantage or another tool can
    /// overwrite an answer before it is read. Byte 1 says what a reply is about: ask again if it is not ours.
    /// </summary>
    byte[] Ask(byte[]? question, byte expected)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            if (attempt > 0) Thread.Sleep(Random.Shared.Next(2, 12)); // uneven, so two programs do not stay in step
            var reply = new byte[ReportSize];
            reply[0] = ReportId;
            lock (_io)
            {
                if (question is not null) SetFeature(question);
                GetFeature(reply);
            }
            if (reply[1] == expected) return reply;
        }
        throw new IOException("Another program is using the keyboard lights.");
    }

    void SetFeature(byte[] report)
    {
        if (!HidD_SetFeature(_handle, report, report.Length)) throw new Win32Exception();
    }

    void GetFeature(byte[] report)
    {
        if (!HidD_GetFeature(_handle, report, report.Length)) throw new Win32Exception();
    }

    static int FeatureLength(SafeFileHandle handle)
    {
        if (!HidD_GetPreparsedData(handle, out var data)) return 0;
        try
        {
            var caps = new ushort[32];
            HidP_GetCaps(data, caps);
            return caps[4];
        }
        finally { HidD_FreePreparsedData(data); }
    }

    public void Dispose() => _handle.Dispose();

    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int n);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetFeature(SafeFileHandle h, [In, Out] byte[] b, int n);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out nint data);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(nint data);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(nint data, [Out] ushort[] caps);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Get_Device_Interface_List_SizeW")]
    static extern int CM_Get_Device_Interface_List_Size(out int length, ref Guid guid, string? id, int flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Get_Device_Interface_ListW")]
    static extern int CM_Get_Device_Interface_List(ref Guid guid, string? id, [Out] char[] buffer, int length, int flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateFileW", SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint sec, uint disposition, uint flags, nint template);
}
