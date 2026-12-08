using System;
using System.Text.Json.Serialization;

namespace Lyrinote.Models;

public class LyricTrack
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("trackName")]
    public string? TrackName { get; set; }

    [JsonPropertyName("artistName")]
    public string? ArtistName { get; set; }

    [JsonPropertyName("albumName")]
    public string? AlbumName { get; set; }

    [JsonPropertyName("duration")]
    public double? Duration { get; set; }

    [JsonPropertyName("instrumental")]
    public bool Instrumental { get; set; }

    [JsonPropertyName("plainLyrics")]
    public string? PlainLyrics { get; set; }

    [JsonPropertyName("syncedLyrics")]
    public string? SyncedLyrics { get; set; }

    public string DisplayTitle
    {
        get => !string.IsNullOrWhiteSpace(TrackName) 
            ? TrackName 
            : (!string.IsNullOrWhiteSpace(Name) ? Name : "Tanpa Judul");
        set { }
    }

    public string DisplayArtist
    {
        get => !string.IsNullOrWhiteSpace(ArtistName) 
            ? ArtistName 
            : "Artis Tidak Diketahui";
        set { }
    }

    public string DisplayAlbum
    {
        get => !string.IsNullOrWhiteSpace(AlbumName) 
            ? AlbumName 
            : "Album Tunggal / Lainnya";
        set { }
    }

    public string DisplaySubtitle
    {
        get => $"{DisplayArtist} • {DisplayAlbum}";
        set { }
    }

    public string DurationFormatted
    {
        get
        {
            if (Duration == null || Duration <= 0) return "--:--";
            var ts = TimeSpan.FromSeconds(Duration.Value);
            return $"{(int)ts.TotalMinutes}:{ts.Seconds:D2}";
        }
        set { }
    }

    public bool HasLyrics => !string.IsNullOrWhiteSpace(PlainLyrics) || !string.IsNullOrWhiteSpace(SyncedLyrics);

    public string BestLyrics
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(PlainLyrics)) return PlainLyrics;
            if (!string.IsNullOrWhiteSpace(SyncedLyrics)) return CleanSyncedLyrics(SyncedLyrics);
            if (Instrumental) return "[Lagu ini adalah Instrumental / Tanpa Lirik]";
            return "[Lirik belum tersedia untuk lagu ini]";
        }
        set { }
    }

    public static string CleanSyncedLyrics(string lrc)
    {
        if (string.IsNullOrWhiteSpace(lrc)) return string.Empty;
        var lines = lrc.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
        var sb = new System.Text.StringBuilder();
        foreach (var line in lines)
        {
            // Remove timestamp tags like [00:12.34]
            var cleaned = System.Text.RegularExpressions.Regex.Replace(line, @"\[\d+:\d+(\.\d+)?\]", "").Trim();
            if (!string.IsNullOrWhiteSpace(cleaned))
            {
                sb.AppendLine(cleaned);
            }
            else if (string.IsNullOrWhiteSpace(line.Trim()))
            {
                sb.AppendLine();
            }
        }
        return sb.ToString().Trim();
    }
}
