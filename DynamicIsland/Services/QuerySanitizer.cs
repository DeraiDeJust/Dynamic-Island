using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace DynamicIsland.Services;

public static class QuerySanitizer
{
    private static readonly string[] NoisePatterns = new[]
    {
        @"\b(official\s*(music)?\s*video|official\s*audio|official\s*lyric\s*video|music\s*video|video\s*clip|videoclip|mv)\b",
        @"\b(lyric\s*video|lyrics?\s*video|lirik\s*video|video\s*lirik)\b",
        @"\b(lyrics?|lirik(\s*lagu)?|teks\s*lagu)\b",
        @"\b(audio|visualizer|visualiser|audiovisual|soundtrack|ost)\b",
        @"\b(live(\s*at|\s*in|\s*version|\s*performance)?|acoustic(\s*version)?|unplugged|karaoke|instrumental)\b",
        @"\b(remastered(\s*\d{4})?|remaster|deluxe\s*edition|bonus\s*track)\b",
        @"\b(cover(\s*by|\s*version|\s*acoustic)?|parody|tribute)\b",
        @"\b(hd|4k|hq|hq\s*audio|high\s*quality|1080p|720p)\b",
        @"\b(prod(\.|\s*by)?.*$)",
        @"\b(full\s*album|album\s*version)\b"
    };

    public static string CleanPart(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;

        string text = input;

        // Bersihkan prefix notifikasi tab browser, contoh "(1622) Bruno Mars" -> "Bruno Mars"
        text = Regex.Replace(text, @"^\(\d+\)\s*", "");

        var pipeIndex = text.IndexOf('|');
        if (pipeIndex > 0) text = text.Substring(0, pipeIndex);
        var slashIndex = text.IndexOf("//");
        if (slashIndex > 0) text = text.Substring(0, slashIndex);
        var bulletIndex = text.IndexOf('•');
        if (bulletIndex > 0) text = text.Substring(0, bulletIndex);

        text = Regex.Replace(text, @"\([^\)]*(official|video|audio|lyric|lirik|remaster|live|acoustic|4k|hd|feat|ft|cover|ver\.|version|prod|clip|ost)[^\)]*\)", "", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"\[[^\]]*(official|video|audio|lyric|lirik|remaster|live|acoustic|4k|hd|feat|ft|cover|ver\.|version|prod|clip|ost)[^\]]*\]", "", RegexOptions.IgnoreCase);

        // Bersihkan tahun dalam tanda kurung / siku, misal "(2026)", "[2024 Remaster]"
        text = Regex.Replace(text, @"\(\s*(19\d{2}|20\d{2})\s*(remaster|remastered|version|edit|audio|video|live)?\s*\)", "", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"\[\s*(19\d{2}|20\d{2})\s*(remaster|remastered|version|edit|audio|video|live)?\s*\]", "", RegexOptions.IgnoreCase);

        foreach (var pattern in NoisePatterns)
        {
            text = Regex.Replace(text, pattern, "", RegexOptions.IgnoreCase);
        }

        text = Regex.Replace(text, @"\s*\b(feat\.?|ft\.?|featuring|with)\b.*$", "", RegexOptions.IgnoreCase);

        // Guardrail 1: Bersihkan trailing year di akhir judul (misal "Pandangan Pertama 2026" -> "Pandangan Pertama")
        // Hanya buang tahun jika ada kata sebelum tahun tersebut (bukan judul murni angka seperti "2002" atau "1999")!
        var trailingYearMatch = Regex.Match(text, @"^(.*?)\s+\b(19\d{2}|20\d{2})\b\s*$");
        if (trailingYearMatch.Success)
        {
            var prefix = trailingYearMatch.Groups[1].Value.Trim();
            if (prefix.Length >= 2 && !Regex.IsMatch(prefix, @"^\d+$"))
            {
                text = prefix;
            }
        }

        text = Regex.Replace(text, @"[\(\)\[\]""']", " ");
        text = Regex.Replace(text, @"\s+", " ").Trim();
        text = text.Trim(' ', '-', '–', '—', ':');

        return text;
    }

    public static string Clean(string input) => CleanPart(input);

    /// <summary>
    /// Membersihkan teks khusus untuk TAMPILAN di layar:
    /// Menghapus noise video seperti (Official Music Video), [Official Audio], (Lirik Video), [4K], notifikasi tab (1622),
    /// TETAPI TETAP MEMPERTAHANKAN nama cover, feat/ft, keterangan lagu, dsb. agar judul tidak termutilasi!
    /// </summary>
    public static string CleanDisplayPart(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;

        string text = input;

        // Bersihkan prefix notifikasi tab browser, contoh "(1622) Bruno Mars" -> "Bruno Mars"
        text = Regex.Replace(text, @"^\(\d+\)\s*", "");

        // Hapus noise video umum saja di dalam tanda kurung/siku:
        text = Regex.Replace(text, @"\([^\)]*(official\s*(music)?\s*video|official\s*audio|video\s*clip|videoclip|mv|4k|hd|hq)[^\)]*\)", "", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"\[[^\]]*(official\s*(music)?\s*video|official\s*audio|video\s*clip|videoclip|mv|4k|hd|hq)[^\]]*\]", "", RegexOptions.IgnoreCase);

        // Hapus label lirik video murni jika hanya berupa "(Lyric Video)" atau "[Lirik Lagu]"
        text = Regex.Replace(text, @"\([^\)]*(lyric\s*video|lyrics?\s*video|lirik\s*video|video\s*lirik)\b[^\)]*\)", "", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"\[[^\]]*(lyric\s*video|lyrics?\s*video|lirik\s*video|video\s*lirik)\b[^\]]*\]", "", RegexOptions.IgnoreCase);

        text = Regex.Replace(text, @"\s+", " ").Trim();
        text = text.Trim(' ', '-', '–', '—', ':');

        return text;
    }

    public static List<string> GeneratePassQueries(string rawInput)
    {
        var queries = new List<string>();
        if (string.IsNullOrWhiteSpace(rawInput)) return queries;

        var match = Regex.Match(rawInput, @"^(.*?)\s*[-–—:]\s*(.*?)$");
        if (match.Success)
        {
            var p1 = CleanPart(match.Groups[1].Value);
            var p2 = CleanPart(match.Groups[2].Value);

            if (!string.IsNullOrWhiteSpace(p1) && !string.IsNullOrWhiteSpace(p2))
            {
                var q1 = $"{p1} {p2}".Trim();
                if (!queries.Contains(q1)) queries.Add(q1);

                var q2 = $"{p2} {p1}".Trim();
                if (!queries.Contains(q2)) queries.Add(q2);

                if (p1.Length > 2 && !queries.Contains(p1)) queries.Add(p1);
                if (p2.Length > 2 && !queries.Contains(p2)) queries.Add(p2);
            }
            else if (!string.IsNullOrWhiteSpace(p1))
            {
                if (!queries.Contains(p1)) queries.Add(p1);
            }
            else if (!string.IsNullOrWhiteSpace(p2))
            {
                if (!queries.Contains(p2)) queries.Add(p2);
            }
        }

        var fullCleaned = CleanPart(rawInput);
        if (!string.IsNullOrWhiteSpace(fullCleaned) && !queries.Contains(fullCleaned))
        {
            queries.Add(fullCleaned);
        }

        if (!queries.Contains(rawInput.Trim()))
        {
            queries.Add(rawInput.Trim());
        }

        return queries;
    }
}

