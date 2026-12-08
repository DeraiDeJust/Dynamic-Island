using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using Lyrinote.Models;
using Lyrinote.Services;

namespace Lyrinote;

public partial class MainWindow : Window
{
    private readonly LyricService _lyricService;
    private readonly SystemMediaListener _mediaListener;
    private CancellationTokenSource? _searchCts;
    private LyricTrack? _selectedTrack;
    
    private DispatcherTimer? _toastTimer;

    private bool _isAutoSyncEnabled = true;
    private MediaTrackInfo? _currentDetectedTrack;

    private double _fullWidth = 920;
    private double _fullHeight = 620;
    private double _miniWidth = 320;
    private double _miniHeight = 350;
    private bool _isMiniMode = true;

    // Background Opacity State (Lyrics & Highlights are NOT dimmed)
    private double _currentBgOpacity = 1.0;

    // Karaoke Sync State
    private List<LyricLine> _syncedLines = new();
    private LyricLine? _currentActiveLine;
    private DispatcherTimer? _karaokeTimer;
    private TimeSpan _currentPosition = TimeSpan.Zero;
    private TimeSpan _lastWinPos = TimeSpan.Zero;
    private TimeSpan _syncOffset = TimeSpan.Zero;
    private bool _isKaraokeMode = true;

    public MainWindow()
    {
        InitializeComponent();
        _lyricService = new LyricService();
        _mediaListener = new SystemMediaListener();
        _mediaListener.TrackChanged += MediaListener_TrackChanged;

        // Setup shortcut handlers & lifecycle
        this.PreviewKeyDown += MainWindow_PreviewKeyDown;
        this.Loaded += MainWindow_Loaded;
        this.Closing += MainWindow_Closing;

        // Karaoke timer
        _karaokeTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(150)
        };
        _karaokeTimer.Tick += KaraokeTimer_Tick;
        _karaokeTimer.Start();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        // Posisikan di sudut kanan bawah layar yang nyaman sebagai widget melayang
        var screen = SystemParameters.WorkArea;
        this.Left = Math.Max(0, screen.Right - _miniWidth - 24);
        this.Top = Math.Max(0, screen.Bottom - _miniHeight - 24);

        SetMiniMode(true);
        UpdateTopmostVisuals();
        UpdateAutoSyncVisuals();
        ApplyBackgroundOpacity(1.0);
        StartEqualizerAnimations();

