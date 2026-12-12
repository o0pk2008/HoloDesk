using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Windows.Devices.Enumeration;
using System.Runtime.InteropServices;
using System.Net.NetworkInformation;
using System.Linq;

namespace HoloDesk;
enum LaunchMode { Control, Tray, Lab }
sealed record Preferences(bool WindowsFirst = false, int MouseSpeed = 100, int RightDelay = 700, LaunchMode Launch = LaunchMode.Control, int HandDisplay = 0, int PinchDistance = 30, int ReleaseDistance = 55,
    bool Calibrate = true, bool Snap = false, bool Stabilize = true, bool Scroll = true, bool Swipe = false, bool Idle = true, int EdgeMargin = 22, bool WaveEscape = true, bool GrabScroll = true, int SlowSpeed = 25, bool RelativeMouse = true)
{
    public static string FileName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HoloDesk", "preferences.json");
    public static Preferences? Load(string path)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var p = doc.Deserialize<Preferences>();
            if (p!=null && !doc.RootElement.TryGetProperty("Launch",out _) &&
                doc.RootElement.TryGetProperty("OpenLab",out var lab) && lab.ValueKind==JsonValueKind.True)
                p=p with { Launch=LaunchMode.Lab };
            if (p!=null && !Enum.IsDefined(p.Launch)) return null;
            if (p != null && !doc.RootElement.TryGetProperty("MouseSpeed",out _))
                p = p with { Snap=false, Swipe=false };
            return p is { SlowSpeed: >= 15 and <= 100, EdgeMargin: >= 12 and <= 30, MouseSpeed: >= 75 and <= 150, RightDelay: >= 450 and <= 1200, HandDisplay: >= 0 and <= 2, PinchDistance: >= 15 and <= 40, ReleaseDistance: >= 45 and <= 75 } ? p : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(this));
        File.Move(path + ".new", path, true);
    }
}
static class Diagnostics
{
    [DllImport("dwmapi")] static extern int DwmIsCompositionEnabled(out bool enabled);
    public static bool Compositing => DwmIsCompositionEnabled(out bool on) == 0 && on;
    public static async Task<int?> CameraCount()
    {
        try
        {
            var cameras = await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            return cameras.Count(c => c.IsEnabled);
        }
        catch (Exception) { return null; }
    }
}
