using System;
using System.Text.Json.Serialization;

namespace DynamicIsland.Models;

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
    }

    public string DisplayArtist
    {
        get => !string.IsNullOrWhiteSpace(ArtistName) 
            ? ArtistName 
            : "Artis Tidak Diketahui";
    }

    public string FormattedDuration
    {
        get
        {
            if (Duration.HasValue && Duration.Value > 0)
            {
                var ts = TimeSpan.FromSeconds(Duration.Value);
                return $"{(int)ts.TotalMinutes:D2}:{ts.Seconds:D2}";
            }
            return "--:--";
        }
    }
}