        if (_isAutoSyncEnabled)
        {
            await _mediaListener.StartAsync();
        }
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _karaokeTimer?.Stop();
        _mediaListener.Stop();
    }

    #region Window Controls & Topmost & Opacity & Mini Mode

    public void SetMiniMode(bool isMini)
    {
        _isMiniMode = isMini;

        if (_isMiniMode)
        {
            _toastTimer?.Stop();
            if (ToastBanner != null) ToastBanner.Visibility = Visibility.Collapsed;

            if (this.Width >= 500)
            {
                _fullWidth = this.Width;
                _fullHeight = this.Height;
            }

            HeaderMiniArea.Visibility = Visibility.Visible;
            HeaderFullArea.Visibility = Visibility.Collapsed;

            ViewMiniContainer.Visibility = Visibility.Visible;
            ViewFullContainer.Visibility = Visibility.Collapsed;

            this.MinWidth = 180;
            this.MinHeight = 160;
            this.Width = _miniWidth;
            this.Height = _miniHeight;

            EnsureWithinScreen();
        }
        else
        {
            HeaderMiniArea.Visibility = Visibility.Collapsed;
            HeaderFullArea.Visibility = Visibility.Visible;

            ViewMiniContainer.Visibility = Visibility.Collapsed;
            ViewFullContainer.Visibility = Visibility.Visible;

            this.MinWidth = 650;
            this.MinHeight = 420;
            this.Width = Math.Max(_fullWidth, 840);
            this.Height = Math.Max(_fullHeight, 560);

            this.Resources["LyricActiveFontSize"] = 15.5;
            this.Resources["LyricNormalFontSize"] = 14.0;
            this.Resources["LyricActivePadding"] = new Thickness(14, 7, 14, 7);
            this.Resources["LyricNormalPadding"] = new Thickness(10, 5, 10, 5);

            EnsureWithinScreen();
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            UpdateKaraokeListPaddings();
            if (_currentActiveLine != null)
            {
                if (_isMiniMode && ListMiniKaraoke.Visibility == Visibility.Visible)
                {
                    SmoothScrollToCenter(ListMiniKaraoke, _currentActiveLine);
                }
                else if (!_isMiniMode && ListFullKaraoke.Visibility == Visibility.Visible)
                {
                    SmoothScrollToCenter(ListFullKaraoke, _currentActiveLine);
                }
            }
        });
    }

    private void EnsureWithinScreen()
    {
        var screen = SystemParameters.WorkArea;
        if (this.Left + this.Width > screen.Right)
        {
            this.Left = Math.Max(0, screen.Right - this.Width - 16);
        }
        if (this.Top + this.Height > screen.Bottom)
        {
            this.Top = Math.Max(0, screen.Bottom - this.Height - 16);
        }
        if (this.Left < screen.Left) this.Left = screen.Left + 16;
        if (this.Top < screen.Top) this.Top = screen.Top + 16;
    }

    private void MainWindow_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_isMiniMode) return;

        double width = e.NewSize.Width;
        double height = e.NewSize.Height;

        // Normalisasi faktor skala berbasis lebar ideal 320px
        double factor = Math.Clamp(width / 320.0, 0.65, 1.30);

        // Skala dinamis untuk ukuran font dan padding lirik
        double normalFontSize = Math.Max(9.0, Math.Round(12.5 * factor, 1));
        double padY = Math.Max(3, Math.Round(6.0 * factor));
        double padX = Math.Max(6, Math.Round(10.0 * factor));

        this.Resources["LyricActiveFontSize"] = normalFontSize;
        this.Resources["LyricNormalFontSize"] = normalFontSize;
        this.Resources["LyricActivePadding"] = new Thickness(padX, padY, padX, padY);
        this.Resources["LyricNormalPadding"] = new Thickness(padX, padY, padX, padY);

        UpdateKaraokeListPaddings();

        if (TxtMiniTitle != null)
        {
            TxtMiniTitle.FontSize = Math.Max(9.5, Math.Round(12.0 * factor, 1));
        }

        if (TxtMiniTimer != null)
        {
            TxtMiniTimer.FontSize = Math.Max(9.0, Math.Round(11.5 * factor, 1));
        }

        if (TxtMiniLyricContent != null)
        {
            TxtMiniLyricContent.FontSize = Math.Max(9.5, Math.Round(12.0 * factor, 1));
        }

        // Adaptasi elemen header dan bilah timing jika jendela sangat ramping (< 250px)
        if (width < 250)
        {
            if (TxtMiniBrandName != null) TxtMiniBrandName.Visibility = Visibility.Collapsed;
            if (TxtExpandHeaderLabel != null) TxtExpandHeaderLabel.Visibility = Visibility.Collapsed;
            if (BtnMediaPrev != null) BtnMediaPrev.Visibility = Visibility.Collapsed;
            if (SliderMiniOpacity != null) SliderMiniOpacity.Width = 44;
        }
        else
        {
            if (TxtMiniBrandName != null) TxtMiniBrandName.Visibility = Visibility.Visible;
            if (TxtExpandHeaderLabel != null) TxtExpandHeaderLabel.Visibility = Visibility.Visible;
            if (BtnMediaPrev != null) BtnMediaPrev.Visibility = Visibility.Visible;
            if (SliderMiniOpacity != null) SliderMiniOpacity.Width = 60;
        }
        if (TxtMiniOpacityVal != null)
        {
            TxtMiniOpacityVal.Text = $"{(int)(_currentBgOpacity * 100)}%";
        }
    }

    private void BtnExpand_Click(object sender, RoutedEventArgs e)
    {
        SetMiniMode(false);
        ShowToast("⤢ Beralih ke Tampilan Penuh");
    }

    private void BtnCollapse_Click(object sender, RoutedEventArgs e)
    {
        SetMiniMode(true);
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            if (_isMiniMode)
            {
                SetMiniMode(false);
            }
            else
            {
                BtnMaximize_Click(sender, e);
            }
        }
        else
        {
            this.DragMove();
        }
    }

    private void BtnMinimize_Click(object sender, RoutedEventArgs e)
    {
        this.WindowState = WindowState.Minimized;
    }

    private void BtnMaximize_Click(object sender, RoutedEventArgs e)
    {
        if (this.WindowState == WindowState.Maximized)
        {
            this.WindowState = WindowState.Normal;
            BtnMaximize.Content = "☐";
        }
        else
        {
            this.WindowState = WindowState.Maximized;
            BtnMaximize.Content = "❐";
        }
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        this.Close();
    }

    private void BtnPin_Click(object sender, RoutedEventArgs e)
    {
        ToggleAlwaysOnTop();
    }

    private void ToggleAlwaysOnTop()
    {
        this.Topmost = !this.Topmost;
        UpdateTopmostVisuals();
    }

    private void UpdateTopmostVisuals()
    {
        if (BorderPin != null && TxtPinStatus != null)
        {
            if (this.Topmost)
            {
                BorderPin.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0E2D24"));
                BorderPin.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#145241"));
                TxtPinStatus.Text = "Pin: Aktif";
                TxtPinStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10B981"));
            }
            else
            {
                BorderPin.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#181232"));
                BorderPin.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2D2355"));
                TxtPinStatus.Text = "Pin: Mati";
                TxtPinStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7E74A2"));
            }
        }

        if (BorderMiniPin != null && TxtMiniPinIcon != null)
        {
            if (this.Topmost)
            {
                BorderMiniPin.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0E2D24"));
                BorderMiniPin.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#145241"));
                TxtMiniPinIcon.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10B981"));
                ShowToast("📌 Always-on-top: Jendela selalu tampil di atas.");
            }
            else
            {
                BorderMiniPin.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#181232"));
                BorderMiniPin.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2D2355"));
                TxtMiniPinIcon.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7E74A2"));
                ShowToast("📌 Always-on-top dinonaktifkan.");
            }
        }
    }

    private async void BtnAutoSync_Click(object sender, RoutedEventArgs e)
    {
        _isAutoSyncEnabled = !_isAutoSyncEnabled;
        UpdateAutoSyncVisuals();

        if (_isAutoSyncEnabled)
        {
            if (!_mediaListener.IsRunning)
            {
                await _mediaListener.StartAsync();
            }
            else
            {
                await _mediaListener.CheckCurrentTrackAsync();
            }
            ShowToast("🔄 Auto-Sync Aktif: Mendeteksi musik YouTube / Spotify.");
        }
        else
        {
            ShowToast("🔄 Auto-Sync dimatikan.");
        }
    }

    private void UpdateAutoSyncVisuals()
    {
        if (BorderAutoSync == null || TxtAutoSyncStatus == null) return;

        if (_isAutoSyncEnabled)
        {
            BorderAutoSync.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#064E3B"));
            BorderAutoSync.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#059669"));
            TxtAutoSyncStatus.Text = "Auto-Sync: Aktif";
            TxtAutoSyncStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#34D399"));
        }
        else
        {
            BorderAutoSync.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#27272A"));
            BorderAutoSync.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3F3F46"));
            TxtAutoSyncStatus.Text = "Auto-Sync: Mati";
            TxtAutoSyncStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A1A1AA"));
        }
    }

    private void MediaListener_TrackChanged(MediaTrackInfo info)
    {
        Dispatcher.Invoke(() =>
        {
            _currentDetectedTrack = info;
            TxtNowPlayingTitle.Text = info.DisplayText;
            TxtNowPlayingSource.Text = $"Sedang Diputar • {info.SourceApp}";
            BannerNowPlaying.Visibility = Visibility.Visible;

            // Update tampilan Mini Window (Hanya judul & artis ringkas tanpa elemen foto yang memakan tempat)
            var songDisplay = !string.IsNullOrWhiteSpace(info.CleanArtist) && !string.IsNullOrWhiteSpace(info.CleanTitle)
                ? $"{info.CleanTitle} - {info.CleanArtist}"
                : (!string.IsNullOrWhiteSpace(info.CleanTitle) ? info.CleanTitle : info.DisplayText);

            TxtMiniTitle.Text = songDisplay;
            TxtMiniTitle.ToolTip = info.DisplayText;

            if (_isAutoSyncEnabled && !string.IsNullOrWhiteSpace(info.SearchQuery))
            {
                TxtLyricSearch.Text = info.SearchQuery;
                ExecuteSearch(info.SearchQuery, isAutoSync: true);
            }
        });
    }

    private async void BtnMiniRefresh_Click(object sender, RoutedEventArgs e)
    {
        ShowToast("🔄 Memeriksa musik yang sedang diputar di Windows...");
        var track = await _mediaListener.CheckCurrentTrackAsync();
        if (track == null)
        {
            ShowToast("ℹ️ Tidak ada musik yang terdeteksi sedang berputar.");
        }
    }

    private void BtnNowPlayingSearch_Click(object sender, RoutedEventArgs e)
    {
        if (_currentDetectedTrack != null && !string.IsNullOrWhiteSpace(_currentDetectedTrack.SearchQuery))
        {
            TxtLyricSearch.Text = _currentDetectedTrack.SearchQuery;
            ExecuteSearch(_currentDetectedTrack.SearchQuery, isAutoSync: false);
        }
    }

    public void ApplyBackgroundOpacity(double opacity)
    {
        _currentBgOpacity = Math.Clamp(opacity, 0.15, 1.0);

        if (WindowBackgroundLayer != null)
        {
            WindowBackgroundLayer.Opacity = _currentBgOpacity;
        }

        if (MiniLyricStageBg != null)
        {
            MiniLyricStageBg.Opacity = _currentBgOpacity <= 0.20 ? 0.05 : _currentBgOpacity;
        }

        if (MiniTitleBarBg != null)
        {
            MiniTitleBarBg.Opacity = Math.Min(1.0, _currentBgOpacity + 0.15);
        }

        if (FullLyricStageBg != null)
        {
            FullLyricStageBg.Opacity = _currentBgOpacity <= 0.20 ? 0.05 : _currentBgOpacity;
        }

        if (TitleBarBottomBorder != null)
        {
            TitleBarBottomBorder.Opacity = _currentBgOpacity;
        }

        if (SliderMiniOpacity != null && Math.Abs(SliderMiniOpacity.Value - _currentBgOpacity) > 0.01)
        {
            SliderMiniOpacity.Value = _currentBgOpacity;
        }

        if (TxtMiniOpacityVal != null)
        {
            TxtMiniOpacityVal.Text = $"{(int)(_currentBgOpacity * 100)}%";
        }

        if (SliderOpacity != null && Math.Abs(SliderOpacity.Value - _currentBgOpacity) > 0.01)
        {
            SliderOpacity.Value = _currentBgOpacity;
        }

        if (TxtOpacityVal != null)
        {
            TxtOpacityVal.Text = $"{(int)(_currentBgOpacity * 100)}%";
        }

        // PENTING: Jendela utama selalu 1.0 agar lirik & highlight tidak pernah terpengaruh transparansi!
        this.Opacity = 1.0;
    }

    private void SliderOpacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (Math.Abs(_currentBgOpacity - e.NewValue) > 0.005)
        {
            ApplyBackgroundOpacity(e.NewValue);
        }
    }

    private void SliderMiniOpacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (Math.Abs(_currentBgOpacity - e.NewValue) > 0.005)
        {
            ApplyBackgroundOpacity(e.NewValue);
        }
    }

    private void SliderMiniOpacity_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        double step = e.Delta > 0 ? 0.05 : -0.05;
        double newOpacity = Math.Clamp(_currentBgOpacity + step, 0.15, 1.0);
        ApplyBackgroundOpacity(newOpacity);
    }

    #endregion

    #region Keyboard Shortcuts

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11)
        {
            e.Handled = true;
            SetMiniMode(!_isMiniMode);
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.M:
                    e.Handled = true;
                    SetMiniMode(!_isMiniMode);
                    break;
                case Key.T:
                    e.Handled = true;
                    ToggleAlwaysOnTop();
                    break;
                case Key.F:
                    e.Handled = true;
                    if (_isMiniMode)
                    {
                        SetMiniMode(false);
                    }
                    TxtLyricSearch.Focus();
                    TxtLyricSearch.SelectAll();
                    break;
            }
        }
    }

    #endregion

    #region Lyric Search & Operations

    private void TxtLyricSearch_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            ExecuteSearch(TxtLyricSearch.Text);
        }
    }

    private void BtnLyricSearch_Click(object sender, RoutedEventArgs e)
    {
        ExecuteSearch(TxtLyricSearch.Text);
    }

    private async void ExecuteSearch(string query, bool isAutoSync = false)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            ShowToast("⚠️ Silakan ketik nama lagu atau artis untuk mencari.");
            return;
        }

        _searchCts?.Cancel();
        _searchCts = new CancellationTokenSource();

        LyricProgress.Visibility = Visibility.Visible;
        MiniLyricProgress.Visibility = Visibility.Visible;
        EmptySearchResultsMessage.Visibility = Visibility.Collapsed;
        if (BtnEmptyGoogle != null) BtnEmptyGoogle.Visibility = Visibility.Collapsed;
        ListSearchResults.ItemsSource = null;

        TxtSelectedTitle.Text = "Mencari lirik...";
        TxtSelectedArtist.Text = $"Mencari di LRCLIB untuk \"{query.Trim()}\"...";
        TxtLyricContent.Text = "Sedang mengambil data lirik...";

        TxtMiniTitle.Text = $"Mencari: {query.Trim()}...";
        TxtMiniLyricContent.Text = "Sedang mengambil data lirik...";

        try
        {
            // Menggunakan Multi-Pass Fallback Search dengan QuerySanitizer
            var results = await _lyricService.SearchLyricsWithFallbackAsync(query, _searchCts.Token);
            LyricProgress.Visibility = Visibility.Collapsed;
            MiniLyricProgress.Visibility = Visibility.Collapsed;

            if (results.Count == 0)
            {
                TxtSelectedTitle.Text = "Lirik Tidak Ditemukan";
                TxtSelectedArtist.Text = "Lagu belum tersedia di database terbuka LRCLIB. Anda dapat mencarinya di Google:";
                TxtLyricContent.Text = $"Tidak ditemukan lirik untuk: \"{query}\"\r\n\r\n💡 Klik tombol '🌐 Buka di Google' di atas untuk mencari dan melihat lirik di Google secara langsung, lalu salin dan tempel ke catatan Anda.";

                TxtMiniTitle.Text = $"Tidak Ditemukan: {query.Trim()}";
                TxtMiniLyricContent.Text = $"Lirik belum ada di database terbuka.\r\nKlik tombol '↗' di kanan atas untuk mencari di Google!";

                if (BtnEmptyGoogle != null) BtnEmptyGoogle.Visibility = Visibility.Visible;
                if (TxtEmptyHint != null) TxtEmptyHint.Text = $"Tidak ditemukan di LRCLIB untuk \"{query.Trim()}\"";
                EmptySearchResultsMessage.Visibility = Visibility.Visible;

                ShowToast(isAutoSync ? $"ℹ️ Lirik otomatis tidak ditemukan. Klik Google untuk mencari." : "❌ Lirik tidak ditemukan.");
            }
            else
            {
                EmptySearchResultsMessage.Visibility = Visibility.Collapsed;
                if (BtnEmptyGoogle != null) BtnEmptyGoogle.Visibility = Visibility.Collapsed;
                ListSearchResults.ItemsSource = results;
                
                // PENTING: Langsung pilih dan aktifkan lirik berjalan pada lagu pertama
                _selectedTrack = results[0];
                DisplayCurrentTrack();
                ListSearchResults.SelectedItem = _selectedTrack;
                
                if (!isAutoSync)
                {
                    ShowToast($"✅ Ditemukan {results.Count} hasil untuk \"{query.Trim()}\".");
                }
            }
        }
        catch (OperationCanceledException)
        {
            LyricProgress.Visibility = Visibility.Collapsed;
            MiniLyricProgress.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            LyricProgress.Visibility = Visibility.Collapsed;
            MiniLyricProgress.Visibility = Visibility.Collapsed;
            TxtSelectedTitle.Text = "Terjadi Kesalahan";
            TxtSelectedArtist.Text = "Gagal memuat dari LRCLIB";
            TxtLyricContent.Text = $"Error: {ex.Message}";

            TxtMiniTitle.Text = "Terjadi Kesalahan";
            TxtMiniLyricContent.Text = $"Error: {ex.Message}";

            ShowToast($"❌ Gagal mencari: {ex.Message}");
        }
    }

    private void ListSearchResults_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ListSearchResults.SelectedItem is LyricTrack track)
        {
            _selectedTrack = track;
            DisplayCurrentTrack();
        }
    }

    private void DisplayCurrentTrack()
    {
        if (_selectedTrack == null) return;

        var title = _selectedTrack.DisplayTitle;
        var artist = $"{_selectedTrack.DisplayArtist} • {_selectedTrack.DisplayAlbum} ({_selectedTrack.DurationFormatted})";
        var plainLyrics = _selectedTrack.BestLyrics;

        // Full view elements
        TxtSelectedTitle.Text = title;
        TxtSelectedArtist.Text = artist;
        TxtLyricContent.Text = plainLyrics;

        // Mini view elements (Ultra-compact single line title and artist)
        var miniDisplay = !string.IsNullOrWhiteSpace(_selectedTrack.DisplayArtist)
            ? $"{_selectedTrack.DisplayTitle} - {_selectedTrack.DisplayArtist}"
            : _selectedTrack.DisplayTitle;
        TxtMiniTitle.Text = miniDisplay;
        TxtMiniTitle.ToolTip = $"{_selectedTrack.DisplayTitle} • {_selectedTrack.DisplayArtist} ({_selectedTrack.DisplayAlbum})";
        TxtMiniLyricContent.Text = plainLyrics;

        // Reset Karaoke playback tracking
        _currentPosition = TimeSpan.Zero;
        _syncOffset = TimeSpan.Zero;
        _lastWinPos = TimeSpan.Zero;
        _currentActiveLine = null;

        // Cek ketersediaan format lirik sinkronisasi (.LRC)
        if (!string.IsNullOrWhiteSpace(_selectedTrack.SyncedLyrics))
        {
            _syncedLines = LyricLine.ParseLrc(_selectedTrack.SyncedLyrics);
        }
        else
        {
            // Fallback lirik teks biasa: bungkus baris-baris teks agar tetap berjalan dalam list karaoke
            var rawLines = (plainLyrics ?? string.Empty).Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
            _syncedLines = new List<LyricLine>();
            foreach (var l in rawLines)
            {
                _syncedLines.Add(new LyricLine { Timestamp = TimeSpan.Zero, Text = l });
            }
        }

        ListMiniKaraoke.ItemsSource = null;
        ListMiniKaraoke.ItemsSource = _syncedLines;

        ListFullKaraoke.ItemsSource = null;
        ListFullKaraoke.ItemsSource = _syncedLines;

        SetKaraokeMode(true);
        UpdateKaraokeListPaddings();
    }

    private void SetKaraokeMode(bool enable = true)
    {
        _isKaraokeMode = true; // Sistem selalu berjalan dalam mode karaoke

        if (MiniCenterStage != null)
        {
            MiniCenterStage.Visibility = Visibility.Visible;
        }
        if (FullCenterStage != null)
        {
            FullCenterStage.Visibility = Visibility.Visible;
        }

        if (ListMiniKaraoke != null)
        {
            ListMiniKaraoke.Visibility = Visibility.Visible;
        }
        if (TxtMiniLyricContent != null)
        {
            TxtMiniLyricContent.Visibility = Visibility.Collapsed;
        }

        if (ListFullKaraoke != null)
        {
            ListFullKaraoke.Visibility = Visibility.Visible;
        }
        if (TxtLyricContent != null)
        {
            TxtLyricContent.Visibility = Visibility.Collapsed;
        }

        StartEqualizerAnimations();
    }

    private void KaraokeTimer_Tick(object? sender, EventArgs e)
    {
        var winPos = _mediaListener.GetCurrentPosition();
        if (winPos.HasValue && winPos.Value > TimeSpan.Zero)
        {
            if (winPos.Value != _lastWinPos)
            {
                _currentPosition = winPos.Value;
                _lastWinPos = winPos.Value;
            }
            else if (_mediaListener.IsCurrentlyPlaying())
            {
                _currentPosition += TimeSpan.FromMilliseconds(150);
            }
        }
        else if (_mediaListener.IsCurrentlyPlaying())
        {
            _currentPosition += TimeSpan.FromMilliseconds(150);
        }

        var effectiveTime = _currentPosition + _syncOffset;
        if (effectiveTime < TimeSpan.Zero) effectiveTime = TimeSpan.Zero;

        var timeStr = $"⏱ {(int)effectiveTime.TotalMinutes:D2}:{effectiveTime.Seconds:D2}";
        if (_syncOffset != TimeSpan.Zero)
        {
            timeStr += $" ({(_syncOffset.TotalSeconds > 0 ? "+" : "")}{(int)_syncOffset.TotalSeconds}s)";
        }

        if (TxtMiniTimer != null) TxtMiniTimer.Text = timeStr;
        if (TxtFullTimer != null) TxtFullTimer.Text = timeStr;
        UpdatePlayPauseButtonVisuals();

        if (_isKaraokeMode && _syncedLines.Count > 0)
        {
            LyricLine? matchLine = null;
            for (int i = 0; i < _syncedLines.Count; i++)
            {
                if (_syncedLines[i].Timestamp <= effectiveTime + TimeSpan.FromMilliseconds(250))
                {
                    matchLine = _syncedLines[i];
                }
                else
                {
                    break;
                }
            }

            if (matchLine != _currentActiveLine)
            {
                if (_currentActiveLine != null)
                {
                    _currentActiveLine.IsHighlighted = false;
                }

                if (matchLine != null)
                {
                    matchLine.IsHighlighted = true;
                    _currentActiveLine = matchLine;

                    // Smooth-scroll ke baris lirik yang sedang aktif (centered)
                    if (ListMiniKaraoke.Visibility == Visibility.Visible)
                    {
                        SmoothScrollToCenter(ListMiniKaraoke, matchLine);
                    }
                    if (ListFullKaraoke.Visibility == Visibility.Visible)
                    {
                        SmoothScrollToCenter(ListFullKaraoke, matchLine);
                    }
                }
            }
        }
    }

    private void KaraokeLine_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is LyricLine line)
        {
            SeekToPosition(line.Timestamp);
            if (_currentActiveLine != null)
            {
                _currentActiveLine.IsHighlighted = false;
            }
            line.IsHighlighted = true;
            _currentActiveLine = line;

            if (ListMiniKaraoke.Visibility == Visibility.Visible)
            {
                SmoothScrollToCenter(ListMiniKaraoke, line);
            }
            if (ListFullKaraoke.Visibility == Visibility.Visible)
            {
                SmoothScrollToCenter(ListFullKaraoke, line);
            }
        }
    }

    public void SeekToPosition(TimeSpan time)
    {
        _currentPosition = time;
        _syncOffset = TimeSpan.Zero;
        ShowToast($"⏱ Menyelaraskan lirik ke {(int)time.TotalMinutes:D2}:{time.Seconds:D2}");
    }

    #region Media Playback Controls

    private async void BtnMediaPlayPause_Click(object sender, RoutedEventArgs e)
    {
        await _mediaListener.TogglePlayPauseAsync();
        UpdatePlayPauseButtonVisuals();
    }

    private async void BtnMediaPrev_Click(object sender, RoutedEventArgs e)
    {
        await _mediaListener.SkipPreviousAsync();
    }

    private async void BtnMediaNext_Click(object sender, RoutedEventArgs e)
    {
        await _mediaListener.SkipNextAsync();
    }

    private void UpdatePlayPauseButtonVisuals()
    {
        bool isPlaying = _mediaListener.IsCurrentlyPlaying();
        if (BtnMediaPlayPause != null)
        {
            BtnMediaPlayPause.Content = isPlaying ? "⏸" : "▶";
            BtnMediaPlayPause.ToolTip = isPlaying ? "Jeda (Pause)" : "Putar (Play)";
        }
        if (BtnFullMediaPlayPause != null)
        {
            BtnFullMediaPlayPause.Content = isPlaying ? "⏸ Pause" : "▶ Play";
            BtnFullMediaPlayPause.ToolTip = isPlaying ? "Jeda (Pause)" : "Putar (Play)";
        }
    }

    #endregion

    private void BtnCopyLyric_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtLyricContent.Text))
        {
            ShowToast("⚠️ Tidak ada teks lirik untuk disalin.");
            return;
        }

        try
        {
            Clipboard.SetText(TxtLyricContent.Text);
            ShowToast("📋 Lirik berhasil disalin ke clipboard!");
        }
        catch (Exception ex)
        {
            ShowToast($"❌ Gagal menyalin ke clipboard: {ex.Message}");
        }
    }

    private void BtnSearchGoogle_Click(object sender, RoutedEventArgs e)
    {
        string query = !string.IsNullOrWhiteSpace(TxtLyricSearch.Text)
            ? TxtLyricSearch.Text
            : (_currentDetectedTrack?.DisplayText ?? "lirik lagu");

        var clean = QuerySanitizer.Clean(query);
        var searchUrl = $"https://www.google.com/search?q={Uri.EscapeDataString(clean + " lirik lagu")}";

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = searchUrl,
                UseShellExecute = true
            });
            ShowToast($"🌐 Membuka pencarian lirik Google di browser...");
        }
        catch (Exception ex)
        {
            ShowToast($"❌ Gagal membuka browser: {ex.Message}");
        }
    }

    #endregion

    #region Notification Banner (Toast)

    private void ShowToast(string message, int durationSeconds = 3)
    {
        // Pengguna meminta: semua notifikasi pada mini window dihilangkan
        if (_isMiniMode)
        {
            if (ToastBanner != null) ToastBanner.Visibility = Visibility.Collapsed;
            return;
        }

        TxtToast.Text = message;
        ToastBanner.Visibility = Visibility.Visible;

        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(durationSeconds)
        };
        _toastTimer.Tick += (s, e) =>
        {
            ToastBanner.Visibility = Visibility.Collapsed;
            _toastTimer.Stop();
        };
        _toastTimer.Start();
    }

    private void ToastClose_Click(object sender, RoutedEventArgs e)
    {
        _toastTimer?.Stop();
        ToastBanner.Visibility = Visibility.Collapsed;
    }

    #endregion

    #region Smooth Scrolling & Centering Mechanics

    private void UpdateKaraokeListPaddings()
    {
        if (ListMiniKaraoke != null && ListMiniKaraoke.ActualHeight > 60)
        {
            double vPad = Math.Max(30, (ListMiniKaraoke.ActualHeight / 2.0) - 20);
            ListMiniKaraoke.Padding = new Thickness(4, vPad, 4, vPad);
        }
        if (ListFullKaraoke != null && ListFullKaraoke.ActualHeight > 60)
        {
            double vPad = Math.Max(30, (ListFullKaraoke.ActualHeight / 2.0) - 20);
            ListFullKaraoke.Padding = new Thickness(8, vPad, 8, vPad);
        }
    }

    private void KaraokeList_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateKaraokeListPaddings();
        if (_currentActiveLine != null && sender is ListBox listBox && listBox.Visibility == Visibility.Visible)
        {
            SmoothScrollToCenter(listBox, _currentActiveLine);
        }
    }

    private void KaraokeList_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ListBox listBox)
        {
            var sv = FindVisualChild<ScrollViewer>(listBox);
            sv?.BeginAnimation(ScrollViewerBehavior.VerticalOffsetProperty, null);
        }
    }

    private void SmoothScrollToCenter(ListBox listBox, LyricLine line)
    {
        if (listBox == null || line == null || listBox.Visibility != Visibility.Visible)
            return;

        var sv = FindVisualChild<ScrollViewer>(listBox);
        if (sv == null || sv.ViewportHeight <= 0)
        {
            listBox.ScrollIntoView(line);
            return;
        }

        // Jangan menginterupsi jika pengguna sedang menahan / menyeret thumb scrollbar
        if (sv.IsMouseCaptureWithin)
            return;

        var container = listBox.ItemContainerGenerator.ContainerFromItem(line) as FrameworkElement;
        if (container == null)
        {
            listBox.UpdateLayout();
            container = listBox.ItemContainerGenerator.ContainerFromItem(line) as FrameworkElement;
            if (container == null)
            {
                listBox.ScrollIntoView(line);
                return;
            }
        }

        try
        {
            if (!container.IsDescendantOf(sv))
            {
                listBox.ScrollIntoView(line);
                return;
            }

            GeneralTransform transform = container.TransformToAncestor(sv);
            Point posInSv = transform.Transform(new Point(0, 0));

            // Posisi vertikal elemen lirik di dalam seluruh konten scroll
            double itemTopInContent = sv.VerticalOffset + posInSv.Y;
            double itemCenterInContent = itemTopInContent + (container.ActualHeight / 2.0);

            // Target offset agar elemen lirik tepat berada di tengah vertikal viewport
            double targetOffset = itemCenterInContent - (sv.ViewportHeight / 2.0);

            // Batasi target offset pada rentang scroll yang valid [0, ScrollableHeight]
            targetOffset = Math.Max(0, Math.Min(targetOffset, sv.ScrollableHeight));

            // Jika offset sudah hampir tepat (selisih < 0.5 piksel), tidak perlu animasi
            if (Math.Abs(sv.VerticalOffset - targetOffset) < 0.5)
                return;

            // Hentikan animasi sebelumnya dan set nilai awal offset
            sv.BeginAnimation(ScrollViewerBehavior.VerticalOffsetProperty, null);
            ScrollViewerBehavior.SetVerticalOffset(sv, sv.VerticalOffset);

            var animation = new DoubleAnimation
            {
                From = sv.VerticalOffset,
                To = targetOffset,
                Duration = TimeSpan.FromMilliseconds(450),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };

            animation.Completed += (s, ev) =>
            {
                sv.BeginAnimation(ScrollViewerBehavior.VerticalOffsetProperty, null);
                sv.ScrollToVerticalOffset(targetOffset);
            };

            sv.BeginAnimation(ScrollViewerBehavior.VerticalOffsetProperty, animation);
        }
        catch
        {
            listBox.ScrollIntoView(line);
        }
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent == null) return null;
        int childrenCount = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < childrenCount; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T typedChild)
                return typedChild;

            var result = FindVisualChild<T>(child);
            if (result != null)
                return result;
        }
        return null;
    }

    private bool _equalizerStarted;

    private void StartEqualizerAnimations()
    {
        if (_equalizerStarted) return;
        _equalizerStarted = true;

        StartBarAnimation(MiniEqualizerBar1, 3, 13, TimeSpan.FromMilliseconds(420));
        StartBarAnimation(MiniEqualizerBar2, 5, 14, TimeSpan.FromMilliseconds(260));
        StartBarAnimation(MiniEqualizerBar3, 2, 11, TimeSpan.FromMilliseconds(550));

        StartBarAnimation(FullEqualizerBar1, 3, 13, TimeSpan.FromMilliseconds(420));
        StartBarAnimation(FullEqualizerBar2, 5, 14, TimeSpan.FromMilliseconds(260));
        StartBarAnimation(FullEqualizerBar3, 2, 11, TimeSpan.FromMilliseconds(550));
    }

    private void StartBarAnimation(FrameworkElement? bar, double from, double to, TimeSpan duration)
    {
        if (bar == null) return;
        var anim = new DoubleAnimation
        {
            From = from,
            To = to,
            Duration = duration,
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        bar.BeginAnimation(FrameworkElement.HeightProperty, anim);
    }

    #endregion
}

public static class ScrollViewerBehavior
{
    public static readonly DependencyProperty VerticalOffsetProperty =
        DependencyProperty.RegisterAttached(
            "VerticalOffset",
            typeof(double),
            typeof(ScrollViewerBehavior),
            new FrameworkPropertyMetadata(0.0, OnVerticalOffsetChanged));

    public static double GetVerticalOffset(DependencyObject target) =>
        (double)target.GetValue(VerticalOffsetProperty);

    public static void SetVerticalOffset(DependencyObject target, double value) =>
        target.SetValue(VerticalOffsetProperty, value);

    private static void OnVerticalOffsetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ScrollViewer sv)
        {
            sv.ScrollToVerticalOffset((double)e.NewValue);
        }
    }
}
