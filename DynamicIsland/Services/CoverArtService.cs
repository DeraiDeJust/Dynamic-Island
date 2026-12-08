using System;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DynamicIsland.Services;

public static class CoverArtService
{
    private static readonly HttpClient HttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(5)
    };
    private static readonly ConcurrentDictionary<string, byte[]> Cache = new();

    public static async Task<byte[]?> GetCoverArtAsync(string title, string artist, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(title)) return null;

        var cleanTitle = QuerySanitizer.Clean(title);
        var cleanArtist = QuerySanitizer.Clean(artist);
        var query = !string.IsNullOrWhiteSpace(cleanArtist) ? $"{cleanArtist} {cleanTitle}" : cleanTitle;
        var cacheKey = query.ToLowerInvariant().Trim();

        if (Cache.TryGetValue(cacheKey, out var cachedBytes))
        {
            return cachedBytes;
        }

        // Pass 1: iTunes dengan Artist + Title
        var bytes = await FetchFromITunesAsync(query, ct);
        if (bytes != null && bytes.Length > 0)
        {
            Cache[cacheKey] = bytes;
            return bytes;
        }

        // Pass 2: iTunes hanya dengan Title (jika artist mungkin kurang akurat dari web)
        if (!string.IsNullOrWhiteSpace(cleanArtist))
        {
            bytes = await FetchFromITunesAsync(cleanTitle, ct);
            if (bytes != null && bytes.Length > 0)
            {
                Cache[cacheKey] = bytes;
                return bytes;
            }
        }

        // Pass 3: Deezer API Fallback (sangat kaya lagu lokal/Indonesian & internasional)
        bytes = await FetchFromDeezerAsync(query, ct);
        if (bytes != null && bytes.Length > 0)
        {
            Cache[cacheKey] = bytes;
            return bytes;
        }

        if (!string.IsNullOrWhiteSpace(cleanArtist))
        {
            bytes = await FetchFromDeezerAsync(cleanTitle, ct);
            if (bytes != null && bytes.Length > 0)
            {
                Cache[cacheKey] = bytes;
                return bytes;
            }
        }

        return null;
    }

    private static async Task<byte[]?> FetchFromITunesAsync(string query, CancellationToken ct)
    {
        try
        {
            var url = $"https://itunes.apple.com/search?term={Uri.EscapeDataString(query)}&entity=song&limit=1";
            using var response = await HttpClient.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode) return null;

            var json = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("results", out var results) && results.GetArrayLength() > 0)
            {
                var first = results[0];
                if (first.TryGetProperty("artworkUrl100", out var artUrlProp))
                {
                    var artUrl = artUrlProp.GetString();
                    if (!string.IsNullOrWhiteSpace(artUrl))
                    {
                        var highResUrl = artUrl.Replace("100x100bb.jpg", "300x300bb.jpg");
                        var imgBytes = await HttpClient.GetByteArrayAsync(highResUrl, ct);
                        if (imgBytes != null && imgBytes.Length > 0)
                        {
                            return imgBytes;
                        }
                    }
                }
            }
        }
        catch { }

        return null;
    }

    private static async Task<byte[]?> FetchFromDeezerAsync(string query, CancellationToken ct)
    {
        try
        {
            var url = $"https://api.deezer.com/search?q={Uri.EscapeDataString(query)}&limit=1";
            using var response = await HttpClient.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode) return null;

            var json = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("data", out var data) && data.GetArrayLength() > 0)
            {
                var first = data[0];
                if (first.TryGetProperty("album", out var album))
                {
                    string? coverUrl = null;
                    if (album.TryGetProperty("cover_big", out var bigProp))
                    {
                        coverUrl = bigProp.GetString();
                    }
                    else if (album.TryGetProperty("cover_medium", out var medProp))
                    {
                        coverUrl = medProp.GetString();
                    }

                    if (!string.IsNullOrWhiteSpace(coverUrl))
                    {
                        var imgBytes = await HttpClient.GetByteArrayAsync(coverUrl, ct);
                        if (imgBytes != null && imgBytes.Length > 0)
                        {
                            return imgBytes;
                        }
                    }
                }
            }
        }
        catch { }

        return null;
    }
}
