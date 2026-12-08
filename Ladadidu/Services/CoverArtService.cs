using System;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Lyrinote.Services;

/// <summary>
/// Layanan untuk mengambil foto sampul album / single lagu secara otomatis
/// dari iTunes Music Search API (gratis, tanpa API key, resolusi tinggi).
/// </summary>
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
                            Cache[cacheKey] = imgBytes;
                            return imgBytes;
                        }
                    }
                }
            }
        }
        catch
        {
            // Fallback diam-diam jika offline atau lagu sangat langka
        }

        return null;
    }
}

