using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Windows.Media.Control;

namespace DynamicIsland.Services;

public class MediaTrackInfo
{
    public string Title { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string Album { get; set; } = string.Empty;
    public string SourceApp { get; set; } = string.Empty;
    public bool IsPlaying { get; set; }
    public string CleanTitle { get; set; } = string.Empty;
    public string CleanArtist { get; set; } = string.Empty;
    public string AltTitle { get; set; } = string.Empty;
    public string AltArtist { get; set; } = string.Empty;
    public byte[]? ThumbnailBytes { get; set; }
    public TimeSpan Duration { get; set; } = TimeSpan.Zero;
    public TimeSpan Position { get; set; } = TimeSpan.Zero;

    public string SearchQuery
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(CleanTitle) && !string.IsNullOrWhiteSpace(CleanArtist))
            {
                return $"{CleanTitle} - {CleanArtist}";
            }
            if (!string.IsNullOrWhiteSpace(CleanTitle))
            {
                return CleanTitle;
            }
            if (!string.IsNullOrWhiteSpace(CleanArtist))
            {
                return CleanArtist;
            }
            return Title;
        }
    }

    public string DisplayText
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(CleanArtist) && !string.IsNullOrWhiteSpace(CleanTitle))
            {
                return $"{CleanTitle} • {CleanArtist}";
            }
            return !string.IsNullOrWhiteSpace(Title) ? Title : "Tidak ada media";
        }
    }
}

public class SystemMediaListener
{
    private GlobalSystemMediaTransportControlsSessionManager? _sessionManager;
    private GlobalSystemMediaTransportControlsSession? _currentSession;
    private string? _lastTrackSignature;
    private int _lastThumbHash;
    private FallbackMediaWatcher? _fallbackWatcher;
    private bool _isUsingFallback;

    public event Action<MediaTrackInfo>? TrackChanged;
    public event Action<bool>? PlaybackStateChanged;
    public event Action<TimeSpan>? PositionChanged;

    public bool IsRunning { get; private set; }

