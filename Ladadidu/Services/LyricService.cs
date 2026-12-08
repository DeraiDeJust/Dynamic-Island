using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Lyrinote.Models;

namespace Lyrinote.Services;

public class LyricService
{
    private static readonly HttpClient HttpClient;

    static LyricService()
    {
        HttpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(12)
        };
        // LRCLIB requires a descriptive User-Agent
        HttpClient.DefaultRequestHeaders.Add("User-Agent", "Lyrinote/1.0 (Windows Desktop Notepad; contact: github.com/lyrinote)");
    }

    /// <summary>
    /// Mencari daftar lirik lagu dari sumber terbuka LRCLIB berdasarkan kata kunci (judul / artis).
    /// </summary>
    public async Task<List<LyricTrack>> SearchLyricsAsync(string query, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return new List<LyricTrack>();
        }

        var encodedQuery = Uri.EscapeDataString(query.Trim());
        var url = $"https://lrclib.net/api/search?q={encodedQuery}";

        try
        {
            using var response = await HttpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"Gagal mengambil lirik: Server mengembalikan kode status {response.StatusCode}");
            }

            var jsonStream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };

            var tracks = await JsonSerializer.DeserializeAsync<List<LyricTrack>>(jsonStream, options, cancellationToken) ?? new List<LyricTrack>();
            
            // Prioritaskan hasil yang memiliki lirik sinkronisasi (.LRC) agar fitur lirik berjalan selalu aktif
            tracks.Sort((a, b) =>
            {
                bool aHasSynced = !string.IsNullOrWhiteSpace(a.SyncedLyrics);
                bool bHasSynced = !string.IsNullOrWhiteSpace(b.SyncedLyrics);
                if (aHasSynced && !bHasSynced) return -1;
                if (!aHasSynced && bHasSynced) return 1;
                return 0;
            });

            return tracks;
        }
        catch (TaskCanceledException)
        {
            throw new OperationCanceledException("Pencarian lirik dibatalkan atau waktu koneksi habis.");
        }
        catch (Exception ex)
        {
            throw new Exception($"Kesalahan saat mencari lirik: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Mencari lirik dengan strategi bertingkat (Multi-Pass Fallback).
    /// Jika query awal gagal atau tidak memiliki lirik sinkronisasi (.lrc),
    /// otomatis mencoba variasi query yang lebih bersih dan ringkas.
    /// </summary>
    public async Task<List<LyricTrack>> SearchLyricsWithFallbackAsync(string rawQuery, CancellationToken cancellationToken = default)
    {
        var queries = QuerySanitizer.GeneratePassQueries(rawQuery);
        if (queries.Count == 0) return new List<LyricTrack>();

        List<LyricTrack>? bestUnsyncedResults = null;

        for (int i = 0; i < queries.Count; i++)
        {
            var q = queries[i];
            if (string.IsNullOrWhiteSpace(q)) continue;

            // Beri jeda kecil antar request berturut-turut untuk menghindari 503 rate limit LRCLIB
            if (i > 0)
            {
                await Task.Delay(120, cancellationToken);
            }

            try
            {
                var results = await SearchLyricsAsync(q, cancellationToken);
                if (results.Count > 0)
                {
                    // Beri peringkat pada hasil berdasarkan relevansi dan ketersediaan lirik sinkron (.lrc)
                    var ranked = RankResults(results, rawQuery);

                    // Jika ada lagu yang memiliki lirik berjalan (.lrc), utamakan langsung
                    if (ranked.Any(r => !string.IsNullOrWhiteSpace(r.SyncedLyrics)))
                    {
                        return ranked;
                    }

                    // Simpan sebagai cadangan jika putaran berikutnya tidak menemukan lirik berjalan
                    if (bestUnsyncedResults == null)
                    {
                        bestUnsyncedResults = ranked;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Lanjut ke variasi berikutnya jika gagal sementara (misal 503)
            }
        }

        return bestUnsyncedResults ?? new List<LyricTrack>();
    }

    /// <summary>
    /// Memberi peringkat hasil pencarian berdasarkan kemiripan kata kunci,
    /// durasi lagu yang realistis, dan ketersediaan lirik sinkronisasi (.lrc).
    /// </summary>
    public static List<LyricTrack> RankResults(List<LyricTrack> tracks, string queryContext)
    {
        if (tracks == null || tracks.Count == 0) return new List<LyricTrack>();

        // Bersihkan konteks pencarian menjadi token kata kunci
        var cleanContext = QuerySanitizer.CleanPart(queryContext);
        var tokens = Regex.Split(cleanContext.ToLowerInvariant(), @"[\s\-_,.:;()\[\]""']+")
                          .Where(t => t.Length >= 2)
                          .Distinct()
                          .ToList();

        var scored = tracks.Select(t =>
        {
            int score = 0;

            // 1. Prioritas utama: ketersediaan lirik sinkronisasi (.lrc)
            bool hasSynced = !string.IsNullOrWhiteSpace(t.SyncedLyrics);
            bool hasPlain = !string.IsNullOrWhiteSpace(t.PlainLyrics);
            if (hasSynced) score += 50;
            else if (hasPlain) score += 10;

            // 2. Durasi realistis lagu penuh vs potongan/ringtone pendek
            if (t.Duration.HasValue)
            {
                if (t.Duration.Value >= 45) score += 20;
                else if (t.Duration.Value > 0 && t.Duration.Value < 30) score -= 30; // Penalti snippet pendek
            }

            // 3. Pencocokan token kata kunci pada judul dan artis
            var trackNameLower = (t.TrackName ?? t.Name ?? string.Empty).ToLowerInvariant();
            var artistNameLower = (t.ArtistName ?? string.Empty).ToLowerInvariant();

            foreach (var token in tokens)
            {
                if (trackNameLower.Contains(token)) score += 15;
                if (artistNameLower.Contains(token)) score += 12;
            }

            // 4. Pencocokan persis (Exact Match)
            if (cleanContext.Equals(trackNameLower, StringComparison.OrdinalIgnoreCase))
            {
                score += 30;
            }

            // 5. Penalti kecil untuk video automated topic jika ada alternatif artis bersih
            if (artistNameLower.Contains("- topic"))
            {
                score -= 5;
            }

            return (Track: t, Score: score);
        })
        .OrderByDescending(x => x.Score)
        .Select(x => x.Track)
        .ToList();

        return scored;
    }

    /// <summary>
    /// Mengambil lirik spesifik dari LRCLIB berdasarkan judul lagu dan artis (jika ada).
    /// </summary>
    public async Task<LyricTrack?> GetLyricAsync(string trackName, string? artistName = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(trackName)) return null;

        var url = $"https://lrclib.net/api/get?track_name={Uri.EscapeDataString(trackName.Trim())}";
        if (!string.IsNullOrWhiteSpace(artistName))
        {
            url += $"&artist_name={Uri.EscapeDataString(artistName.Trim())}";
        }

        try
        {
            using var response = await HttpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            return JsonSerializer.Deserialize<LyricTrack>(json, options);
        }
        catch
        {
            return null;
        }
    }
}

