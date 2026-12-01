using System.Runtime.InteropServices;

internal static class RicochetBrowserFocus
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void RicochetWatchPage();
    [DllImport("__Internal")] private static extern int RicochetPageStatus();
#endif

    public static void Initialize()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        RicochetWatchPage();
#endif
    }

    public static bool LostFocus()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        return RicochetPageStatus() != 0;
#else
        return false;
#endif
    }
}
