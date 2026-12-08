using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace DynamicIsland.Models;

public class LyricLine : INotifyPropertyChanged
{
    private bool _isHighlighted;

    public TimeSpan Timestamp { get; set; }
    public string TimestampFormatted => $"{(int)Timestamp.TotalMinutes:D2}:{Timestamp.Seconds:D2}";
    public string Text { get; set; } = string.Empty;

    public bool IsHighlighted
    {
        get => _isHighlighted;
        set
        {
            if (_isHighlighted != value)
            {
                _isHighlighted = value;
                OnPropertyChanged();
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? prop = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));

    /// <summary>
    /// Mengurai teks format LRC [mm:ss.xx] menjadi daftar LyricLine
    /// </summary>
    public static List<LyricLine> ParseLrc(string lrc)
    {
        var list = new List<LyricLine>();
        if (string.IsNullOrWhiteSpace(lrc)) return list;

        var lines = lrc.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
        var regex = new Regex(@"\[(\d{1,2}):(\d{2})(?:\.(\d{1,3}))?\](.*)");

        foreach (var line in lines)
        {
            var match = regex.Match(line);
            if (match.Success)
            {
                if (int.TryParse(match.Groups[1].Value, out int min) &&
                    int.TryParse(match.Groups[2].Value, out int sec))
                {
                    int ms = 0;
                    if (match.Groups[3].Success)
                    {
                        var msStr = match.Groups[3].Value;
                        if (msStr.Length == 2) ms = int.Parse(msStr) * 10;
                        else if (msStr.Length == 3) ms = int.Parse(msStr);
                        else if (msStr.Length == 1) ms = int.Parse(msStr) * 100;
                    }

                    var text = match.Groups[4].Value.Trim();
                    // Lewatkan baris metadata seperti [ti:Title], [ar:Artist], dll
                    if (!string.IsNullOrEmpty(text) || list.Count > 0)
                    {
                        list.Add(new LyricLine
                        {
                            Timestamp = new TimeSpan(0, 0, min, sec, ms),
                            Text = text
                        });
                    }
                }
            }
        }

        list.Sort((a, b) => a.Timestamp.CompareTo(b.Timestamp));
        return list;
    }
}