    public async Task<bool> StartAsync()
    {
        bool gsmtcStarted = false;
        try
        {
            // Timeout 3.5 detik untuk menghindari hang pada laptop yang servicenya bermasalah
            var reqTask = GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask();
            var delayTask = Task.Delay(3500);
            var completedTask = await Task.WhenAny(reqTask, delayTask);

            if (completedTask == reqTask)
            {
                _sessionManager = await reqTask;
                if (_sessionManager != null)
                {
                    _sessionManager.CurrentSessionChanged += SessionManager_CurrentSessionChanged;
                    _sessionManager.SessionsChanged += SessionManager_SessionsChanged;

                    HookCurrentSession();
                    await CheckCurrentTrackAsync();
                    gsmtcStarted = true;
                }
            }
            else
            {
                System.Diagnostics.Debug.WriteLine("GSMTC RequestAsync timeout (>3.5s). Beralih ke Fallback Media Watcher.");
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Gagal memulai GSMTC Listener: {ex.Message}. Beralih ke Fallback Media Watcher.");
        }

        // Inisialisasi Fallback Media Watcher (WASAPI + Window Title Scraper)
        InitFallbackWatcher();

        IsRunning = gsmtcStarted || (_fallbackWatcher != null && _fallbackWatcher.IsRunning);
        return IsRunning;
    }

    private void InitFallbackWatcher()
    {
        if (_fallbackWatcher != null) return;

        _fallbackWatcher = new FallbackMediaWatcher();
        _fallbackWatcher.TrackChanged += Fallback_TrackChanged;
        _fallbackWatcher.PlaybackStateChanged += Fallback_PlaybackStateChanged;
        _fallbackWatcher.PositionChanged += Fallback_PositionChanged;
        _fallbackWatcher.Start();
    }

    private void Fallback_TrackChanged(MediaTrackInfo track)
    {
        // Jika GSMTC didukung dan sedang aktif memutar lagu, GSMTC diutamakan
        if (_currentSession != null)
        {
            try
            {
                var playback = _currentSession.GetPlaybackInfo();
                if (playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                {
                    return;
                }
            }
            catch { }
        }

        _isUsingFallback = true;
        _lastTrackSignature = $"{track.SourceApp}:{track.CleanTitle}:{track.CleanArtist}";
        TrackChanged?.Invoke(track);
    }

    private void Fallback_PlaybackStateChanged(bool isPlaying)
    {
        if (_currentSession != null)
        {
            try
            {
                var playback = _currentSession.GetPlaybackInfo();
                if (playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                {
                    return;
                }
            }
            catch { }
        }

        _isUsingFallback = isPlaying;
        PlaybackStateChanged?.Invoke(isPlaying);
    }

    private void Fallback_PositionChanged(TimeSpan pos)
    {
        if (_isUsingFallback)
        {
            PositionChanged?.Invoke(pos);
        }
    }

    public void Stop()
    {
        IsRunning = false;
        if (_sessionManager != null)
        {
            _sessionManager.CurrentSessionChanged -= SessionManager_CurrentSessionChanged;
            _sessionManager.SessionsChanged -= SessionManager_SessionsChanged;
        }
        UnhookCurrentSession();
        _fallbackWatcher?.Stop();
    }

    private void SessionManager_CurrentSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
    {
        HookCurrentSession();
        _ = CheckCurrentTrackAsync();
    }

    private void SessionManager_SessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args)
    {
        if (_currentSession == null)
        {
            HookCurrentSession();
            _ = CheckCurrentTrackAsync();
        }
    }

    private void HookCurrentSession()
    {
        UnhookCurrentSession();

        if (_sessionManager == null) return;

        _currentSession = _sessionManager.GetCurrentSession();

        if (_currentSession == null)
        {
            var sessions = _sessionManager.GetSessions();
            _currentSession = sessions.FirstOrDefault(s =>
            {
                var playback = s.GetPlaybackInfo();
                return playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            }) ?? sessions.FirstOrDefault();
        }

        if (_currentSession != null)
        {
            _currentSession.MediaPropertiesChanged += CurrentSession_MediaPropertiesChanged;
            _currentSession.PlaybackInfoChanged += CurrentSession_PlaybackInfoChanged;
            _currentSession.TimelinePropertiesChanged += CurrentSession_TimelinePropertiesChanged;
        }
    }

    private void UnhookCurrentSession()
    {
        if (_currentSession != null)
        {
            try
            {
                _currentSession.MediaPropertiesChanged -= CurrentSession_MediaPropertiesChanged;
                _currentSession.PlaybackInfoChanged -= CurrentSession_PlaybackInfoChanged;
                _currentSession.TimelinePropertiesChanged -= CurrentSession_TimelinePropertiesChanged;
            }
            catch { }
            _currentSession = null;
        }
    }

    private void CurrentSession_TimelinePropertiesChanged(GlobalSystemMediaTransportControlsSession sender, TimelinePropertiesChangedEventArgs args)
    {
        var pos = GetCurrentPosition();
        if (pos.HasValue)
        {
            PositionChanged?.Invoke(pos.Value);
        }
    }

    private void CurrentSession_MediaPropertiesChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args)
    {
        _isUsingFallback = false;
        _ = CheckCurrentTrackAsync();
    }

    private void CurrentSession_PlaybackInfoChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args)
    {
        var playback = sender.GetPlaybackInfo();
        bool isPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        if (isPlaying)
        {
            _isUsingFallback = false;
        }
        PlaybackStateChanged?.Invoke(isPlaying);
        _ = CheckCurrentTrackAsync();
    }

    public TimeSpan? GetCurrentPosition()
    {
        if (_isUsingFallback && _fallbackWatcher != null)
        {
            return _fallbackWatcher.CurrentPosition;
        }

        try
        {
            var session = _currentSession ?? _sessionManager?.GetCurrentSession();
            if (session == null)
            {
                if (_fallbackWatcher != null && _fallbackWatcher.CurrentTrack != null)
                    return _fallbackWatcher.CurrentPosition;
                return null;
            }

            var timeline = session.GetTimelineProperties();
            if (timeline == null)
            {
                if (_fallbackWatcher != null && _fallbackWatcher.CurrentTrack != null)
                    return _fallbackWatcher.CurrentPosition;
                return null;
            }

            var playback = session.GetPlaybackInfo();
            bool isPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            var pos = timeline.Position;
            if (isPlaying && timeline.LastUpdatedTime != default)
            {
                var elapsed = DateTimeOffset.UtcNow - timeline.LastUpdatedTime;
                if (elapsed > TimeSpan.Zero && elapsed < TimeSpan.FromHours(1))
                {
                    pos += elapsed;
                }
            }
            return pos;
        }
        catch
        {
            if (_fallbackWatcher != null && _fallbackWatcher.CurrentTrack != null)
                return _fallbackWatcher.CurrentPosition;
            return null;
        }
    }

