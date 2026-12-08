using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace DynamicIsland.Services;

#region Virtual Media Key Controller (Global Windows Fallback)

public static class VirtualMediaController
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    private const int KEYEVENTF_EXTENDEDKEY = 0x1;
    private const int KEYEVENTF_KEYUP = 0x2;

    private const byte VK_MEDIA_NEXT_TRACK = 0xB0;
    private const byte VK_MEDIA_PREV_TRACK = 0xB1;
    private const byte VK_MEDIA_STOP = 0xB2;
    private const byte VK_MEDIA_PLAY_PAUSE = 0xB3;

    public static void SendPlayPause()
    {
        keybd_event(VK_MEDIA_PLAY_PAUSE, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
        keybd_event(VK_MEDIA_PLAY_PAUSE, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    public static void SendNext()
    {
        keybd_event(VK_MEDIA_NEXT_TRACK, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
        keybd_event(VK_MEDIA_NEXT_TRACK, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    public static void SendPrevious()
    {
        keybd_event(VK_MEDIA_PREV_TRACK, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
        keybd_event(VK_MEDIA_PREV_TRACK, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);
    }
}

#endregion

#region CoreAudio (WASAPI) Safe COM Interop

internal static class AudioSessionHelper
{
    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr pClient);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr pClient);
    }

    [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        [PreserveSig] int OpenPropertyStore(int stgmAccess, out IntPtr ppProperties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
        [PreserveSig] int GetState(out int pdwState);
    }

    [Guid("77AA99A0-1BD6-44F3-BC75-8E0720C32E6E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr AudioSessionGuid, int StreamFlags, out IntPtr SessionControl);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr AudioSessionGuid, int StreamFlags, out IntPtr AudioVolume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum);
        [PreserveSig] int RegisterSessionNotification(IntPtr NewSessionNotification);
        [PreserveSig] int UnregisterSessionNotification(IntPtr NewSessionNotification);
        [PreserveSig] int RegisterDuckNotification([MarshalAs(UnmanagedType.LPWStr)] string sessionID, IntPtr duckNotification);
        [PreserveSig] int UnregisterDuckNotification(IntPtr duckNotification);
    }

    [Guid("E2F5EE52-FD07-4EE6-A7E8-518D27218698"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int SessionCount);
        [PreserveSig] int GetSession(int SessionIndex, out IAudioSessionControl Session);
    }

    [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl
    {
        [PreserveSig] int GetState(out int pRetVal);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        [PreserveSig] int GetGroupingParam(out Guid pRetVal);
        [PreserveSig] int SetGroupingParam(ref Guid Override, ref Guid EventContext);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr NewNotifications);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr NewNotifications);
    }

    [Guid("bfb792fd-e3dd-464c-b6ec-09578884300c"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2 : IAudioSessionControl
    {
        [PreserveSig] new int GetState(out int pRetVal);
        [PreserveSig] new int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] new int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        [PreserveSig] new int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] new int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        [PreserveSig] new int GetGroupingParam(out Guid pRetVal);
        [PreserveSig] new int SetGroupingParam(ref Guid Override, ref Guid EventContext);
        [PreserveSig] new int RegisterAudioSessionNotification(IntPtr NewNotifications);
        [PreserveSig] new int UnregisterAudioSessionNotification(IntPtr NewNotifications);

        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int GetProcessId(out uint pRetVal);
        [PreserveSig] int IsSystemSoundsSession();
        [PreserveSig] int SetDuckingPreference(bool optOut);
    }

    [Guid("C0261423-F341-47BE-8D49-8E88FA0ABC1F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float pfPeak);
        [PreserveSig] int GetMeteringChannelCount(out int pnChannelCount);
        [PreserveSig] int GetChannelsPeakValues(int u32ChannelCount, [Out] float[] afPeakValues);
        [PreserveSig] int QueryHardwareSupport(out int pdwHardwareSupportMask);
    }

    public static Dictionary<uint, float> GetActiveAudioSessionPeaks()
    {
        var result = new Dictionary<uint, float>();

        IMMDeviceEnumerator? deviceEnumerator = null;
        IMMDevice? defaultDevice = null;
        IAudioSessionManager2? sessionManager = null;
        IAudioSessionEnumerator? sessionEnumerator = null;

        try
        {
            deviceEnumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            // eRender = 0, eMultimedia = 1
            int hr = deviceEnumerator.GetDefaultAudioEndpoint(0, 1, out defaultDevice);
            if (hr != 0 || defaultDevice == null) return result;

            var sessionManagerGuid = typeof(IAudioSessionManager2).GUID;
            hr = defaultDevice.Activate(ref sessionManagerGuid, 0, IntPtr.Zero, out object sessionManagerObj);
            if (hr != 0 || sessionManagerObj == null) return result;

            sessionManager = (IAudioSessionManager2)sessionManagerObj;
            hr = sessionManager.GetSessionEnumerator(out sessionEnumerator);
            if (hr != 0 || sessionEnumerator == null) return result;

            sessionEnumerator.GetCount(out int sessionCount);

            for (int i = 0; i < sessionCount; i++)
            {
                IAudioSessionControl? sessionControl = null;
                try
                {
                    hr = sessionEnumerator.GetSession(i, out sessionControl);
                    if (hr != 0 || sessionControl == null) continue;

                    if (sessionControl is IAudioSessionControl2 sessionControl2)
                    {
                        sessionControl2.GetProcessId(out uint pid);
                        if (pid > 0)
                        {
                            float peak = 0.0f;
                            if (sessionControl is IAudioMeterInformation meter)
                            {
                                meter.GetPeakValue(out peak);
                            }

                            if (!result.ContainsKey(pid) || peak > result[pid])
                            {
                                result[pid] = peak;
                            }
                        }
                    }
                }
                finally
                {
                    if (sessionControl != null) Marshal.ReleaseComObject(sessionControl);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"AudioSessionHelper Exception: {ex.Message}");
        }
        finally
        {
            if (sessionEnumerator != null) Marshal.ReleaseComObject(sessionEnumerator);
            if (sessionManager != null) Marshal.ReleaseComObject(sessionManager);
            if (defaultDevice != null) Marshal.ReleaseComObject(defaultDevice);
            if (deviceEnumerator != null) Marshal.ReleaseComObject(deviceEnumerator);
        }

        return result;
    }
}

#endregion

#region Window Title Scraper (Win32 API)

internal static class WindowTitleHelper
{
    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr OpenDesktop(string lpszDesktop, uint dwFlags, bool fInherit, uint dwDesiredAccess);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseDesktop(IntPtr hDesktop);

    [DllImport("user32.dll")]
    private static extern bool EnumDesktopWindows(IntPtr hDesktop, EnumWindowsProc lpfn, IntPtr lParam);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    public class WindowMediaCandidate
    {
        public uint ProcessId { get; set; }
        public string ProcessName { get; set; } = string.Empty;
        public string WindowTitle { get; set; } = string.Empty;
        public string ExtractedSongTitle { get; set; } = string.Empty;
        public string ExtractedArtist { get; set; } = string.Empty;
        public string SourceApp { get; set; } = string.Empty;
        public bool IsPlayingConfidence { get; set; }
    }

    public static bool HasAnyBrowserAudioPlaying { get; private set; }

    private static readonly Dictionary<IntPtr, (string Title, DateTime Timestamp, bool IsAudioPlaying)> _bgTabCache = new();

    public static List<WindowMediaCandidate> ScanMediaWindows(Dictionary<uint, float> activeAudioPids)
    {
        var candidates = new List<WindowMediaCandidate>();
        bool anyBrowserAudio = false;

        // Ambil pemetaan PID ke ProcessName untuk proses media umum
        var targetProcesses = new Dictionary<uint, string>();
        try
        {
            var processes = Process.GetProcesses();
            foreach (var p in processes)
            {
                try
                {
                    var name = p.ProcessName.ToLowerInvariant();
                    if (name.Contains("spotify") ||
                        name.Contains("chrome") ||
                        name.Contains("msedge") ||
                        name.Contains("brave") ||
                        name.Contains("firefox") ||
                        name.Contains("opera") ||
                        name.Contains("vivaldi") ||
                        name.Contains("vlc") ||
                        name.Contains("aimp") ||
                        name.Contains("foobar2000") ||
                        name.Contains("musicbee"))
                    {
                        targetProcesses[(uint)p.Id] = p.ProcessName;
                    }
                }
                catch { }
            }
        }
        catch { }

        void EvaluateHwnd(IntPtr hWnd)
        {
            if (!IsWindowVisible(hWnd)) return;

            GetWindowThreadProcessId(hWnd, out uint pid);
            if (!targetProcesses.TryGetValue(pid, out var procName)) return;

            var sb = new StringBuilder(512);
            int len = GetWindowText(hWnd, sb, sb.Capacity);
            if (len <= 0) return;

            string title = sb.ToString().Trim();
            if (string.IsNullOrWhiteSpace(title)) return;

            float audioPeak = 0f;
            if (activeAudioPids.TryGetValue(pid, out var peak))
            {
                audioPeak = peak;
            }

            bool wasapiSupported = activeAudioPids.Count > 0;
            var candidate = ParseCandidate(hWnd, pid, procName, title, audioPeak, wasapiSupported, ref anyBrowserAudio);
            if (candidate != null && !candidates.Any(c => c.ProcessId == candidate.ProcessId && c.WindowTitle == candidate.WindowTitle))
            {
                candidates.Add(candidate);
            }
        }

        // 1. Enumerate standard Windows of current desktop
        EnumWindows((hWnd, lParam) =>
        {
            EvaluateHwnd(hWnd);
            return true;
        }, IntPtr.Zero);

        // 2. Jika belum menemukan kandidat (misal background thread atau sub-desktop), cek interactive Default desktop
        if (candidates.Count == 0)
        {
            try
            {
                var hDesk = OpenDesktop("Default", 0, false, 0x01FF /* MAXIMUM_ALLOWED */);
                if (hDesk != IntPtr.Zero)
                {
                    EnumDesktopWindows(hDesk, (hWnd, lParam) =>
                    {
                        EvaluateHwnd(hWnd);
                        return true;
                    }, IntPtr.Zero);
                    CloseDesktop(hDesk);
                }
            }
            catch { }
        }

        HasAnyBrowserAudioPlaying = anyBrowserAudio;
        return candidates;
    }

    private static WindowMediaCandidate? ParseCandidate(IntPtr hWnd, uint pid, string procName, string windowTitle, float audioPeak, bool wasapiSupported, ref bool anyBrowserAudio)
    {
        var lowerProc = procName.ToLowerInvariant();

        // 1. SPOTIFY
        if (lowerProc.Contains("spotify"))
        {
            // Spotify paused / idle titles:
            if (windowTitle.Equals("Spotify", StringComparison.OrdinalIgnoreCase) ||
                windowTitle.Equals("Spotify Free", StringComparison.OrdinalIgnoreCase) ||
                windowTitle.Equals("Spotify Premium", StringComparison.OrdinalIgnoreCase) ||
                windowTitle.StartsWith("Default IME", StringComparison.OrdinalIgnoreCase))
            {
                return new WindowMediaCandidate
                {
                    ProcessId = pid,
                    ProcessName = procName,
                    WindowTitle = windowTitle,
                    SourceApp = "Spotify",
                    IsPlayingConfidence = false
                };
            }

            // Spotify playing: "Artist - Title"
            var parts = windowTitle.Split(new[] { " - " }, 2, StringSplitOptions.None);
            if (parts.Length == 2)
            {
                return new WindowMediaCandidate
                {
                    ProcessId = pid,
                    ProcessName = procName,
                    WindowTitle = windowTitle,
                    ExtractedArtist = parts[0].Trim(),
                    ExtractedSongTitle = parts[1].Trim(),
                    SourceApp = "Spotify",
                    IsPlayingConfidence = true
                };
            }
            return null;
        }

        // 2. YOUTUBE / BROWSERS (Chrome, Edge, Brave, Firefox, Opera, Vivaldi)
        bool isBrowser = lowerProc.Contains("chrome") || lowerProc.Contains("msedge") || lowerProc.Contains("brave") ||
                         lowerProc.Contains("firefox") || lowerProc.Contains("opera") || lowerProc.Contains("vivaldi");

        if (isBrowser)
        {
            float masterPeak = MasterAudioMeter.GetMasterPeak();
            bool isHardwareSound = masterPeak > 0.005f;

            // KASUS A: Tab aktif jendela browser memuat "- YouTube"
            if (windowTitle.Contains("- YouTube", StringComparison.OrdinalIgnoreCase))
            {
                bool isAudioPlaying = isHardwareSound || CheckBrowserAudioPlaying(hWnd) ||
                                     windowTitle.Contains("Pemutaran audio", StringComparison.OrdinalIgnoreCase) ||
                                     windowTitle.Contains("Audio playing", StringComparison.OrdinalIgnoreCase);

                if (isAudioPlaying)
                {
                    anyBrowserAudio = true;
                }

                string cleaned = windowTitle;
                // Potong dari "- YouTube" ke kanan (termasuk suffix browser, audio badge, memory usage)
                var idx = cleaned.IndexOf("- YouTube", StringComparison.OrdinalIgnoreCase);
                if (idx > 0)
                {
                    cleaned = cleaned.Substring(0, idx).Trim();
                }

                if (!string.IsNullOrWhiteSpace(cleaned))
                {
                    if (cleaned.Equals("YouTube", StringComparison.OrdinalIgnoreCase) ||
                        cleaned.Equals("YouTube Music", StringComparison.OrdinalIgnoreCase))
                    {
                        return null;
                    }

                    var (cTitle, cArtist, _, _) = SystemMediaListener.SanitizeSongInfo(cleaned, "", lowerProc);

                    return new WindowMediaCandidate
                    {
                        ProcessId = pid,
                        ProcessName = procName,
                        WindowTitle = windowTitle,
                        ExtractedSongTitle = cTitle,
                        ExtractedArtist = cArtist,
                        SourceApp = lowerProc.Contains("edge") ? "YouTube / Edge" : "YouTube / Chrome",
                        IsPlayingConfidence = isAudioPlaying
                    };
                }
            }
            // KASUS B: Tab aktif BUKAN YouTube (misal Google Search, WhatsApp Web), cari tab YouTube di latar belakang (Background Tab)!
            else
            {
                var bgResult = QueryBrowserBackgroundYouTubeTab(hWnd);
                if (bgResult != null && !string.IsNullOrWhiteSpace(bgResult.Value.Title))
                {
                    bool isPlaying = bgResult.Value.IsAudioPlaying || isHardwareSound;
                    if (isPlaying)
                    {
                        anyBrowserAudio = true;
                    }

                    string cleaned = bgResult.Value.Title;
                    // Potong mulai dari "- YouTube" (membersihkan "- YouTube - Pemutaran audio - Penggunaan memori...")
                    var idx = cleaned.IndexOf("- YouTube", StringComparison.OrdinalIgnoreCase);
                    if (idx > 0)
                    {
                        cleaned = cleaned.Substring(0, idx).Trim();
                    }

                    if (!string.IsNullOrWhiteSpace(cleaned) &&
                        !cleaned.Equals("YouTube", StringComparison.OrdinalIgnoreCase) &&
                        !cleaned.Equals("YouTube Music", StringComparison.OrdinalIgnoreCase))
                    {
                        var (cTitle, cArtist, _, _) = SystemMediaListener.SanitizeSongInfo(cleaned, "", lowerProc);

                        return new WindowMediaCandidate
                        {
                            ProcessId = pid,
                            ProcessName = procName,
                            WindowTitle = bgResult.Value.Title,
                            ExtractedSongTitle = cTitle,
                            ExtractedArtist = cArtist,
                            SourceApp = lowerProc.Contains("edge") ? "YouTube / Edge" : "YouTube / Chrome",
                            IsPlayingConfidence = isPlaying
                        };
                    }
                }
            }
        }

        // 3. VLC MEDIA PLAYER
        if (lowerProc.Contains("vlc"))
        {
            if (windowTitle.Contains("VLC media player", StringComparison.OrdinalIgnoreCase))
            {
                var cleaned = windowTitle.Replace(" - VLC media player", "").Trim();
                if (!string.IsNullOrWhiteSpace(cleaned) && !cleaned.Equals("VLC media player", StringComparison.OrdinalIgnoreCase))
                {
                    bool isPlaying = wasapiSupported ? (audioPeak > 0.001f) : true;
                    var (cTitle, cArtist, _, _) = SystemMediaListener.SanitizeSongInfo(cleaned, "", lowerProc);
                    return new WindowMediaCandidate
                    {
                        ProcessId = pid,
                        ProcessName = procName,
                        WindowTitle = windowTitle,
                        ExtractedSongTitle = cTitle,
                        ExtractedArtist = cArtist,
                        SourceApp = "VLC",
                        IsPlayingConfidence = isPlaying
                    };
                }
            }
        }

        // 4. AIMP / FOOBAR2000
        if (lowerProc.Contains("aimp") || lowerProc.Contains("foobar2000"))
        {
            var cleaned = windowTitle.Replace("[foobar2000]", "").Replace("- AIMP", "").Trim();
            if (cleaned.Contains(" - "))
            {
                var parts = cleaned.Split(new[] { " - " }, 2, StringSplitOptions.None);
                bool isPlaying = wasapiSupported ? (audioPeak > 0.001f) : true;
                return new WindowMediaCandidate
                {
                    ProcessId = pid,
                    ProcessName = procName,
                    WindowTitle = windowTitle,
                    ExtractedArtist = parts[0].Trim(),
                    ExtractedSongTitle = parts[1].Trim(),
                    SourceApp = lowerProc.Contains("aimp") ? "AIMP" : "foobar2000",
                    IsPlayingConfidence = isPlaying
                };
            }
        }

        return null;
    }

    private static (string Title, bool IsAudioPlaying)? QueryBrowserBackgroundYouTubeTab(IntPtr hWnd)
    {
        // Cache per jendela browser selama 1200ms agar efisien & responsif
        if (_bgTabCache.TryGetValue(hWnd, out var cached))
        {
            if ((DateTime.UtcNow - cached.Timestamp).TotalMilliseconds < 1200)
            {
                return (cached.Title, cached.IsAudioPlaying);
            }
        }

        try
        {
            var root = AutomationElement.FromHandle(hWnd);
            if (root != null)
            {
                var tabCondition = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem);
                var tabs = root.FindAll(TreeScope.Descendants, tabCondition);
                if (tabs != null && tabs.Count > 0)
                {
                    string? playingCandidate = null;
                    string? anyCandidate = null;

                    for (int i = 0; i < tabs.Count; i++)
                    {
                        var name = tabs[i].Current.Name;
                        if (string.IsNullOrWhiteSpace(name)) continue;

                        if (name.Contains("- YouTube", StringComparison.OrdinalIgnoreCase))
                        {
                            bool hasAudio = name.Contains("Pemutaran audio", StringComparison.OrdinalIgnoreCase) ||
                                            name.Contains("Audio playing", StringComparison.OrdinalIgnoreCase) ||
                                            name.Contains("Playing audio", StringComparison.OrdinalIgnoreCase) ||
                                            name.Contains("Memutar audio", StringComparison.OrdinalIgnoreCase);

                            if (hasAudio)
                            {
                                playingCandidate = name;
                                break;
                            }
                            anyCandidate ??= name;
                        }
                    }

                    var chosen = playingCandidate ?? anyCandidate;
                    if (!string.IsNullOrWhiteSpace(chosen))
                    {
                        bool isAudio = chosen == playingCandidate;
                        _bgTabCache[hWnd] = (chosen, DateTime.UtcNow, isAudio);
                        return (chosen, isAudio);
                    }
                }
            }
        }
        catch { }

        _bgTabCache.Remove(hWnd);
        return null;
    }

    public static bool CheckBrowserAudioPlaying(IntPtr hWnd)
    {
        try
        {
            var root = AutomationElement.FromHandle(hWnd);
            if (root != null)
            {
                var browserView = TreeWalker.ControlViewWalker.GetFirstChild(root);
                if (browserView != null)
                {
                    var name = browserView.Current.Name;
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        return name.Contains("Pemutaran audio", StringComparison.OrdinalIgnoreCase) ||
                               name.Contains("Audio playing", StringComparison.OrdinalIgnoreCase) ||
                               name.Contains("Memutar audio", StringComparison.OrdinalIgnoreCase) ||
                               name.Contains("Playing audio", StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
        }
        catch { }
        return false;
    }

    private static string CleanAudioStatusSuffix(string title)
    {
        string[] suffixes = {
            " - Pemutaran audio",
            " - Audio playing",
            " - Playing audio",
            " - Memutar audio",
            ", pemutaran audio",
            ", audio playing",
            ", playing audio",
            ", memutar audio"
        };
        foreach (var s in suffixes)
        {
            if (title.EndsWith(s, StringComparison.OrdinalIgnoreCase))
            {
                return title.Substring(0, title.Length - s.Length).Trim();
            }
        }
        return title;
    }

    private static string CleanBrowserSuffix(string title)
    {
        string[] suffixes = {
            " - Google Chrome",
            " - Microsoft Edge",
            " - Brave",
            " - Mozilla Firefox",
            " - Opera",
            " - Vivaldi"
        };
        foreach (var s in suffixes)
        {
            if (title.EndsWith(s, StringComparison.OrdinalIgnoreCase))
            {
                return title.Substring(0, title.Length - s.Length).Trim();
            }
        }
        return title;
    }
}

internal static class MasterAudioMeter
{
    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
    }

    [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        int Activate(ref Guid id, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object interfacePointer);
    }

    [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        int GetPeakValue(out float pfPeak);
    }

    private static IAudioMeterInformation? _cachedMeter;
    private static DateTime _lastInit = DateTime.MinValue;

    public static float GetMasterPeak()
    {
        try
        {
            if (_cachedMeter == null || (DateTime.UtcNow - _lastInit).TotalSeconds > 30)
            {
                _lastInit = DateTime.UtcNow;
                var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                // eRender = 0, eMultimedia = 1
                int hr = enumerator.GetDefaultAudioEndpoint(0, 1, out IMMDevice dev);
                if (hr == 0 && dev != null)
                {
                    var meterGuid = typeof(IAudioMeterInformation).GUID;
                    hr = dev.Activate(ref meterGuid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out object meterObj);
                    if (hr == 0 && meterObj is IAudioMeterInformation meter)
                    {
                        _cachedMeter = meter;
                    }
                }
            }

            if (_cachedMeter != null)
            {
                int hr = _cachedMeter.GetPeakValue(out float peak);
                if (hr == 0) return peak;
            }
        }
        catch
        {
            _cachedMeter = null;
        }

        return 0f;
    }
}

#endregion

#region FallbackMediaWatcher Engine

/// <summary>
/// Sistem pemantau media cadangan jika GSMTC Windows tidak tersedia / bermasalah.
/// Menggabungkan WASAPI CoreAudio Session Peak Meter dan Win32 Window Title Scraper.
/// </summary>
public class FallbackMediaWatcher
{
    private readonly Timer _pollTimer;
    private bool _isRunning;
    private string _lastSignature = string.Empty;
    private bool _lastIsPlaying = false;
    private DateTime _lastSoundTime = DateTime.MinValue;
    private readonly Stopwatch _virtualTimeline = new();
    private TimeSpan _virtualPositionOffset = TimeSpan.Zero;

    public event Action<MediaTrackInfo>? TrackChanged;
    public event Action<bool>? PlaybackStateChanged;
    public event Action<TimeSpan>? PositionChanged;

    public bool IsRunning => _isRunning;
    public MediaTrackInfo? CurrentTrack { get; private set; }
    public TimeSpan CurrentPosition => _virtualPositionOffset + _virtualTimeline.Elapsed;
    public TimeSpan CurrentDuration => CurrentTrack?.Duration ?? TimeSpan.FromMinutes(3.5);

    public void SeekTo(TimeSpan position)
    {
        _virtualPositionOffset = position;
        _virtualTimeline.Restart();
        if (CurrentTrack != null)
        {
            CurrentTrack.Position = CurrentPosition;
        }
        PositionChanged?.Invoke(CurrentPosition);
    }

    public void AdjustOffset(TimeSpan delta)
    {
        var target = CurrentPosition + delta;
        if (target < TimeSpan.Zero) target = TimeSpan.Zero;
        SeekTo(target);
    }

    public FallbackMediaWatcher()
    {
        // Polling setiap 450ms untuk responsivitas lirik dan transisi state yang mulus
        _pollTimer = new Timer(PollCallback, null, Timeout.Infinite, Timeout.Infinite);
    }

    public void Start()
    {
        if (_isRunning) return;
        _isRunning = true;
        _pollTimer.Change(0, 450);
        Debug.WriteLine("FallbackMediaWatcher dimulai.");
    }

    public void Stop()
    {
        _isRunning = false;
        _pollTimer.Change(Timeout.Infinite, Timeout.Infinite);
        _virtualTimeline.Reset();
    }

    private void PollCallback(object? state)
    {
        if (!_isRunning) return;

        try
        {
            // 1. Ambil audio peaks dari CoreAudio WASAPI
            var audioPeaks = AudioSessionHelper.GetActiveAudioSessionPeaks();

            // 2. Scan window titles
            var candidates = WindowTitleHelper.ScanMediaWindows(audioPeaks);

            // Prioritaskan kandidat yang sedang berputar (IsPlayingConfidence == true)
            var active = candidates.FirstOrDefault(c => c.IsPlayingConfidence)
                         ?? candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c.ExtractedSongTitle));

            if (active != null && !string.IsNullOrWhiteSpace(active.ExtractedSongTitle))
            {
                _lastSoundTime = DateTime.UtcNow;
                bool isPlaying = active.IsPlayingConfidence;

                // Cek status playing:
                if (audioPeaks.Count > 0)
                {
                    // Jika driver mendukung WASAPI audio peak
                    if (audioPeaks.TryGetValue(active.ProcessId, out var peak) && peak > 0.001f)
                    {
                        _lastSoundTime = DateTime.UtcNow;
                        isPlaying = true;
                    }
                    else if (active.ProcessName.Contains("spotify", StringComparison.OrdinalIgnoreCase))
                    {
                        isPlaying = active.IsPlayingConfidence;
                    }
                    else if ((DateTime.UtcNow - _lastSoundTime).TotalSeconds < 2.5)
                    {
                        isPlaying = true;
                    }
                    else
                    {
                        isPlaying = false;
                    }
                }
                else
                {
                    // Jika driver audio tidak mendukung WASAPI session meter (seperti di laptop ini),
                    // status pemutaran ditentukan langsung dari judul jendela media yang aktif
                    isPlaying = active.IsPlayingConfidence;
                }

                var sig = $"{active.SourceApp}:{active.ExtractedSongTitle}:{active.ExtractedArtist}";
                bool isNewTrack = sig != _lastSignature;

                if (isNewTrack)
                {
                    _lastSignature = sig;
                    _virtualPositionOffset = TimeSpan.Zero;
                    _virtualTimeline.Restart();

                    var trackInfo = new MediaTrackInfo
                    {
                        Title = active.ExtractedSongTitle,
                        Artist = active.ExtractedArtist,
                        CleanTitle = active.ExtractedSongTitle,
                        CleanArtist = active.ExtractedArtist,
                        SourceApp = active.SourceApp,
                        IsPlaying = isPlaying,
                        Duration = TimeSpan.FromMinutes(3.5),
                        Position = TimeSpan.Zero
                    };

                    CurrentTrack = trackInfo;
                    TrackChanged?.Invoke(trackInfo);
                }

                if (isPlaying != _lastIsPlaying)
                {
                    _lastIsPlaying = isPlaying;
                    if (isPlaying)
                    {
                        if (!_virtualTimeline.IsRunning) _virtualTimeline.Start();
                    }
                    else
                    {
                        if (_virtualTimeline.IsRunning) _virtualTimeline.Stop();
                    }

                    if (CurrentTrack != null) CurrentTrack.IsPlaying = isPlaying;
                    PlaybackStateChanged?.Invoke(isPlaying);
                }

                if (isPlaying)
                {
                    PositionChanged?.Invoke(CurrentPosition);
                }
            }
            else
            {
                // Tidak ada media terdeteksi langsung dari window/tab scraper
                // Cek apakah browser atau speaker laptop masih memainkan audio di background (Sticky Playback Retention)
                float masterPeak = MasterAudioMeter.GetMasterPeak();
                bool isSound = masterPeak > 0.005f || WindowTitleHelper.HasAnyBrowserAudioPlaying;
                bool stickyAlive = _lastIsPlaying && CurrentTrack != null && isSound;

                if (stickyAlive)
                {
                    _lastSoundTime = DateTime.UtcNow;
                    if (!_virtualTimeline.IsRunning) _virtualTimeline.Start();
                    PositionChanged?.Invoke(CurrentPosition);
                }
                else
                {
                    // Beri masa toleransi (grace period) 2.5 detik sebelum mematikan timeline
                    // untuk mencegah flickering saat perpindahan tab atau jeda buffer video
                    if (_lastIsPlaying && (DateTime.UtcNow - _lastSoundTime).TotalSeconds > 2.5)
                    {
                        _lastIsPlaying = false;
                        _virtualTimeline.Reset();
                        if (CurrentTrack != null) CurrentTrack.IsPlaying = false;
                        PlaybackStateChanged?.Invoke(false);
                    }
                    else if (_lastIsPlaying)
                    {
                        // Masih dalam masa toleransi, teruskan timeline
                        PositionChanged?.Invoke(CurrentPosition);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error di FallbackMediaWatcher Poll: {ex.Message}");
        }
    }
}

#endregion

