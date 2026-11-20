namespace TrayMirror;

internal static class Program
{
    private static int Main(string[] args)
    {
        Native.SetProcessDpiAwarenessContextIfAvailable();
        if (args.Contains("--probe"))
        {
            Probe.Run();
            return 0;
        }
        if (args.Contains("--selftest"))
            return GeometryTests.Run();
        return MirrorApp.Run(args);
    }
}
