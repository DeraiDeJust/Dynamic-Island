using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windows.Media.Control;

namespace Lyrinote.Services;

public class MediaTrackInfo
{
    public string Title { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string Album { get; set; } = string.Empty;
    public string SourceApp { get; set; } = string.Empty;
    public bool IsPlaying { get; set; }
    public string CleanTitle { get; set; } = string.Empty;
    public string CleanArtist { get; set; } = string.Empty;
    public byte[]? ThumbnailBytes { get; set; }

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

    public event Action<MediaTrackInfo>? TrackChanged;
    public event Action<bool>? PlaybackStateChanged;
    public event Action<TimeSpan>? PositionChanged;

    public bool IsRunning { get; private set; }

    public async Task<bool> StartAsync()
    {
        try
        {
            _sessionManager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (_sessionManager == null) return false;

            _sessionManager.CurrentSessionChanged += SessionManager_CurrentSessionChanged;
            _sessionManager.SessionsChanged += SessionManager_SessionsChanged;

            IsRunning = true;
            HookCurrentSession();
            await CheckCurrentTrackAsync();
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Gagal memulai GSMTC Listener: {ex.Message}");
            return false;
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

        // Fallback: jika GetCurrentSession null, coba cari sesi pertama yang sedang aktif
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
        _ = CheckCurrentTrackAsync();
    }

    private void CurrentSession_PlaybackInfoChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args)
    {
        var playback = sender.GetPlaybackInfo();
        bool isPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        PlaybackStateChanged?.Invoke(isPlaying);
        _ = CheckCurrentTrackAsync();
    }

    public TimeSpan? GetCurrentPosition()
    {
        try
        {
            var session = _currentSession ?? _sessionManager?.GetCurrentSession();
            if (session == null) return null;

            var timeline = session.GetTimelineProperties();
            if (timeline == null) return null;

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
            return null;
        }
    }

    public bool IsCurrentlyPlaying()
    {
        try
        {
            var session = _currentSession ?? _sessionManager?.GetCurrentSession();
            if (session == null) return false;

            var playback = session.GetPlaybackInfo();
            if (playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            {
                return true;
            }

            // Pada browser tertentu (misal Chrome / Edge), status PlaybackStatus kadang tidak segera berstatus 'Playing'
            // tetapi jika status bukan Paused / Stopped / Closed, maka media sedang berputar:
            if (playback != null && 
                playback.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused && 
                playback.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped &&
                playback.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed)
            {
                return true;
            }

            return false;
        }
        catch
        {
            return false;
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
                return await session.TryTogglePlayPauseAsync();
            }
            return false;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Gagal toggle play/pause: {ex.Message}");
            return false;
        }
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
                return await session.TrySkipPreviousAsync();
            }
            return false;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Gagal skip previous: {ex.Message}");
            return false;
        }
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
                return await session.TrySkipNextAsync();
            }
            return false;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Gagal skip next: {ex.Message}");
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

            var (cleanTitle, cleanArtist) = SanitizeSongInfo(rawTitle, rawArtist, appId);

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

            var trackInfo = new MediaTrackInfo
            {
                Title = rawTitle,
                Artist = rawArtist,
                Album = rawAlbum,
                CleanTitle = cleanTitle,
                CleanArtist = cleanArtist,
                SourceApp = DetectAppName(appId),
                IsPlaying = isPlaying,
                ThumbnailBytes = thumbBytes
            };

            var signature = $"{trackInfo.SourceApp}:{trackInfo.CleanTitle}:{trackInfo.CleanArtist}";
            if (signature != _lastTrackSignature)
            {
                _lastTrackSignature = signature;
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

    /// <summary>
    /// Membersihkan judul lagu dan artis (terutama dari YouTube/Browser)
    /// Menghilangkan embel-embel seperti (Official Music Video), [Lyric Video], dll.
    /// </summary>
    public static (string CleanTitle, string CleanArtist) SanitizeSongInfo(string rawTitle, string rawArtist, string appId)
    {
        string title = rawTitle;
        string artist = rawArtist;

        // Cek jika title memiliki format "Artis - Judul" atau "Judul - Artis" (khas video YouTube)
        var pattern = (title.Contains('-') || title.Contains('–') || title.Contains('—'))
            ? @"^(.*?)\s*[-–—:]\s*(.*?)$"
            : @"^(.*?)\s*[|:]\s*(.*?)$";

        var separatorMatches = Regex.Match(title, pattern);
        if (separatorMatches.Success)
        {
            var part1 = separatorMatches.Groups[1].Value.Trim();
            var part2 = separatorMatches.Groups[2].Value.Trim();

            // Jika artist kosong atau berasal dari web browser / YouTube
            if (string.IsNullOrWhiteSpace(artist) || IsGenericBrowserApp(appId))
            {
                var clean1 = QuerySanitizer.CleanPart(part1);
                var clean2 = QuerySanitizer.CleanPart(part2);
                return (clean1, clean2);
            }
        }

        title = QuerySanitizer.CleanPart(title);
        artist = QuerySanitizer.CleanPart(artist);

        return (title, artist);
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
