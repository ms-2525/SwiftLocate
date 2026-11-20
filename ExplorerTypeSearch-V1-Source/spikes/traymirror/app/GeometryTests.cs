namespace TrayMirror;

/// <summary>
/// Pins the geometry to numbers measured on this machine on 2026-11-21:
/// primary taskbar 0,1128 1920x72; tray icons start at 1421; clock starts at
/// 1749. Run with <c>--selftest</c>.
/// </summary>
internal static class GeometryTests
{
    public static int Run()
    {
        int failed = 0;
        Check(ref failed, "crop is taskbar-relative", new Rect(1421, 0, 1749, 72),
            Geometry.Crop(new Rect(0, 1128, 1920, 1200), 1421, 1749));
        Check(ref failed, "crop clamps to a moved taskbar", new Rect(0, 0, 249, 72),
            Geometry.Crop(new Rect(1500, 1128, 1920, 1200), 1421, 1749));
        Check(ref failed, "mirror ends where the clock starts", new Rect(3372, 1128, 3700, 1200),
            Geometry.Destination(new Rect(1920, 1128, 3840, 1200), 3700, 328));
        Check(ref failed, "mirror never exceeds the room it has", new Rect(3600, 1128, 3628, 1200),
            Geometry.Destination(new Rect(3600, 1128, 3840, 1200), 3628, 328));
        Console.WriteLine(failed == 0 ? "geometry: 4 passed" : $"geometry: {failed} failed");
        return failed == 0 ? 0 : 1;
    }

    private static void Check(ref int failed, string name, Rect expected, Rect actual)
    {
        if (expected == actual)
            return;
        failed++;
        Console.WriteLine($"FAIL {name}: expected {expected}, got {actual}");
    }
}
