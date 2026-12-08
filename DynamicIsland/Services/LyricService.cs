using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DynamicIsland.Models;

namespace DynamicIsland.Services;

public class LyricService
{
    private static readonly HttpClient HttpClient;

    static LyricService()
    {
        HttpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(12)
        };
        HttpClient.DefaultRequestHeaders.Add("User-Agent", "DynamicIslandLyrics/1.0 (Windows Desktop Widget; contact: github.com/dynamicisland)");
    }

    public async Task<List<LyricTrack>> SearchLyricsStructuredAsync(
        string? trackName, 
        string? artistName = null, 
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(trackName) && string.IsNullOrWhiteSpace(artistName))
        {
            return new List<LyricTrack>();
        }

        var queryParams = new List<string>();
        if (!string.IsNullOrWhiteSpace(trackName))
        {
            queryParams.Add($"track_name={Uri.EscapeDataString(trackName.Trim())}");
        }
        if (!string.IsNullOrWhiteSpace(artistName))
        {
            queryParams.Add($"artist_name={Uri.EscapeDataString(artistName.Trim())}");
        }

        var url = $"https://lrclib.net/api/search?{string.Join("&", queryParams)}";

        try
        {
            using var response = await HttpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return new List<LyricTrack>();
            }

            var jsonStream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var tracks = await JsonSerializer.DeserializeAsync<List<LyricTrack>>(jsonStream, options, cancellationToken) ?? new List<LyricTrack>();
            return tracks;
        }
        catch
        {
            return new List<LyricTrack>();
        }
    }

    /// <summary>
    /// Search engine cerdas multi-pass:
    /// - Menguji kedua kombinasi (Judul-Artis & Artis-Judul) secara dua arah.
    /// - Menggunakan endpoint terstruktur (kebal dari error 503 Server Overloaded).
    /// - Menilai dan memilih kandidat terbaik berdasarkan selisih durasi terhadap PC.
    /// </summary>
    public async Task<LyricTrack?> SearchLyricsSmartAsync(
        string title, 
        string artist, 
        string? altTitle = null, 
        string? altArtist = null, 
        string? album = null, 
        double? durationSeconds = null, 
        CancellationToken cancellationToken = default)
    {
        // 1. Bangun daftar pasangan (TrackName, ArtistName) yang akan diuji
        var pairs = new List<(string Title, string Artist)>();

        void AddPair(string t, string a)
        {
            t = t?.Trim() ?? string.Empty;
            a = a?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(t)) return;
            if (!pairs.Any(p => p.Title.Equals(t, StringComparison.OrdinalIgnoreCase) && 
                                p.Artist.Equals(a, StringComparison.OrdinalIgnoreCase)))
            {
                pairs.Add((t, a));
            }
        }

        AddPair(title, artist);
        if (!string.IsNullOrWhiteSpace(altTitle))
        {
            AddPair(altTitle, altArtist ?? string.Empty);
        }

        // Ekstrak pasangan tambahan jika ada tanda pemisah di dalam judul
        var match = Regex.Match(title, @"^(.*?)\s*[-–—:|]\s*(.*?)$");
        if (match.Success)
        {
            var p1 = QuerySanitizer.CleanPart(match.Groups[1].Value);
            var p2 = QuerySanitizer.CleanPart(match.Groups[2].Value);
            if (!string.IsNullOrWhiteSpace(p1) && !string.IsNullOrWhiteSpace(p2))
            {
                AddPair(p1, p2);
                AddPair(p2, p1);
            }
        }

        // =========================================================================
        // PASS 1: DIRECT EXACT /api/get (Cepat, Presisi, Tanpa Throttling 503)
        // =========================================================================
        foreach (var pair in pairs)
        {
            if (cancellationToken.IsCancellationRequested) return null;

            // 1a. Coba dengan durasi jika tersedia
            if (durationSeconds.HasValue && durationSeconds.Value > 0)
            {
                var exactWithDur = await GetLyricAsync(pair.Title, pair.Artist, album, durationSeconds, cancellationToken);
                if (exactWithDur != null && !string.IsNullOrWhiteSpace(exactWithDur.SyncedLyrics))
                {
                    return exactWithDur;
                }
            }

            // 1b. Coba tanpa durasi di URL (durasi diverifikasi di client)
            var exact = await GetLyricAsync(pair.Title, pair.Artist, album, null, cancellationToken);
            if (exact != null && !string.IsNullOrWhiteSpace(exact.SyncedLyrics))
            {
                if (durationSeconds.HasValue && durationSeconds.Value > 0 && exact.Duration.HasValue && exact.Duration.Value > 0)
                {
                    if (Math.Abs(exact.Duration.Value - durationSeconds.Value) <= 4.0)
                    {
                        return exact;
                    }
                }
                else
                {
                    return exact;
                }
            }

            // 1c. Coba tanpa album
            if (!string.IsNullOrWhiteSpace(album))
            {
                var exactNoAlbum = await GetLyricAsync(pair.Title, pair.Artist, null, null, cancellationToken);
                if (exactNoAlbum != null && !string.IsNullOrWhiteSpace(exactNoAlbum.SyncedLyrics))
                {
                    if (durationSeconds.HasValue && durationSeconds.Value > 0 && exactNoAlbum.Duration.HasValue && exactNoAlbum.Duration.Value > 0)
                    {
                        if (Math.Abs(exactNoAlbum.Duration.Value - durationSeconds.Value) <= 4.0)
                        {
                            return exactNoAlbum;
                        }
                    }
                    else
                    {
                        return exactNoAlbum;
                    }
                }
            }
        }

        // =========================================================================
        // PASS 2: STRUCTURED SEARCH /api/search?track_name=...&artist_name=...
        // Mengembalikan multi-kandidat tanpa risiko error 503
        // =========================================================================
        var allCandidates = new List<LyricTrack>();
        var seenIds = new HashSet<int>();

        foreach (var pair in pairs)
        {
            if (cancellationToken.IsCancellationRequested) return null;

            var results = await SearchLyricsStructuredAsync(pair.Title, pair.Artist, cancellationToken);
            foreach (var t in results)
            {
                if (seenIds.Add(t.Id)) allCandidates.Add(t);
            }
        }

        if (allCandidates.Count > 0)
        {
            var ranked = RankResults(allCandidates, $"{title} {artist}", durationSeconds, album, artist);
            var best = FindBestMatch(ranked, durationSeconds);
            if (best != null && !string.IsNullOrWhiteSpace(best.SyncedLyrics))
            {
                return best;
            }
        }

        // =========================================================================
        // PASS 3: SEARCH DENGAN track_name SAJA (Mengatasi variasi penulisan artis)
        // =========================================================================
        foreach (var pair in pairs)
        {
            if (cancellationToken.IsCancellationRequested) return null;

            // Guardrail: jangan pernah mencari judul terlalu pendek (<= 3 karakter, misal "RAN") tanpa filter artis!
            if (pair.Title.Length <= 3) continue;

            var results = await SearchLyricsStructuredAsync(pair.Title, null, cancellationToken);
            foreach (var t in results)
            {
                if (seenIds.Add(t.Id)) allCandidates.Add(t);
            }
        }

        if (allCandidates.Count > 0)
        {
            var ranked = RankResults(allCandidates, $"{title} {artist}", durationSeconds, album, artist);
            var best = FindBestMatch(ranked, durationSeconds);
            if (best != null && !string.IsNullOrWhiteSpace(best.SyncedLyrics))
            {
                return best;
            }
        }

        // =========================================================================
        // PASS 4: FALLBACK TERAKHIR (Query Sanitizer Pass Queries ?q=)
        // =========================================================================
        var fallbackResults = await SearchLyricsWithFallbackAsync($"{title} {artist}".Trim(), durationSeconds, album, cancellationToken);
        foreach (var t in fallbackResults)
        {
            if (seenIds.Add(t.Id)) allCandidates.Add(t);
        }

        if (allCandidates.Count > 0)
        {
            var ranked = RankResults(allCandidates, $"{title} {artist}", durationSeconds, album, artist);
            return FindBestMatch(ranked, durationSeconds);
        }

        return null;
    }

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

    public async Task<List<LyricTrack>> SearchLyricsWithFallbackAsync(
        string rawQuery, 
        double? targetDurationSec = null, 
        string? targetAlbum = null, 
        CancellationToken cancellationToken = default)
    {
        var queries = QuerySanitizer.GeneratePassQueries(rawQuery);
        if (queries.Count == 0) return new List<LyricTrack>();

        List<LyricTrack>? bestUnsyncedResults = null;

        for (int i = 0; i < queries.Count; i++)
        {
            var q = queries[i];
            if (string.IsNullOrWhiteSpace(q)) continue;

            if (i > 0)
            {
                await Task.Delay(120, cancellationToken);
            }

            try
            {
                var results = await SearchLyricsAsync(q, cancellationToken);
                if (results.Count > 0)
                {
                    var ranked = RankResults(results, rawQuery, targetDurationSec, targetAlbum);

                    if (ranked.Any(r => !string.IsNullOrWhiteSpace(r.SyncedLyrics)))
                    {
                        return ranked;
                    }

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
                // Coba query berikutnya
            }
        }

        return bestUnsyncedResults ?? new List<LyricTrack>();
    }

    private static bool HasCjk(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        return Regex.IsMatch(text, @"[\u3040-\u30ff\u3400-\u4dbf\u4e00-\u9fff\uac00-\ud7af]");
    }

    public static List<LyricTrack> RankResults(
        List<LyricTrack> tracks, 
        string queryContext, 
        double? targetDurationSec = null, 
        string? targetAlbum = null,
        string? targetArtist = null)
    {
        if (tracks == null || tracks.Count == 0) return new List<LyricTrack>();

        var cleanContext = QuerySanitizer.CleanPart(queryContext);
        var tokens = Regex.Split(cleanContext.ToLowerInvariant(), @"[\s\-_,.:;()\[\]""']+")
                          .Where(t => t.Length >= 2)
                          .Distinct()
                          .ToList();

        bool queryHasCjk = HasCjk(queryContext);

        var artistTokens = !string.IsNullOrWhiteSpace(targetArtist)
            ? Regex.Split(QuerySanitizer.CleanPart(targetArtist).ToLowerInvariant(), @"[\s\-_,.:;()\[\]""']+")
                   .Where(t => t.Length >= 2)
                   .Distinct()
                   .ToList()
            : new List<string>();

        var scored = tracks.Select(t =>
        {
            int score = 0;

            bool hasSynced = !string.IsNullOrWhiteSpace(t.SyncedLyrics);
            bool hasPlain = !string.IsNullOrWhiteSpace(t.PlainLyrics);
            if (hasSynced) score += 50;
            else if (hasPlain) score += 10;

            // === GUARDRAIL 1: SCRIPT BAHASA ASING (CJK) ===
            // Jika pencarian beraksara Latin (lagu Indonesia / Barat),
            // tetapi lirik atau nama lagu candidate mengandung karakter CJK (Jepang/Mandarin/Korea),
            // berikan penalti berat agar tidak salah memuat lirik bahasa asing!
            if (!queryHasCjk)
            {
                bool candidateHasCjk = HasCjk(t.TrackName) || HasCjk(t.ArtistName) || HasCjk(t.SyncedLyrics) || HasCjk(t.PlainLyrics);
                if (candidateHasCjk)
                {
                    score -= 250;
                }
            }

            var trackNameLower = (t.TrackName ?? t.Name ?? string.Empty).ToLowerInvariant();
            var artistNameLower = (t.ArtistName ?? string.Empty).ToLowerInvariant();

            // === GUARDRAIL 2: PENCOCOKAN ARTIS ===
            if (artistTokens.Count > 0)
            {
                bool artistMatched = artistTokens.Any(at => artistNameLower.Contains(at));
                if (artistMatched)
                {
                    score += 50; // Bonus besar jika nama musisi/artis cocok
                }
                else
                {
                    score -= 150; // Penalti berat jika musisi sama sekali tidak cocok
                }
            }

            // === PENCOCOKAN DURASI DENGAN LAGU PC ===
            if (targetDurationSec.HasValue && targetDurationSec.Value > 0 && t.Duration.HasValue && t.Duration.Value > 0)
            {
                double diff = Math.Abs(t.Duration.Value - targetDurationSec.Value);
                if (diff <= 1.5)
                {
                    score += 100; // Match identik! Sempurna
                }
                else if (diff <= 3.0)
                {
                    score += 80;  // Match sangat dekat (hanya jeda hening intro/outro)
                }
                else if (diff <= 6.0)
                {
                    score += 40;  // Rentang wajar remaster
                }
                else if (diff <= 12.0)
                {
                    score += 15;
                }
                else if (diff > 45.0)
                {
                    score -= 150; // Penalti berat: beda versi (Live/Extended/Radio Edit)
                }
                else if (diff > 20.0)
                {
                    score -= 70;  // Penalti besar
                }
            }
            else if (t.Duration.HasValue)
            {
                if (t.Duration.Value >= 45) score += 20;
                else if (t.Duration.Value > 0 && t.Duration.Value < 30) score -= 30;
            }

            // === KESESUAIAN ALBUM ===
            if (!string.IsNullOrWhiteSpace(targetAlbum) && !string.IsNullOrWhiteSpace(t.AlbumName))
            {
                if (t.AlbumName.Equals(targetAlbum, StringComparison.OrdinalIgnoreCase))
                {
                    score += 25;
                }
                else if (t.AlbumName.IndexOf(targetAlbum, StringComparison.OrdinalIgnoreCase) >= 0 ||
                         targetAlbum.IndexOf(t.AlbumName, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    score += 15;
                }
            }

            foreach (var token in tokens)
            {
                if (trackNameLower.Contains(token)) score += 15;
                if (artistNameLower.Contains(token)) score += 12;
            }

            if (cleanContext.Equals(trackNameLower, StringComparison.OrdinalIgnoreCase))
            {
                score += 30;
            }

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
    /// Memilih kandidat lirik terbaik dari daftar hasil:
    /// Memprioritaskan SyncedLyrics dengan selisih durasi terkecil terhadap lagu yang sedang diputar di PC.
    /// </summary>
    public static LyricTrack? FindBestMatch(List<LyricTrack> tracks, double? targetDurationSec = null)
    {
        if (tracks == null || tracks.Count == 0) return null;

        // 1. Jika durasi PC tersedia, cari kandidat SyncedLyrics dengan selisih durasi terkecil
        if (targetDurationSec.HasValue && targetDurationSec.Value > 0)
        {
            var syncedWithDuration = tracks
                .Where(t => !string.IsNullOrWhiteSpace(t.SyncedLyrics) && t.Duration.HasValue && t.Duration.Value > 0)
                .Select(t => new { Track = t, Diff = Math.Abs(t.Duration!.Value - targetDurationSec.Value) })
                .OrderBy(x => x.Diff)
                .ToList();

            // Selisih <= 3.5 detik: pasti versi yang tepat
            var closeMatch = syncedWithDuration.FirstOrDefault(x => x.Diff <= 3.5);
            if (closeMatch != null)
            {
                return closeMatch.Track;
            }

            // Selisih <= 8.0 detik: variasi remaster yang dapat diterima
            var acceptableMatch = syncedWithDuration.FirstOrDefault(x => x.Diff <= 8.0);
            if (acceptableMatch != null)
            {
                return acceptableMatch.Track;
            }
        }

        // 2. Fallback: ambil kandidat pertama yang memiliki SyncedLyrics (dari hasil yang sudah di-rank skornya)
        var anySynced = tracks.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t.SyncedLyrics));
        if (anySynced != null) return anySynced;

        // 3. Fallback terakhir: teks lirik biasa
        return tracks.FirstOrDefault();
    }

    public async Task<LyricTrack?> GetLyricAsync(
        string trackName, 
        string? artistName = null, 
        string? albumName = null, 
        double? durationSeconds = null, 
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(trackName)) return null;

        var queryParams = new List<string>
        {
            $"track_name={Uri.EscapeDataString(trackName.Trim())}"
        };

        if (!string.IsNullOrWhiteSpace(artistName))
        {
            queryParams.Add($"artist_name={Uri.EscapeDataString(artistName.Trim())}");
        }

        if (!string.IsNullOrWhiteSpace(albumName))
        {
            queryParams.Add($"album_name={Uri.EscapeDataString(albumName.Trim())}");
        }

        if (durationSeconds.HasValue && durationSeconds.Value > 0)
        {
            queryParams.Add($"duration={(int)Math.Round(durationSeconds.Value)}");
        }

        var url = $"https://lrclib.net/api/get?{string.Join("&", queryParams)}";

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

