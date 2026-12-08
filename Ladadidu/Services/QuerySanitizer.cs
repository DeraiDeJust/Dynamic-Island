using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lyrinote.Services;

public static class QuerySanitizer
{
    // Pola-pola embel-embel umum pada judul video YouTube / file musik
    private static readonly string[] NoisePatterns = new[]
    {
        // Video / Audio types
        @"\b(official\s*(music)?\s*video|official\s*audio|official\s*lyric\s*video|music\s*video|video\s*clip|videoclip|mv)\b",
        @"\b(lyric\s*video|lyrics?\s*video|lirik\s*video|video\s*lirik)\b",
        @"\b(lyrics?|lirik(\s*lagu)?|teks\s*lagu)\b",
        @"\b(audio|visualizer|visualiser|audiovisual|soundtrack|ost)\b",
        
        // Performance / Version / Cover
        @"\b(live(\s*at|\s*in|\s*version|\s*performance)?|acoustic(\s*version)?|unplugged|karaoke|instrumental)\b",
        @"\b(remastered(\s*\d{4})?|remaster|deluxe\s*edition|bonus\s*track)\b",
        @"\b(cover(\s*by|\s*version|\s*acoustic)?|parody|tribute)\b",
        
        // Quality / Tags
        @"\b(hd|4k|hq|hq\s*audio|high\s*quality|1080p|720p)\b",
        @"\b(prod(\.|\s*by)?.*$)",
        @"\b(full\s*album|album\s*version)\b"
    };

    /// <summary>
    /// Membersihkan satu bagian string (judul atau artis) dari noise dan featuring artist.
    /// </summary>
    public static string CleanPart(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;

        string text = input;

        // 1. Potong teks di belakang pemisah channel atau trailing tags: '|', '//', '•'
        var pipeIndex = text.IndexOf('|');
        if (pipeIndex > 0) text = text.Substring(0, pipeIndex);
        var slashIndex = text.IndexOf("//");
        if (slashIndex > 0) text = text.Substring(0, slashIndex);
        var bulletIndex = text.IndexOf('•');
        if (bulletIndex > 0) text = text.Substring(0, bulletIndex);

        // 2. Bersihkan tanda kurung yang berisi noise: (...) atau [...]
        text = Regex.Replace(text, @"\([^\)]*(official|video|audio|lyric|lirik|remaster|live|acoustic|4k|hd|feat|ft|cover|ver\.|version|prod|clip|ost)[^\)]*\)", "", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"\[[^\]]*(official|video|audio|lyric|lirik|remaster|live|acoustic|4k|hd|feat|ft|cover|ver\.|version|prod|clip|ost)[^\]]*\]", "", RegexOptions.IgnoreCase);

        // 3. Bersihkan sisa kata noise
        foreach (var pattern in NoisePatterns)
        {
            text = Regex.Replace(text, pattern, "", RegexOptions.IgnoreCase);
        }

        // 4. Potong artis kolaborator setelah feat./ft./featuring/with
        text = Regex.Replace(text, @"\s*\b(feat\.?|ft\.?|featuring|with)\b.*$", "", RegexOptions.IgnoreCase);

        // 5. Bersihkan karakter kurung sisa, kutip, dan rapikan spasi
        text = Regex.Replace(text, @"[\(\)\[\]""']", " ");
        text = Regex.Replace(text, @"\s+", " ").Trim();
        text = text.Trim(' ', '-', '–', '—', ':');

        return text;
    }

    /// <summary>
    /// Membersihkan teks pencarian secara keseluruhan.
    /// </summary>
    public static string Clean(string input)
    {
        return CleanPart(input);
    }

    /// <summary>
    /// Menghasilkan beberapa variasi query untuk pencarian bertingkat (Multi-Pass).
    /// </summary>
    public static List<string> GeneratePassQueries(string rawInput)
    {
        var queries = new List<string>();
        if (string.IsNullOrWhiteSpace(rawInput)) return queries;

        // Cek apakah ada pemisah artis dan judul: '-', '–', '—', ':'
        var match = Regex.Match(rawInput, @"^(.*?)\s*[-–—:]\s*(.*?)$");
        if (match.Success)
        {
            var p1 = CleanPart(match.Groups[1].Value);
            var p2 = CleanPart(match.Groups[2].Value);

            if (!string.IsNullOrWhiteSpace(p1) && !string.IsNullOrWhiteSpace(p2))
            {
                // Pass 1: Judul + Artis
                var q1 = $"{p1} {p2}".Trim();
                if (!queries.Contains(q1)) queries.Add(q1);

                // Pass 2: Artis + Judul (jika urutan terbalik)
                var q2 = $"{p2} {p1}".Trim();
                if (!queries.Contains(q2)) queries.Add(q2);

                // Pass 3: Hanya Part 1 (kemungkinan besar Judul lagu inti)
                if (p1.Length > 2 && !queries.Contains(p1)) queries.Add(p1);

                // Pass 4: Hanya Part 2 (kemungkinan Judul jika Part 1 adalah Artis)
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

        // Pass 5: Seluruh teks dibersihkan
        var fullCleaned = CleanPart(rawInput);
        if (!string.IsNullOrWhiteSpace(fullCleaned) && !queries.Contains(fullCleaned))
        {
            queries.Add(fullCleaned);
        }

        // Pass 6: Raw Input (fallback terakhir)
        if (!queries.Contains(rawInput.Trim()))
        {
            queries.Add(rawInput.Trim());
        }

        return queries;
    }
}