    public TimeSpan? GetDuration()
    {
        if (_isUsingFallback && _fallbackWatcher != null)
        {
            return _fallbackWatcher.CurrentDuration;
        }

        try
        {
            var session = _currentSession ?? _sessionManager?.GetCurrentSession();
            if (session == null)
            {
                if (_fallbackWatcher != null && _fallbackWatcher.CurrentTrack != null)
                    return _fallbackWatcher.CurrentDuration;
                return null;
            }

            var timeline = session.GetTimelineProperties();
            if (timeline != null && timeline.EndTime > TimeSpan.Zero)
            {
                return timeline.EndTime - timeline.StartTime;
            }
            if (_fallbackWatcher != null && _fallbackWatcher.CurrentTrack != null)
                return _fallbackWatcher.CurrentDuration;
            return null;
        }
        catch
        {
            if (_fallbackWatcher != null && _fallbackWatcher.CurrentTrack != null)
                return _fallbackWatcher.CurrentDuration;
            return null;
        }
    }

    public bool IsCurrentlyPlaying()
    {
        if (_isUsingFallback && _fallbackWatcher != null)
        {
            return _fallbackWatcher.CurrentTrack?.IsPlaying ?? false;
        }

        try
        {
            var session = _currentSession ?? _sessionManager?.GetCurrentSession();
            if (session == null)
            {
                return _fallbackWatcher?.CurrentTrack?.IsPlaying ?? false;
            }

            var playback = session.GetPlaybackInfo();
            if (playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            {
                return true;
            }

            if (playback != null && 
                playback.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused && 
                playback.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped &&
                playback.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed)
            {
                return true;
            }

            return _fallbackWatcher?.CurrentTrack?.IsPlaying ?? false;
        }
        catch
        {
            return _fallbackWatcher?.CurrentTrack?.IsPlaying ?? false;
        }
    }

    public async Task<bool> TogglePlayPauseAsync()
    {
        try
        {
            var session = _currentSession ?? _sessionManager?.GetCurrentSession();
            if (session == null)
            {
                var sessions = _sessionManager?.GetSessions();
                session = sessions?.FirstOrDefault();
            }
            if (session != null)
            {
                bool ok = await session.TryTogglePlayPauseAsync();
                if (ok) return true;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Gagal toggle play/pause via GSMTC: {ex.Message}");
        }

        // Fallback: Kirim Virtual Media Key
        VirtualMediaController.SendPlayPause();
        return true;
    }

    public async Task<bool> SkipPreviousAsync()
    {
        try
        {
            var session = _currentSession ?? _sessionManager?.GetCurrentSession();
            if (session == null)
            {
                var sessions = _sessionManager?.GetSessions();
                session = sessions?.FirstOrDefault();
            }
            if (session != null)
            {
                bool ok = await session.TrySkipPreviousAsync();
                if (ok) return true;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Gagal skip previous via GSMTC: {ex.Message}");
        }

        // Fallback: Kirim Virtual Media Key
        VirtualMediaController.SendPrevious();
        return true;
    }

    public async Task<bool> SkipNextAsync()
    {
        try
        {
            var session = _currentSession ?? _sessionManager?.GetCurrentSession();
            if (session == null)
            {
                var sessions = _sessionManager?.GetSessions();
                session = sessions?.FirstOrDefault();
            }
            if (session != null)
            {
                bool ok = await session.TrySkipNextAsync();
                if (ok) return true;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Gagal skip next via GSMTC: {ex.Message}");
        }

        // Fallback: Kirim Virtual Media Key
        VirtualMediaController.SendNext();
        return true;
    }

    public void AdjustOffset(TimeSpan delta)
    {
        if (_isUsingFallback && _fallbackWatcher != null)
        {
            _fallbackWatcher.AdjustOffset(delta);
        }
    }

    public async Task<bool> SeekToAsync(TimeSpan position)
    {
        if (_isUsingFallback && _fallbackWatcher != null)
        {
            _fallbackWatcher.SeekTo(position);
            return true;
        }

        try
        {
            var session = _currentSession ?? _sessionManager?.GetCurrentSession();
            if (session != null)
            {
                return await session.TryChangePlaybackPositionAsync((long)position.Ticks);
            }
            if (_fallbackWatcher != null)
            {
                _fallbackWatcher.SeekTo(position);
                return true;
            }
            return false;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Gagal seek: {ex.Message}");
            if (_fallbackWatcher != null)
            {
                _fallbackWatcher.SeekTo(position);
                return true;
            }
            return false;
        }
    }

    public async Task<MediaTrackInfo?> CheckCurrentTrackAsync()
    {
        if (!IsRunning || _sessionManager == null) return null;

        try
        {
            var session = _currentSession ?? _sessionManager.GetCurrentSession();
            if (session == null)
            {
                var sessions = _sessionManager.GetSessions();
                session = sessions.FirstOrDefault();
            }

            if (session == null) return null;

            var mediaProps = await session.TryGetMediaPropertiesAsync();
            if (mediaProps == null || string.IsNullOrWhiteSpace(mediaProps.Title))
            {
                return null;
            }

            var playback = session.GetPlaybackInfo();
            bool isPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            var rawTitle = mediaProps.Title.Trim();
            var rawArtist = mediaProps.Artist?.Trim() ?? string.Empty;
            var rawAlbum = mediaProps.AlbumTitle?.Trim() ?? string.Empty;
            var appId = session.SourceAppUserModelId ?? string.Empty;

            var (cleanTitle, cleanArtist, altTitle, altArtist) = SanitizeSongInfo(rawTitle, rawArtist, appId);

            byte[]? thumbBytes = null;
            if (mediaProps.Thumbnail != null)
            {
                try
                {
                    using var stream = await mediaProps.Thumbnail.OpenReadAsync();
                    using var netStream = stream.AsStreamForRead();
                    using var ms = new MemoryStream();
                    await netStream.CopyToAsync(ms);
                    thumbBytes = ms.ToArray();
                }
                catch { }
            }

            TimeSpan dur = TimeSpan.Zero;
            TimeSpan pos = TimeSpan.Zero;
            var timeline = session.GetTimelineProperties();
            if (timeline != null)
            {
                if (timeline.EndTime > TimeSpan.Zero) dur = timeline.EndTime - timeline.StartTime;
                pos = timeline.Position;
            }

            var trackInfo = new MediaTrackInfo
            {
                Title = rawTitle,
                Artist = rawArtist,
                Album = rawAlbum,
                CleanTitle = cleanTitle,
                CleanArtist = cleanArtist,
                AltTitle = altTitle,
                AltArtist = altArtist,
                SourceApp = DetectAppName(appId),
                IsPlaying = isPlaying,
                ThumbnailBytes = thumbBytes,
                Duration = dur,
                Position = pos
            };

            var signature = $"{trackInfo.SourceApp}:{trackInfo.CleanTitle}:{trackInfo.CleanArtist}";
            int currentThumbHash = thumbBytes != null ? ComputeThumbHash(thumbBytes) : 0;
            bool isNewTrack = signature != _lastTrackSignature;
            bool isNewThumb = currentThumbHash != _lastThumbHash && thumbBytes != null;

            if (isNewTrack || isNewThumb)
            {
                _lastTrackSignature = signature;
                _lastThumbHash = currentThumbHash;
                TrackChanged?.Invoke(trackInfo);
            }

            return trackInfo;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error saat cek track media: {ex.Message}");
            return null;
        }
    }

    private static int ComputeThumbHash(byte[] bytes)
    {
        unchecked
        {
            int hash = 17;
            hash = hash * 31 + bytes.Length;
            if (bytes.Length > 16)
            {
                hash = hash * 31 + bytes[0];
                hash = hash * 31 + bytes[bytes.Length / 2];
                hash = hash * 31 + bytes[bytes.Length - 1];
            }
            return hash;
        }
    }

    public static bool IsLikelyAppIcon(byte[]? bytes, string sourceApp)
    {
        if (bytes == null || bytes.Length == 0) return true;

        // Ikon aplikasi Windows umumnya sangat kecil (< 6 KB)
        if (bytes.Length < 6000)
        {
            return true;
        }

        bool isBrowser = sourceApp.Contains("Chrome", StringComparison.OrdinalIgnoreCase) ||
                         sourceApp.Contains("Edge", StringComparison.OrdinalIgnoreCase) ||
                         sourceApp.Contains("Firefox", StringComparison.OrdinalIgnoreCase) ||
                         sourceApp.Contains("Brave", StringComparison.OrdinalIgnoreCase) ||
                         sourceApp.Contains("Opera", StringComparison.OrdinalIgnoreCase) ||
                         sourceApp.Contains("Browser", StringComparison.OrdinalIgnoreCase);

        try
        {
            using var ms = new MemoryStream(bytes);
            var decoder = BitmapDecoder.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.None);
            if (decoder.Frames.Count > 0)
            {
                var frame = decoder.Frames[0];
                if (frame.PixelWidth <= 64 && frame.PixelHeight <= 64)
                {
                    return true;
                }
                if (isBrowser && frame.PixelWidth <= 96 && frame.PixelHeight <= 96)
                {
                    return true;
                }
            }
        }
        catch
        {
            return true;
        }

        return false;
    }

    public static (string CleanTitle, string CleanArtist, string AltTitle, string AltArtist) SanitizeSongInfo(string rawTitle, string rawArtist, string appId)
    {
        string title = rawTitle;
        string artist = rawArtist;

        // Bersihkan nama browser generic dari artist (misal jika Windows mengisi Artist = "YouTube" atau "Chrome")
        if (IsGenericBrowserApp(appId) && (artist.Equals("YouTube", StringComparison.OrdinalIgnoreCase) || 
                                           artist.Equals("Chrome", StringComparison.OrdinalIgnoreCase) || 
                                           artist.Equals("Edge", StringComparison.OrdinalIgnoreCase) ||
                                           artist.Equals("Brave", StringComparison.OrdinalIgnoreCase)))
        {
            artist = string.Empty;
        }

        var pattern = (title.Contains('-') || title.Contains('–') || title.Contains('—'))
            ? @"^(.*?)\s*[-–—:]\s*(.*?)$"
            : @"^(.*?)\s*[|:]\s*(.*?)$";

        var separatorMatches = Regex.Match(title, pattern);
        if (separatorMatches.Success)
        {
            var part1 = separatorMatches.Groups[1].Value.Trim();
            var part2 = separatorMatches.Groups[2].Value.Trim();
            var clean1 = QuerySanitizer.CleanPart(part1);
            var clean2 = QuerySanitizer.CleanPart(part2);

            // Jika artist bawaan cocok dengan part1, maka part2 = judul, part1 = artist
            if (!string.IsNullOrWhiteSpace(artist) && part1.IndexOf(artist, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return (clean2, clean1, clean1, clean2);
            }

            // Jika artist bawaan cocok dengan part2, maka part1 = judul, part2 = artist
            if (!string.IsNullOrWhiteSpace(artist) && part2.IndexOf(artist, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return (clean1, clean2, clean2, clean1);
            }

            // Di YouTube / Web Browser:
            // Standar 95% judul video musik YouTube adalah "Artist - Title" (contoh: "RAN - Pandangan Pertama", "Adele - Hello").
            // Maka clean1 adalah Artist, dan clean2 adalah Title.
            // Opsi utama (UI): CleanTitle = clean2, CleanArtist = clean1
            // Opsi alternatif: AltTitle = clean1, AltArtist = clean2
            if (string.IsNullOrWhiteSpace(artist) || IsGenericBrowserApp(appId))
            {
                return (clean2, clean1, clean1, clean2);
            }

            // Player desktop jika ada pemisah tapi artist berbeda:
            return (clean1, clean2, clean2, clean1);
        }

        title = QuerySanitizer.CleanPart(title);
        artist = QuerySanitizer.CleanPart(artist);

        return (title, artist, string.Empty, string.Empty);
    }

    private static bool IsGenericBrowserApp(string appId)
    {
        var lower = appId.ToLowerInvariant();
        return lower.Contains("chrome") || lower.Contains("edge") || lower.Contains("firefox") || 
               lower.Contains("brave") || lower.Contains("opera") || lower.Contains("browser");
    }

    private static string DetectAppName(string appId)
    {
        var lower = appId.ToLowerInvariant();
        if (lower.Contains("spotify")) return "Spotify";
        if (lower.Contains("chrome")) return "YouTube / Chrome";
        if (lower.Contains("edge")) return "YouTube / Edge";
        if (lower.Contains("firefox")) return "YouTube / Firefox";
        if (lower.Contains("brave")) return "YouTube / Brave";
        if (lower.Contains("applemusic")) return "Apple Music";
        if (lower.Contains("vlc")) return "VLC";
        if (lower.Contains("foobar")) return "foobar2000";
        if (lower.Contains("aimp")) return "AIMP";
        return !string.IsNullOrWhiteSpace(appId) ? Path.GetFileNameWithoutExtension(appId) : "Aplikasi Musik";
    }
}

