using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Models;
using DynamicIsland.Services;

namespace DynamicIsland;

public partial class IslandWindow : Window
{
    public enum IslandState
    {
        State1_Idle,    // Menempel kecil di bezel atas (240x32): 2 Bar Mata Digital Ekspresif (#C084FC)
        State2_Music,   // Menampilkan lirik aktif 2-baris & spektrum audio saat lagu bermain (320x46)
        State3_Full     // Membesar penuh menampilkan lirik 3-baris & kontrol multimedia (490x100)
    }

    public enum EyeExpression
    {
        Sleep,    // 2 garis horizontal tidur (Zzz...), bernapas lembut (Default saat startup & diam)
        Standby,  // Idle terjaga segar (2 kapsul 5x11, kedip spontan & melirik alami)
        Drowsy,   // Mengantuk (10 detik terakhir sebelum tidur: mata sayu 5.8x5.5, kedip lambat & berat)
        Happy,    // 2 lengkungan mata tersenyum ramah (◠ ◠) saat hover
        Wink,     // Mengedip genit (◠ -) saat diklik
        Shocked   // Mata membulat lebar kaget (◉ ◉) saat ditarik / klik kanan
    }

    #region Dependency Properties for Smooth Vector Morphing

    public static readonly DependencyProperty NotchWidthProperty =
        DependencyProperty.Register(nameof(NotchWidth), typeof(double), typeof(IslandWindow),
            new FrameworkPropertyMetadata(100.0, OnNotchDimensionChanged));

    public static readonly DependencyProperty NotchHeightProperty =
        DependencyProperty.Register(nameof(NotchHeight), typeof(double), typeof(IslandWindow),
            new FrameworkPropertyMetadata(26.0, OnNotchDimensionChanged));

    public double NotchWidth
    {
        get => (double)GetValue(NotchWidthProperty);
        set => SetValue(NotchWidthProperty, value);
    }

    public double NotchHeight
    {
        get => (double)GetValue(NotchHeightProperty);
        set => SetValue(NotchHeightProperty, value);
    }

    private static void OnNotchDimensionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is IslandWindow window)
        {
            window.UpdateNotchGeometry(window.NotchWidth, window.NotchHeight);
        }
    }

    #endregion

    private static readonly LinearGradientBrush FadeMaskBrush = new()
    {
        StartPoint = new Point(0, 0.5),
        EndPoint = new Point(1, 0.5),
        GradientStops = new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.0),
            new GradientStop(Color.FromArgb(255, 0, 0, 0), 0.08),
            new GradientStop(Color.FromArgb(255, 0, 0, 0), 0.92),
            new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0)
        }
    };

    private IslandState _currentState = IslandState.State1_Idle;
    private bool _isPlaying = false;
    private EyeExpression _currentEyeExpr = (EyeExpression)(-1);
    private readonly DispatcherTimer _eyeBlinkTimer = new();
    private readonly DispatcherTimer _eyeResetTimer = new();
    private readonly DispatcherTimer _drowsyTimer = new();
    private readonly DispatcherTimer _sleepTimer = new();
    private readonly Random _random = new();
    private int _blinkCount = 0;

    private readonly SystemMediaListener _mediaListener = new();
    private readonly LyricService _lyricService = new();

    private List<LyricLine> _currentLyrics = new();
    private MediaTrackInfo? _currentTrack;
    private TimeSpan _currentDuration = TimeSpan.Zero;
    private TimeSpan _currentPosition = TimeSpan.Zero;
    private string _currentSongInfo = "Menunggu musik...";

    private readonly DispatcherTimer _syncTimer = new();
    private readonly DispatcherTimer _hoverDebounceTimer = new();
    private Storyboard? _spectrumStoryboard;

    private bool _isDraggingSlider = false;
    private CancellationTokenSource? _lyricCts;

    public IslandWindow()
    {
        InitializeComponent();

        _syncTimer.Interval = TimeSpan.FromMilliseconds(200);
        _syncTimer.Tick += SyncTimer_Tick;

        _hoverDebounceTimer.Interval = TimeSpan.FromMilliseconds(180);
        _hoverDebounceTimer.Tick += (s, e) =>
        {
            _hoverDebounceTimer.Stop();
            if (!IslandContainer.IsMouseOver)
            {
                SetHoverGlow(false);
            }
        };

        _eyeBlinkTimer.Interval = TimeSpan.FromMilliseconds(3200);
        _eyeBlinkTimer.Tick += (s, e) =>
        {
            int minMs = (_currentEyeExpr == EyeExpression.Drowsy) ? 3800 : 2800;
            int maxMs = (_currentEyeExpr == EyeExpression.Drowsy) ? 6000 : 4500;
            _eyeBlinkTimer.Interval = TimeSpan.FromMilliseconds(_random.Next(minMs, maxMs));
            TriggerEyeBlink();
        };

        _eyeResetTimer.Interval = TimeSpan.FromMilliseconds(1600);
        _eyeResetTimer.Tick += (s, e) =>
        {
            _eyeResetTimer.Stop();
            if (_currentState == IslandState.State1_Idle && !_isDragging)
            {
                if (IslandContainer.IsMouseOver)
                    SetEyeExpression(EyeExpression.Happy);
                else
                    StartIdleCountdown();
            }
        };

        // Inactivity Lifecycle: Detik ke-50 masuk Drowsy (sayu), Detik ke-60 masuk Sleep (tidur)
        _drowsyTimer.Interval = TimeSpan.FromSeconds(50);
        _drowsyTimer.Tick += (s, e) =>
        {
            _drowsyTimer.Stop();
            if (_currentState == IslandState.State1_Idle && !_isDragging)
            {
                SetEyeExpression(EyeExpression.Drowsy, force: true);
            }
        };

        _sleepTimer.Interval = TimeSpan.FromSeconds(60);
        _sleepTimer.Tick += (s, e) =>
        {
            _sleepTimer.Stop();
            if (_currentState == IslandState.State1_Idle && !_isDragging)
            {
                SetEyeExpression(EyeExpression.Sleep, force: true);
            }
        };
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        // Muat posisi terakhir (atau default di tengah atas monitor)
        LoadPositionSettings();

        // Inisialisasi animasi spectrum audio yang fluid
        InitSpectrumAnimation();

        // Pantau perubahan ukuran kontainer agar marquee langsung disesuaikan secara real-time
        HookContainerSizeChangedEvents();

        // Inisialisasi geometri Notch State 1 (Idle Companion 100x26 dengan 2 Bar Mata Murni)
        UpdateNotchGeometry(100, 26);
        ApplyStateDimensions(IslandState.State1_Idle, animate: false);
        StartHoverGlowAnimations();
        SetHoverGlow(false);
        StopIdleCountdown();
        SetEyeExpression(EyeExpression.Sleep, force: true);
        _eyeBlinkTimer.Start();

        // Mulai listener media sistem Windows (GSMTC)
        _mediaListener.TrackChanged += MediaListener_TrackChanged;
        _mediaListener.PlaybackStateChanged += MediaListener_PlaybackStateChanged;
        _mediaListener.PositionChanged += MediaListener_PositionChanged;

        bool started = await _mediaListener.StartAsync();
        if (started)
        {
            _syncTimer.Start();
        }
    }

    #region Pure Expressive Digital Eye System (Smooth Vector Morphing #C084FC)

    private void StartIdleCountdown()
    {
        StopIdleCountdown();
        if (_currentState == IslandState.State1_Idle && !_isDragging)
        {
            SetEyeExpression(EyeExpression.Standby, force: true);
            _drowsyTimer.Start();
            _sleepTimer.Start();
        }
    }

    private void StopIdleCountdown()
    {
        _drowsyTimer.Stop();
        _sleepTimer.Stop();
    }

    private void SetEyeExpression(EyeExpression expr, bool force = false)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => SetEyeExpression(expr, force));
            return;
        }

        if (!force && _currentEyeExpr == expr) return;
        _currentEyeExpr = expr;
        if (EyeLeft == null || EyeRight == null) return;

        // Hentikan animasi breathing & partikel aktif sebelum berganti ekspresi
        EyeLeft.BeginAnimation(UIElement.OpacityProperty, null);
        EyeRight.BeginAnimation(UIElement.OpacityProperty, null);
        EyeLeftArc?.BeginAnimation(UIElement.OpacityProperty, null);
        EyeRightArc?.BeginAnimation(UIElement.OpacityProperty, null);
        StopAllParticles();

        var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        var easeInOut = new CubicEase { EasingMode = EasingMode.EaseInOut };

        switch (expr)
        {
            case EyeExpression.Standby:
                // Sembunyikan Arc, Tampilkan Kapsul Standby Tegak Segar
                ShowArcEyes(left: false, right: false);
                MorphEye(EyeLeft, EyeLeftScale, EyeLeftTranslate, EyeLeftRotate,
                    targetWidth: 5.0, targetHeight: 11.0, targetCornerRadius: new CornerRadius(2.5),
                    targetAngle: 0.0, targetTranslateX: 0.0, targetTranslateY: 0.0,
                    targetScaleX: 1.0, targetScaleY: 1.0, targetOpacity: 1.0,
                    durationMs: 240, easing: easeOut);

                MorphEye(EyeRight, EyeRightScale, EyeRightTranslate, EyeRightRotate,
                    targetWidth: 5.0, targetHeight: 11.0, targetCornerRadius: new CornerRadius(2.5),
                    targetAngle: 0.0, targetTranslateX: 0.0, targetTranslateY: 0.0,
                    targetScaleX: 1.0, targetScaleY: 1.0, targetOpacity: 1.0,
                    durationMs: 240, easing: easeOut);
                break;

            case EyeExpression.Drowsy:
                // Sembunyikan Arc, Tampilkan Kapsul Mata Sayu Mengantuk (10 detik sebelum tidur)
                ShowArcEyes(left: false, right: false);
                var drowsyEase = new CubicEase { EasingMode = EasingMode.EaseInOut };
                MorphEye(EyeLeft, EyeLeftScale, EyeLeftTranslate, EyeLeftRotate,
                    targetWidth: 5.8, targetHeight: 5.5, targetCornerRadius: new CornerRadius(2.5),
                    targetAngle: 0.0, targetTranslateX: 0.0, targetTranslateY: 1.2,
                    targetScaleX: 1.0, targetScaleY: 1.0, targetOpacity: 0.88,
                    durationMs: 450, easing: drowsyEase);

                MorphEye(EyeRight, EyeRightScale, EyeRightTranslate, EyeRightRotate,
                    targetWidth: 5.8, targetHeight: 5.5, targetCornerRadius: new CornerRadius(2.5),
                    targetAngle: 0.0, targetTranslateX: 0.0, targetTranslateY: 1.2,
                    targetScaleX: 1.0, targetScaleY: 1.0, targetOpacity: 0.88,
                    durationMs: 450, easing: drowsyEase);
                break;

            case EyeExpression.Sleep:
                // Sembunyikan Arc, Tampilkan Kapsul Pipih Tidur Tenang
                ShowArcEyes(left: false, right: false);
                MorphEye(EyeLeft, EyeLeftScale, EyeLeftTranslate, EyeLeftRotate,
                    targetWidth: 12.0, targetHeight: 2.2, targetCornerRadius: new CornerRadius(1.1),
                    targetAngle: 0.0, targetTranslateX: 0.0, targetTranslateY: 0.0,
                    targetScaleX: 1.0, targetScaleY: 1.0, targetOpacity: 0.85,
                    durationMs: 280, easing: easeInOut);

                MorphEye(EyeRight, EyeRightScale, EyeRightTranslate, EyeRightRotate,
                    targetWidth: 12.0, targetHeight: 2.2, targetCornerRadius: new CornerRadius(1.1),
                    targetAngle: 0.0, targetTranslateX: 0.0, targetTranslateY: 0.0,
                    targetScaleX: 1.0, targetScaleY: 1.0, targetOpacity: 0.85,
                    durationMs: 280, easing: easeInOut);

                // Animasi breathing halus setelah bentuk selesai memipih
                var breathAnim = new DoubleAnimation(0.40, 0.90, TimeSpan.FromMilliseconds(1800))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = easeInOut,
                    BeginTime = TimeSpan.FromMilliseconds(280)
                };
                EyeLeft.BeginAnimation(UIElement.OpacityProperty, breathAnim);
                EyeRight.BeginAnimation(UIElement.OpacityProperty, breathAnim);

                // Mulai partikel Zzz mengapung lembut
                PlayZzzAnimation();
                break;

            case EyeExpression.Happy:
                // Lengkungan Tersenyum Bahagia Sejati (◠ ◠)
                ShowArcEyes(left: true, right: true);
                // Animasi sparkle bintang tunggal berkedip lembut (tidak lebay)
                PlaySparkleAnimation();
                break;

            case EyeExpression.Wink:
                // Mata Kiri Tersenyum (◠), Mata Kanan Mengedip (Playful Wink Slit)
                ShowArcEyes(left: true, right: false);
                MorphEye(EyeRight, EyeRightScale, EyeRightTranslate, EyeRightRotate,
                    targetWidth: 10.0, targetHeight: 2.0, targetCornerRadius: new CornerRadius(1.0),
                    targetAngle: 0.0, targetTranslateX: 0.0, targetTranslateY: 0.4,
                    targetScaleX: 1.0, targetScaleY: 1.0, targetOpacity: 1.0,
                    durationMs: 180, easing: easeInOut);

                // Pop mikro hati cinta melayang manis
                PlayHeartAnimation();
                break;

            case EyeExpression.Shocked:
                // Sembunyikan Arc, Tampilkan Mata Bulat Lebar Kaget (◉ ◉)
                ShowArcEyes(left: false, right: false);
                var backEase = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 };
                MorphEye(EyeLeft, EyeLeftScale, EyeLeftTranslate, EyeLeftRotate,
                    targetWidth: 12.0, targetHeight: 12.0, targetCornerRadius: new CornerRadius(6.0),
                    targetAngle: 0.0, targetTranslateX: 0.0, targetTranslateY: 0.0,
                    targetScaleX: 1.15, targetScaleY: 1.15, targetOpacity: 1.0,
                    durationMs: 180, easing: backEase);

                MorphEye(EyeRight, EyeRightScale, EyeRightTranslate, EyeRightRotate,
                    targetWidth: 12.0, targetHeight: 12.0, targetCornerRadius: new CornerRadius(6.0),
                    targetAngle: 0.0, targetTranslateX: 0.0, targetTranslateY: 0.0,
                    targetScaleX: 1.15, targetScaleY: 1.15, targetOpacity: 1.0,
                    durationMs: 180, easing: backEase);

                // Tetes keringat cyber + getaran mikro panik
                PlaySweatAnimation();
                PlayMicroTremor();
                break;
        }
    }

    /// <summary>
    /// Animasi perpindahan bentuk fisik mata vektor secara halus & simultan:
    /// Menghitung interpolasi Width, Height, CornerRadius, Angle, TranslateX/Y, ScaleX/Y, dan Opacity.
    /// </summary>
    private void MorphEye(
        Border eye, 
        ScaleTransform scale, 
        TranslateTransform translate, 
        RotateTransform rotate,
        double targetWidth, 
        double targetHeight, 
        CornerRadius targetCornerRadius,
        double targetAngle = 0.0,
        double targetTranslateX = 0.0,
        double targetTranslateY = 0.0,
        double targetScaleX = 1.0,
        double targetScaleY = 1.0,
        double targetOpacity = 1.0,
        int durationMs = 260,
        IEasingFunction? easing = null)
    {
        easing ??= new CubicEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(durationMs);

        // 1. Width
        double curW = eye.ActualWidth > 0 ? eye.ActualWidth : (double.IsNaN(eye.Width) ? targetWidth : eye.Width);
        var animW = new DoubleAnimation(curW, targetWidth, duration) { EasingFunction = easing };
        animW.Completed += (s, e) => { eye.BeginAnimation(FrameworkElement.WidthProperty, null); eye.Width = targetWidth; };
        eye.BeginAnimation(FrameworkElement.WidthProperty, animW);

        // 2. Height
        double curH = eye.ActualHeight > 0 ? eye.ActualHeight : (double.IsNaN(eye.Height) ? targetHeight : eye.Height);
        var animH = new DoubleAnimation(curH, targetHeight, duration) { EasingFunction = easing };
        animH.Completed += (s, e) => { eye.BeginAnimation(FrameworkElement.HeightProperty, null); eye.Height = targetHeight; };
        eye.BeginAnimation(FrameworkElement.HeightProperty, animH);

        // 3. Corner Radius (Smooth Vector Curvature Morphing)
        var animRadius = new CornerRadiusAnimation
        {
            From = eye.CornerRadius,
            To = targetCornerRadius,
            Duration = duration,
            EasingFunction = easing
        };
        animRadius.Completed += (s, e) => { eye.BeginAnimation(Border.CornerRadiusProperty, null); eye.CornerRadius = targetCornerRadius; };
        eye.BeginAnimation(Border.CornerRadiusProperty, animRadius);

        // 4. Angle
        var animAngle = new DoubleAnimation(rotate.Angle, targetAngle, duration) { EasingFunction = easing };
        animAngle.Completed += (s, e) => { rotate.BeginAnimation(RotateTransform.AngleProperty, null); rotate.Angle = targetAngle; };
        rotate.BeginAnimation(RotateTransform.AngleProperty, animAngle);

        // 5. Translate X
        var animTx = new DoubleAnimation(translate.X, targetTranslateX, duration) { EasingFunction = easing };
        animTx.Completed += (s, e) => { translate.BeginAnimation(TranslateTransform.XProperty, null); translate.X = targetTranslateX; };
        translate.BeginAnimation(TranslateTransform.XProperty, animTx);

        // 6. Translate Y
        var animTy = new DoubleAnimation(translate.Y, targetTranslateY, duration) { EasingFunction = easing };
        animTy.Completed += (s, e) => { translate.BeginAnimation(TranslateTransform.YProperty, null); translate.Y = targetTranslateY; };
        translate.BeginAnimation(TranslateTransform.YProperty, animTy);

        // 7. Scale X
        var animSx = new DoubleAnimation(scale.ScaleX, targetScaleX, duration) { EasingFunction = easing };
        animSx.Completed += (s, e) => { scale.BeginAnimation(ScaleTransform.ScaleXProperty, null); scale.ScaleX = targetScaleX; };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, animSx);

        // 8. Scale Y
        var animSy = new DoubleAnimation(scale.ScaleY, targetScaleY, duration) { EasingFunction = easing };
        animSy.Completed += (s, e) => { scale.BeginAnimation(ScaleTransform.ScaleYProperty, null); scale.ScaleY = targetScaleY; };
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, animSy);

        // 9. Opacity
        var animOp = new DoubleAnimation(eye.Opacity, targetOpacity, duration) { EasingFunction = easing };
        animOp.Completed += (s, e) => { eye.BeginAnimation(UIElement.OpacityProperty, null); eye.Opacity = targetOpacity; };
        eye.BeginAnimation(UIElement.OpacityProperty, animOp);
    }

    private void TriggerEyeBlink()
    {
        if (_currentState != IslandState.State1_Idle) return;
        if (_currentEyeExpr != EyeExpression.Standby && _currentEyeExpr != EyeExpression.Drowsy) return;

        bool isDrowsy = _currentEyeExpr == EyeExpression.Drowsy;

        // Kedipan saat Drowsy lebih lambat, berat & mengantuk (320ms vs 180ms)
        int durationMs = isDrowsy ? 320 : 180;
        var blinkAnim = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(durationMs)
        };
        var easeIn = new QuadraticEase { EasingMode = EasingMode.EaseIn };
        var easeOut = new QuadraticEase { EasingMode = EasingMode.EaseOut };

        blinkAnim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromPercent(0.0)));
        blinkAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0.12, KeyTime.FromPercent(0.50), easeIn));
        blinkAnim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromPercent(1.00), easeOut));

        blinkAnim.Completed += (s, e) =>
        {
            EyeLeftScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            EyeRightScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            EyeLeftScale.ScaleY = 1.0;
            EyeRightScale.ScaleY = 1.0;
        };

        EyeLeftScale.BeginAnimation(ScaleTransform.ScaleYProperty, blinkAnim);
        EyeRightScale.BeginAnimation(ScaleTransform.ScaleYProperty, blinkAnim);

        // Hanya melirik jika sedang segar (Standby), bukan saat mengantuk (Drowsy)
        if (!isDrowsy)
        {
            _blinkCount++;
            if (_blinkCount % 3 == 0)
            {
                TriggerEyeGlance();
            }
        }
    }

    private void TriggerEyeGlance()
    {
        if (_currentState != IslandState.State1_Idle || _currentEyeExpr != EyeExpression.Standby) return;

        double offset = (_random.Next(2) == 0) ? -3.0 : 3.0;
        var glanceAnim = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(800)
        };
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };

        glanceAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromPercent(0.0)));
        glanceAnim.KeyFrames.Add(new EasingDoubleKeyFrame(offset, KeyTime.FromPercent(0.25), ease));
        glanceAnim.KeyFrames.Add(new EasingDoubleKeyFrame(offset, KeyTime.FromPercent(0.70)));
        glanceAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromPercent(1.00), ease));

        glanceAnim.Completed += (s, e) =>
        {
            EyeLeftTranslate.BeginAnimation(TranslateTransform.XProperty, null);
            EyeRightTranslate.BeginAnimation(TranslateTransform.XProperty, null);
            EyeLeftTranslate.X = 0;
            EyeRightTranslate.X = 0;
        };

        EyeLeftTranslate.BeginAnimation(TranslateTransform.XProperty, glanceAnim);
        EyeRightTranslate.BeginAnimation(TranslateTransform.XProperty, glanceAnim);
    }

    #region Micro-Particle Animations (ZZZ, Sparkles, Heart, Sweat & Tremor)

    private void PlayZzzAnimation()
    {
        if (ParticleZ1 == null || ParticleZ2 == null) return;

        // Z1 Opacity (Loop)
        var z1Op = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        z1Op.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        z1Op.KeyFrames.Add(new SplineDoubleKeyFrame(0.85, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(300)), new KeySpline(0.2, 0.8, 0.4, 1.0)));
        z1Op.KeyFrames.Add(new LinearDoubleKeyFrame(0.80, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1500))));
        z1Op.KeyFrames.Add(new SplineDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(2200)), new KeySpline(0.4, 0.0, 0.8, 0.4)));
        ParticleZ1.BeginAnimation(UIElement.OpacityProperty, z1Op);

        // Z1 Drift Y & X
        var z1Ty = new DoubleAnimation(-6.0, -16.0, TimeSpan.FromMilliseconds(2200))
        {
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut }
        };
        TransZ1.BeginAnimation(TranslateTransform.YProperty, z1Ty);

        var z1Tx = new DoubleAnimation(24.0, 28.0, TimeSpan.FromMilliseconds(2200))
        {
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut }
        };
        TransZ1.BeginAnimation(TranslateTransform.XProperty, z1Tx);

        // Z2 Opacity (Loop, Staggered by 650ms)
        var z2Op = new DoubleAnimationUsingKeyFrames
        {
            BeginTime = TimeSpan.FromMilliseconds(650),
            RepeatBehavior = RepeatBehavior.Forever
        };
        z2Op.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        z2Op.KeyFrames.Add(new SplineDoubleKeyFrame(0.95, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(350)), new KeySpline(0.2, 0.8, 0.4, 1.0)));
        z2Op.KeyFrames.Add(new LinearDoubleKeyFrame(0.85, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1600))));
        z2Op.KeyFrames.Add(new SplineDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(2400)), new KeySpline(0.4, 0.0, 0.8, 0.4)));
        ParticleZ2.BeginAnimation(UIElement.OpacityProperty, z2Op);

        // Z2 Drift Y & X
        var z2Ty = new DoubleAnimation(-10.0, -22.0, TimeSpan.FromMilliseconds(2400))
        {
            BeginTime = TimeSpan.FromMilliseconds(650),
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut }
        };
        TransZ2.BeginAnimation(TranslateTransform.YProperty, z2Ty);

        var z2Tx = new DoubleAnimation(30.0, 36.0, TimeSpan.FromMilliseconds(2400))
        {
            BeginTime = TimeSpan.FromMilliseconds(650),
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut }
        };
        TransZ2.BeginAnimation(TranslateTransform.XProperty, z2Tx);
    }

    private void PlaySparkleAnimation()
    {
        if (ParticleSparkleR == null) return;

        // Sparkle Tunggal di Kanan Atas: Kelap-kelip lembut, elegan & manis (tanpa patahan / jump)
        // 1. Initial smooth entrance: fade in dari 0 ke 0.85 dalam 240ms
        var fadeIn = new DoubleAnimation(0.0, 0.85, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

        fadeIn.Completed += (s, e) =>
        {
            // Pastikan ekspresi masih Happy sebelum mengaktifkan loop
            if (_currentEyeExpr != EyeExpression.Happy) return;

            // Loop sinusoidal yang sempurna tanpa diskontinuitas (AutoReverse bolak-balik mulus)
            var twinkleOp = new DoubleAnimation(0.85, 0.25, TimeSpan.FromMilliseconds(950))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            ParticleSparkleR.BeginAnimation(UIElement.OpacityProperty, twinkleOp);

            var twinkleScale = new DoubleAnimation(1.05, 0.82, TimeSpan.FromMilliseconds(950))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            ScaleSparkleR.BeginAnimation(ScaleTransform.ScaleXProperty, twinkleScale);
            ScaleSparkleR.BeginAnimation(ScaleTransform.ScaleYProperty, twinkleScale);
        };

        ParticleSparkleR.BeginAnimation(UIElement.OpacityProperty, fadeIn);

        var initialScale = new DoubleAnimation(0.4, 1.05, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 }
        };
        ScaleSparkleR.BeginAnimation(ScaleTransform.ScaleXProperty, initialScale);
        ScaleSparkleR.BeginAnimation(ScaleTransform.ScaleYProperty, initialScale);
    }

    private void ShowArcEyes(bool left, bool right)
    {
        var duration = TimeSpan.FromMilliseconds(180);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        // Left Eye
        if (EyeLeft != null && EyeLeftArc != null)
        {
            if (left)
            {
                EyeLeft.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(EyeLeft.Opacity, 0.0, duration));
                var arcAnim = new DoubleAnimation(EyeLeftArc.Opacity, 1.0, duration) { EasingFunction = ease };
                EyeLeftArc.BeginAnimation(UIElement.OpacityProperty, arcAnim);

                var popY = new DoubleAnimation(2.0, 0.0, TimeSpan.FromMilliseconds(220))
                {
                    EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 }
                };
                EyeLeftArcTranslate.BeginAnimation(TranslateTransform.YProperty, popY);
            }
            else
            {
                EyeLeftArc.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(EyeLeftArc.Opacity, 0.0, duration));
                EyeLeft.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(EyeLeft.Opacity, 1.0, duration));
            }
        }

        // Right Eye
        if (EyeRight != null && EyeRightArc != null)
        {
            if (right)
            {
                EyeRight.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(EyeRight.Opacity, 0.0, duration));
                var arcAnim = new DoubleAnimation(EyeRightArc.Opacity, 1.0, duration) { EasingFunction = ease };
                EyeRightArc.BeginAnimation(UIElement.OpacityProperty, arcAnim);

                var popY = new DoubleAnimation(2.0, 0.0, TimeSpan.FromMilliseconds(220))
                {
                    EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 }
                };
                EyeRightArcTranslate.BeginAnimation(TranslateTransform.YProperty, popY);
            }
            else
            {
                EyeRightArc.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(EyeRightArc.Opacity, 0.0, duration));
                EyeRight.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(EyeRight.Opacity, 1.0, duration));
            }
        }
    }

    private void PlayHeartAnimation()
    {
        if (ParticleHeart == null) return;

        // Heart Pop Opacity
        var hOp = new DoubleAnimationUsingKeyFrames();
        hOp.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        hOp.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150))));
        hOp.KeyFrames.Add(new LinearDoubleKeyFrame(0.95, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(550))));
        hOp.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(850))));
        ParticleHeart.BeginAnimation(UIElement.OpacityProperty, hOp);

        // Heart Drift Y & X
        var easeOut = new SineEase { EasingMode = EasingMode.EaseOut };
        var hTy = new DoubleAnimation(-6.0, -18.0, TimeSpan.FromMilliseconds(850)) { EasingFunction = easeOut };
        TransHeart.BeginAnimation(TranslateTransform.YProperty, hTy);

        var hTx = new DoubleAnimation(26.0, 29.0, TimeSpan.FromMilliseconds(850)) { EasingFunction = easeOut };
        TransHeart.BeginAnimation(TranslateTransform.XProperty, hTx);

        // Heart Overshoot Pop Scale
        var hScale = new DoubleAnimationUsingKeyFrames();
        hScale.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        hScale.KeyFrames.Add(new SplineDoubleKeyFrame(1.4, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(250)), new KeySpline(0.2, 0.8, 0.4, 1.0)));
        hScale.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(550))));
        hScale.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(850))));
        ScaleHeart.BeginAnimation(ScaleTransform.ScaleXProperty, hScale);
        ScaleHeart.BeginAnimation(ScaleTransform.ScaleYProperty, hScale);
    }

    private void PlaySweatAnimation()
    {
        if (ParticleSweat == null) return;

        // Reset posisi awal di pelipis kanan atas mata (halus & proporsional)
        TransSweat.X = 22.5;
        TransSweat.Y = -7.5;

        // 1. Pop & Slide Down (Tetes keringat kecil muncul lembut & meluncur ke bawah)
        var swOp = new DoubleAnimation(0.0, 0.95, TimeSpan.FromMilliseconds(150))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        ParticleSweat.BeginAnimation(UIElement.OpacityProperty, swOp);

        var swScale = new DoubleAnimationUsingKeyFrames();
        swScale.KeyFrames.Add(new LinearDoubleKeyFrame(0.4, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        swScale.KeyFrames.Add(new SplineDoubleKeyFrame(1.10, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(160)), new KeySpline(0.2, 0.8, 0.4, 1.0)));
        swScale.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(260))));
        ScaleSweat.BeginAnimation(ScaleTransform.ScaleXProperty, swScale);

        var swScaleY = new DoubleAnimationUsingKeyFrames();
        swScaleY.KeyFrames.Add(new LinearDoubleKeyFrame(0.4, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        swScaleY.KeyFrames.Add(new SplineDoubleKeyFrame(1.12, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(160)), new KeySpline(0.2, 0.8, 0.4, 1.0)));
        swScaleY.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(260))));
        ScaleSweat.BeginAnimation(ScaleTransform.ScaleYProperty, swScaleY);

        var swTy = new DoubleAnimation(-7.5, -4.5, TimeSpan.FromMilliseconds(280))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

        swTy.Completed += (s, e) =>
        {
            if (_currentEyeExpr != EyeExpression.Shocked) return;

            // Liquid Wobble Halus: Tetesan berdenyut cemas lembut selama dalam ekspresi Shocked
            var wobbleY = new DoubleAnimation(1.0, 1.08, TimeSpan.FromMilliseconds(480))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            ScaleSweat.BeginAnimation(ScaleTransform.ScaleYProperty, wobbleY);

            var wobbleX = new DoubleAnimation(1.0, 0.94, TimeSpan.FromMilliseconds(480))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            ScaleSweat.BeginAnimation(ScaleTransform.ScaleXProperty, wobbleX);
        };

        TransSweat.BeginAnimation(TranslateTransform.YProperty, swTy);
    }

    private void StopAllParticles()
    {
        if (ParticleZ1 != null)
        {
            ParticleZ1.BeginAnimation(UIElement.OpacityProperty, null);
            TransZ1.BeginAnimation(TranslateTransform.YProperty, null);
            TransZ1.BeginAnimation(TranslateTransform.XProperty, null);
            ParticleZ1.Opacity = 0;
        }

        if (ParticleZ2 != null)
        {
            ParticleZ2.BeginAnimation(UIElement.OpacityProperty, null);
            TransZ2.BeginAnimation(TranslateTransform.YProperty, null);
            TransZ2.BeginAnimation(TranslateTransform.XProperty, null);
            ParticleZ2.Opacity = 0;
        }

        if (ParticleSparkleR != null)
        {
            ParticleSparkleR.BeginAnimation(UIElement.OpacityProperty, null);
            ScaleSparkleR.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            ScaleSparkleR.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            ParticleSparkleR.Opacity = 0;
        }

        if (ParticleHeart != null)
        {
            ParticleHeart.BeginAnimation(UIElement.OpacityProperty, null);
            TransHeart.BeginAnimation(TranslateTransform.YProperty, null);
            TransHeart.BeginAnimation(TranslateTransform.XProperty, null);
            ScaleHeart.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            ScaleHeart.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            ParticleHeart.Opacity = 0;
        }

        if (ParticleSweat != null)
        {
            ParticleSweat.BeginAnimation(UIElement.OpacityProperty, null);
            TransSweat.BeginAnimation(TranslateTransform.YProperty, null);
            ScaleSweat.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            ScaleSweat.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            ParticleSweat.Opacity = 0;
        }
    }

    private void PlayMicroTremor()
    {
        var tremorAnim = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(380),
            BeginTime = TimeSpan.FromMilliseconds(160)
        };
        tremorAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        tremorAnim.KeyFrames.Add(new LinearDoubleKeyFrame(-1.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(40))));
        tremorAnim.KeyFrames.Add(new LinearDoubleKeyFrame(1.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90))));
        tremorAnim.KeyFrames.Add(new LinearDoubleKeyFrame(-1.2, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(140))));
        tremorAnim.KeyFrames.Add(new LinearDoubleKeyFrame(1.2, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200))));
        tremorAnim.KeyFrames.Add(new LinearDoubleKeyFrame(-0.6, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(260))));
        tremorAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.6, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320))));
        tremorAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(380))));

        tremorAnim.Completed += (s, e) =>
        {
            EyeLeftTranslate.BeginAnimation(TranslateTransform.XProperty, null);
            EyeRightTranslate.BeginAnimation(TranslateTransform.XProperty, null);
            EyeLeftTranslate.X = 0;
            EyeRightTranslate.X = 0;
        };

        EyeLeftTranslate.BeginAnimation(TranslateTransform.XProperty, tremorAnim);
        EyeRightTranslate.BeginAnimation(TranslateTransform.XProperty, tremorAnim);
    }

    #endregion

    #endregion

    private void HookContainerSizeChangedEvents()
    {
        TitleContainer.SizeChanged += (s, e) =>
        {
            if (_currentState == IslandState.State3_Full && _currentTrack != null && e.NewSize.Width > 0 && Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 0.5)
            {
                var displayTitle = !string.IsNullOrWhiteSpace(_currentTrack.CleanTitle) ? _currentTrack.CleanTitle : _currentTrack.Title;
                var displayArtist = !string.IsNullOrWhiteSpace(_currentTrack.CleanArtist) ? _currentTrack.CleanArtist : _currentTrack.Artist;
                UpdateStage3Title(displayTitle, !string.IsNullOrWhiteSpace(_currentTrack.Album) ? $"{displayArtist} - {_currentTrack.Album}" : displayArtist);
            }
        };
    }

    #region Smooth Audio Spectrum Animation

    private void InitSpectrumAnimation()
    {
        _spectrumStoryboard = new Storyboard();
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };

        // Bar 1 (Sky Blue)
        var anim1 = new DoubleAnimation(3.0, 12.0, TimeSpan.FromMilliseconds(420))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = ease
        };
        Storyboard.SetTarget(anim1, WaveBar1);
        Storyboard.SetTargetProperty(anim1, new PropertyPath(FrameworkElement.HeightProperty));
        _spectrumStoryboard.Children.Add(anim1);

        // Bar 2 (Indigo)
        var anim2 = new DoubleAnimation(3.5, 14.5, TimeSpan.FromMilliseconds(320))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = ease,
            BeginTime = TimeSpan.FromMilliseconds(70)
        };
        Storyboard.SetTarget(anim2, WaveBar2);
        Storyboard.SetTargetProperty(anim2, new PropertyPath(FrameworkElement.HeightProperty));
        _spectrumStoryboard.Children.Add(anim2);

        // Bar 3 (Purple)
        var anim3 = new DoubleAnimation(3.0, 13.0, TimeSpan.FromMilliseconds(480))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = ease,
            BeginTime = TimeSpan.FromMilliseconds(150)
        };
        Storyboard.SetTarget(anim3, WaveBar3);
        Storyboard.SetTargetProperty(anim3, new PropertyPath(FrameworkElement.HeightProperty));
        _spectrumStoryboard.Children.Add(anim3);

        // Bar 4 (Pink)
        var anim4 = new DoubleAnimation(3.0, 10.5, TimeSpan.FromMilliseconds(350))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = ease,
            BeginTime = TimeSpan.FromMilliseconds(50)
        };
        Storyboard.SetTarget(anim4, WaveBar4);
        Storyboard.SetTargetProperty(anim4, new PropertyPath(FrameworkElement.HeightProperty));
        _spectrumStoryboard.Children.Add(anim4);
    }

    private void SetSpectrumPlaying(bool isPlaying)
    {
        if (isPlaying)
        {
            _spectrumStoryboard?.Begin(this, true);
            PanelWaveEqualizer.Opacity = 1.0;
        }
        else
        {
            _spectrumStoryboard?.Pause(this);
            var restAnim = new DoubleAnimation(3.0, TimeSpan.FromMilliseconds(220));
            WaveBar1.BeginAnimation(FrameworkElement.HeightProperty, restAnim);
            WaveBar2.BeginAnimation(FrameworkElement.HeightProperty, restAnim);
            WaveBar3.BeginAnimation(FrameworkElement.HeightProperty, restAnim);
            WaveBar4.BeginAnimation(FrameworkElement.HeightProperty, restAnim);
            PanelWaveEqualizer.Opacity = 0.35;
        }
    }

    #endregion

    #region Dynamic Notch & Floating Pill Geometry

    public void UpdateNotchGeometry(double w, double h)
    {
        UpdateIslandGeometry(w, h, _isDocked);
    }

    /// <summary>
    /// Membangun geometri pulau Dynamic Island:
    /// - isDocked = true (Notch Mode): Kuping cekung di kiri & kanan atas menempel di bezel monitor.
    /// - isDocked = false (Floating Pill Mode): Kapsul membulat 4 sudut tertutup (convex pill) mirip iPhone Dynamic Island.
    /// </summary>
    public void UpdateIslandGeometry(double w, double h, bool isDocked)
    {
        if (w <= 0 || h <= 0) return;

        double rTop;
        double rBottom;

        if (h <= 36)
        {
            rTop = 10.0;
            rBottom = 16.0;
        }
        else if (h <= 50)
        {
            rTop = 11.0;
            rBottom = 16.0;
        }
        else
        {
            rTop = 13.0;
            rBottom = 22.0;
        }

        rBottom = Math.Min(rBottom, Math.Min(h - 2, w / 2));
        rTop = Math.Min(rTop, 16.0);

        double totalWidth = w + (2 * rTop);

        PathGeometry fillGeometry;
        PathGeometry strokeGeometry;

        if (isDocked)
        {
            // 1. DOCKED NOTCH FILL (Kuping cekung menempel di bezel atas Y = 0)
            var fillFigure = new PathFigure
            {
                StartPoint = new Point(0, 0),
                IsClosed = true,
                IsFilled = true
            };

            fillFigure.Segments.Add(new ArcSegment(new Point(rTop, rTop), new Size(rTop, rTop), 0, false, SweepDirection.Clockwise, true));
            fillFigure.Segments.Add(new LineSegment(new Point(rTop, h - rBottom), true));
            fillFigure.Segments.Add(new ArcSegment(new Point(rTop + rBottom, h), new Size(rBottom, rBottom), 0, false, SweepDirection.Counterclockwise, true));
            fillFigure.Segments.Add(new LineSegment(new Point(rTop + w - rBottom, h), true));
            fillFigure.Segments.Add(new ArcSegment(new Point(rTop + w, h - rBottom), new Size(rBottom, rBottom), 0, false, SweepDirection.Counterclockwise, true));
            fillFigure.Segments.Add(new LineSegment(new Point(rTop + w, rTop), true));
            fillFigure.Segments.Add(new ArcSegment(new Point(totalWidth, 0), new Size(rTop, rTop), 0, false, SweepDirection.Clockwise, true));
            fillFigure.Segments.Add(new LineSegment(new Point(0, 0), true));

            fillGeometry = new PathGeometry();
            fillGeometry.Figures.Add(fillFigure);
            fillGeometry.Freeze();

            // DOCKED NOTCH STROKE (Terbuka di atas)
            var strokeFigure = new PathFigure
            {
                StartPoint = new Point(0, 0),
                IsClosed = false,
                IsFilled = false
            };

            strokeFigure.Segments.Add(new ArcSegment(new Point(rTop, rTop), new Size(rTop, rTop), 0, false, SweepDirection.Clockwise, true));
            strokeFigure.Segments.Add(new LineSegment(new Point(rTop, h - rBottom), true));
            strokeFigure.Segments.Add(new ArcSegment(new Point(rTop + rBottom, h), new Size(rBottom, rBottom), 0, false, SweepDirection.Counterclockwise, true));
            strokeFigure.Segments.Add(new LineSegment(new Point(rTop + w - rBottom, h), true));
            strokeFigure.Segments.Add(new ArcSegment(new Point(rTop + w, h - rBottom), new Size(rBottom, rBottom), 0, false, SweepDirection.Counterclockwise, true));
            strokeFigure.Segments.Add(new LineSegment(new Point(rTop + w, rTop), true));
            strokeFigure.Segments.Add(new ArcSegment(new Point(totalWidth, 0), new Size(rTop, rTop), 0, false, SweepDirection.Clockwise, true));

            strokeGeometry = new PathGeometry();
            strokeGeometry.Figures.Add(strokeFigure);
            strokeGeometry.Freeze();
        }
        else
        {
            // 2. FLOATING PILL (Kapsul membulat 4 sisi tertutup)
            double rPill = Math.Min(h / 2.0, 22.0);

            var fillFigure = new PathFigure
            {
                StartPoint = new Point(0, rPill),
                IsClosed = true,
                IsFilled = true
            };

            fillFigure.Segments.Add(new ArcSegment(new Point(rPill, 0), new Size(rPill, rPill), 0, false, SweepDirection.Clockwise, true));
            fillFigure.Segments.Add(new LineSegment(new Point(totalWidth - rPill, 0), true));
            fillFigure.Segments.Add(new ArcSegment(new Point(totalWidth, rPill), new Size(rPill, rPill), 0, false, SweepDirection.Clockwise, true));
            fillFigure.Segments.Add(new LineSegment(new Point(totalWidth, h - rPill), true));
            fillFigure.Segments.Add(new ArcSegment(new Point(totalWidth - rPill, h), new Size(rPill, rPill), 0, false, SweepDirection.Clockwise, true));
            fillFigure.Segments.Add(new LineSegment(new Point(rPill, h), true));
            fillFigure.Segments.Add(new ArcSegment(new Point(0, h - rPill), new Size(rPill, rPill), 0, false, SweepDirection.Clockwise, true));
            fillFigure.Segments.Add(new LineSegment(new Point(0, rPill), true));

            fillGeometry = new PathGeometry();
            fillGeometry.Figures.Add(fillFigure);
            fillGeometry.Freeze();

            var strokeFigure = new PathFigure
            {
                StartPoint = new Point(0, rPill),
                IsClosed = true,
                IsFilled = false
            };

            strokeFigure.Segments.Add(new ArcSegment(new Point(rPill, 0), new Size(rPill, rPill), 0, false, SweepDirection.Clockwise, true));
            strokeFigure.Segments.Add(new LineSegment(new Point(totalWidth - rPill, 0), true));
            strokeFigure.Segments.Add(new ArcSegment(new Point(totalWidth, rPill), new Size(rPill, rPill), 0, false, SweepDirection.Clockwise, true));
            strokeFigure.Segments.Add(new LineSegment(new Point(totalWidth, h - rPill), true));
            strokeFigure.Segments.Add(new ArcSegment(new Point(totalWidth - rPill, h), new Size(rPill, rPill), 0, false, SweepDirection.Clockwise, true));
            strokeFigure.Segments.Add(new LineSegment(new Point(rPill, h), true));
            strokeFigure.Segments.Add(new ArcSegment(new Point(0, h - rPill), new Size(rPill, rPill), 0, false, SweepDirection.Clockwise, true));
            strokeFigure.Segments.Add(new LineSegment(new Point(0, rPill), true));

            strokeGeometry = new PathGeometry();
            strokeGeometry.Figures.Add(strokeFigure);
            strokeGeometry.Freeze();
        }

        NotchShadowPath.Data = fillGeometry;
        NotchGlowPath.Data = fillGeometry;
        NotchFillPath.Data = fillGeometry;
        NotchStrokePath.Data = strokeGeometry;

        IslandContainer.Width = totalWidth;
        IslandContainer.Height = h;

        NotchContentGrid.Width = w;
        NotchContentGrid.Height = h;
        NotchContentGrid.Margin = new Thickness(rTop, 0, rTop, 0);
    }

    #endregion

    #region State Transitions & Morphing

    private void TransitionToState(IslandState targetState)
    {
        if (_currentState == targetState) return;

        _currentState = targetState;
        ApplyStateDimensions(targetState, animate: true);

        if (targetState == IslandState.State1_Idle)
        {
            StartIdleCountdown();
            _eyeBlinkTimer.Start();
        }
        else if (targetState == IslandState.State2_Music)
        {
            _eyeBlinkTimer.Stop();
            _eyeResetTimer.Stop();
            StopIdleCountdown();
            StopAllParticles();
            
            if (!string.IsNullOrWhiteSpace(_lastStage1LyricText) && _currentLyrics.Count > 0)
            {
                UpdateStage1Lyric(_lastStage1LyricText);
            }
            else
            {
                UpdateStage1Marquee(_currentSongInfo);
            }
        }
        else if (targetState == IslandState.State3_Full)
        {
            _eyeBlinkTimer.Stop();
            _eyeResetTimer.Stop();
            StopIdleCountdown();
            StopAllParticles();

            if (_currentTrack != null)
            {
                var displayTitle = !string.IsNullOrWhiteSpace(_currentTrack.CleanTitle) ? _currentTrack.CleanTitle : _currentTrack.Title;
                var displayArtist = !string.IsNullOrWhiteSpace(_currentTrack.CleanArtist) ? _currentTrack.CleanArtist : _currentTrack.Artist;
                UpdateStage3Title(displayTitle, !string.IsNullOrWhiteSpace(_currentTrack.Album) ? $"{displayArtist} - {_currentTrack.Album}" : displayArtist);
            }
            _lastActiveLyricText = "";
            _lastActiveLyricIndex = -1;
            Update3LineLyrics();
        }
    }

    private void ApplyStateDimensions(IslandState state, bool animate)
    {
        double targetWidth = 100;
        double targetHeight = 26;

        switch (state)
        {
            case IslandState.State1_Idle:
                targetWidth = 100;
                targetHeight = 26;
                SetGridsVisibility(state1: true, state2: false, state3: false);
                SetHoverGlow(false);
                break;

            case IslandState.State2_Music:
                targetWidth = 320;
                targetHeight = 46;
                SetGridsVisibility(state1: false, state2: true, state3: false);
                SetHoverGlow(false);
                break;

            case IslandState.State3_Full:
                targetWidth = 490;
                targetHeight = 100;
                SetGridsVisibility(state1: false, state2: false, state3: true);
                SetHoverGlow(false);
                break;
        }

        if (animate)
        {
            if (Math.Abs(this.NotchWidth - targetWidth) < 0.5 && Math.Abs(this.NotchHeight - targetHeight) < 0.5)
            {
                return;
            }

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var duration = TimeSpan.FromMilliseconds(260);

            var widthAnim = new DoubleAnimation(this.NotchWidth, targetWidth, duration) { EasingFunction = ease };
            var heightAnim = new DoubleAnimation(this.NotchHeight, targetHeight, duration) { EasingFunction = ease };

            widthAnim.Completed += (s, e) =>
            {
                RefreshCurrentStateMarquees();
            };

            this.BeginAnimation(NotchWidthProperty, widthAnim);
            this.BeginAnimation(NotchHeightProperty, heightAnim);
        }
        else
        {
            this.BeginAnimation(NotchWidthProperty, null);
            this.BeginAnimation(NotchHeightProperty, null);
            this.NotchWidth = targetWidth;
            this.NotchHeight = targetHeight;
            UpdateNotchGeometry(targetWidth, targetHeight);
            RefreshCurrentStateMarquees();
        }
    }

    #region Ambient Glow & Outer Shadow

    private DoubleAnimation? _glowGradientAnim;

    private void StartHoverGlowAnimations()
    {
        _glowGradientAnim ??= new DoubleAnimation
        {
            From = 0.0,
            To = 1.0,
            Duration = TimeSpan.FromSeconds(4.5),
            RepeatBehavior = RepeatBehavior.Forever
        };

        if (GlowFillTransform != null)
        {
            GlowFillTransform.BeginAnimation(TranslateTransform.XProperty, _glowGradientAnim);
        }

        if (GlowStrokeTransform != null)
        {
            GlowStrokeTransform.BeginAnimation(TranslateTransform.XProperty, _glowGradientAnim);
        }
    }

    private void StopHoverGlowAnimations()
    {
        GlowFillTransform?.BeginAnimation(TranslateTransform.XProperty, null);
        GlowStrokeTransform?.BeginAnimation(TranslateTransform.XProperty, null);
    }

    private void SetHoverGlow(bool isHovered)
    {
        if (NotchGlowPath == null || GlowBlur == null) return;

        var duration = TimeSpan.FromMilliseconds(240);
        var ease = new QuadraticEase { EasingMode = isHovered ? EasingMode.EaseOut : EasingMode.EaseIn };

        // Animasi murni pada Opacity secara halus (60fps komposisi GPU tanpa re-rasterizing blur kernel)
        double targetOpacity = isHovered ? 0.85 : 0.38;
        var opacityAnim = new DoubleAnimation(targetOpacity, duration) { EasingFunction = ease };

        NotchGlowPath.BeginAnimation(UIElement.OpacityProperty, opacityAnim);
    }

    #endregion

    private void RefreshCurrentStateMarquees()
    {
        if (_currentState == IslandState.State2_Music)
        {
            if (!string.IsNullOrWhiteSpace(_lastStage1LyricText) && _currentLyrics.Count > 0)
            {
                UpdateStage1Lyric(_lastStage1LyricText);
            }
            else
            {
                UpdateStage1Marquee(_currentSongInfo);
            }
        }
        else if (_currentState == IslandState.State3_Full)
        {
            if (_currentTrack != null)
            {
                var displayTitle = !string.IsNullOrWhiteSpace(_currentTrack.CleanTitle) ? _currentTrack.CleanTitle : _currentTrack.Title;
                var displayArtist = !string.IsNullOrWhiteSpace(_currentTrack.CleanArtist) ? _currentTrack.CleanArtist : _currentTrack.Artist;
                UpdateStage3Title(displayTitle, !string.IsNullOrWhiteSpace(_currentTrack.Album) ? $"{displayArtist} - {_currentTrack.Album}" : displayArtist);
            }
        }
    }

    private void SetGridsVisibility(bool state1, bool state2, bool state3)
    {
        State1Grid.Visibility = state1 ? Visibility.Visible : Visibility.Collapsed;
        State2Grid.Visibility = state2 ? Visibility.Visible : Visibility.Collapsed;
        State3Grid.Visibility = state3 ? Visibility.Visible : Visibility.Collapsed;
    }

    #endregion

    #region Titles & Marquee Handlers

    private void UpdateStage1Marquee(string songInfo)
    {
        _currentSongInfo = songInfo;
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => UpdateStage1Marquee(songInfo));
            return;
        }
        TxtMiniTitle1.Text = songInfo?.Trim() ?? "";
    }

    private void UpdateStage2Title(string title, string artist)
    {
        // State 2 sekarang menampilkan lirik aktif & visualizer gelombang audio
    }

    private void UpdateStage3Title(string title, string artist)
    {
        SetupFullScrollMarquee(TxtFullTitle, TitleTransform, TitleFadeLeft, TitleFadeRight, TitleContainer, title);
        SetupFullScrollMarquee(TxtFullArtist, ArtistTransform, ArtistFadeLeft, ArtistFadeRight, ArtistContainer, artist);
    }

    #endregion

    #region Mouse Interactions & Liquid Drag Physics

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    private Point GetScreenCursorDip()
    {
        if (GetCursorPos(out var pt))
        {
            var source = PresentationSource.FromVisual(this);
            double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;
            return new Point(pt.X / dpiX, pt.Y / dpiY);
        }
        return new Point(0, 0);
    }

    private Point _dragStartScreenPos;
    private double _dragStartWindowLeft;
    private double _dragStartWindowTop;
    private bool _isPotentialDrag = false;
    private bool _isDragging = false;
    private bool _isDocked = true;
    private double _dragVelocityY = 0.0;
    private DateTime _lastDragMoveTime;
    private Point _lastDragMovePos;
    private const double TopOffset = 25.0; // Margin kompensasi glow di atas pulau

    private void IslandContainer_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Abaikan drag jika user mengeklik tombol interaktif (Play, Prev, Next, Fold) atau Slider
        if (e.OriginalSource is DependencyObject dep)
        {
            var btn = FindVisualParent<Button>(dep);
            var slider = FindVisualParent<Slider>(dep);
            var thumb = FindVisualParent<System.Windows.Controls.Primitives.Thumb>(dep);
            if (btn != null || slider != null || thumb != null)
            {
                return;
            }
        }

        // Hentikan dan lepaskan semua animasi pada posisi jendela agar tidak terkunci (bebas digeser berulang kali)
        this.BeginAnimation(Window.TopProperty, null);
        this.BeginAnimation(Window.LeftProperty, null);

        _isPotentialDrag = true;
        _isDragging = false;
        _dragVelocityY = 0.0;
        _dragStartScreenPos = GetScreenCursorDip();
        _lastDragMovePos = _dragStartScreenPos;
        _lastDragMoveTime = DateTime.UtcNow;
        _dragStartWindowLeft = this.Left;
        _dragStartWindowTop = this.Top;
    }

    private void IslandContainer_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isPotentialDrag || e.LeftButton != MouseButtonState.Pressed) return;

        var currentScreenPos = GetScreenCursorDip();
        double deltaX = currentScreenPos.X - _dragStartScreenPos.X;
        double deltaY = currentScreenPos.Y - _dragStartScreenPos.Y;
        double distance = Math.Sqrt(deltaX * deltaX + deltaY * deltaY);

        // Ukur kecepatan sentakan vertikal (drag velocity)
        var now = DateTime.UtcNow;
        double elapsedSec = (now - _lastDragMoveTime).TotalSeconds;
        if (elapsedSec > 0.002)
        {
            double instantVy = Math.Max(0, (currentScreenPos.Y - _lastDragMovePos.Y) / elapsedSec);
            _dragVelocityY = (_dragVelocityY * 0.3) + (instantVy * 0.7);
            _lastDragMoveTime = now;
            _lastDragMovePos = currentScreenPos;
        }

        if (!_isDragging && distance > 3.5)
        {
            _isDragging = true;
            IslandContainer.CaptureMouse();

            if (_currentState == IslandState.State1_Idle)
            {
                StopIdleCountdown();
                SetEyeExpression(EyeExpression.Shocked, force: true);
            }

            // Lepaskan animasi pada properti Window agar tidak menghalangi pergerakan
            this.BeginAnimation(Window.TopProperty, null);
            this.BeginAnimation(Window.LeftProperty, null);
        }

        if (_isDragging)
        {
            if (_isDocked)
            {
                // Sedang menempel di bezel atas
                if (deltaY > 0)
                {
                    bool isLargeStage = this.NotchHeight > 60.0;
                    double detachThreshold = isLargeStage ? 36.0 : 32.0;

                    if (deltaY < detachThreshold)
                    {
                        // FASE 1: TEGANGAN CAIRAN ELASTIS (Liquid Stretch)
                        // Peregangan jeli elastis menempel di bezel:
                        // - Stage 1 (H=46): regang ~16% (+7.4px), lebar menyempit ~5%
                        // - Stage 3 (H=100): regang ~14% (+14px), lebar menyempit ~4%
                        double tensionProgress = Math.Min(deltaY / detachThreshold, 1.0);
                        double maxStretchY = isLargeStage ? 0.14 : 0.16;
                        double maxCompressX = isLargeStage ? 0.04 : 0.05;

                        double stretchY = 1.0 + (tensionProgress * maxStretchY);
                        double compressX = 1.0 - (tensionProgress * maxCompressX);

                        IslandScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                        IslandScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                        IslandScale.ScaleY = stretchY;
                        IslandScale.ScaleX = compressX;

                        // Geser horizontal sepanjang bezel, Y tetap menempel di bezel
                        this.Left = _dragStartWindowLeft + deltaX;
                        this.Top = -TopOffset;
                        IslandTranslate.Y = 0.0;
                    }
                    else
                    {
                        // FASE 2: DETACH SNAP! (Terputus dari bezel & Melayang bebas)
                        _isDocked = false;
                        UpdateIslandGeometry(this.NotchWidth, this.NotchHeight, isDocked: false);

                        this.Left = _dragStartWindowLeft + deltaX;
                        this.Top = _dragStartWindowTop + deltaY;

                        bool isFastPull = _dragVelocityY > 260.0 || deltaY > 48.0;

                        // Durasi meluncur harmonis dengan animasi jelly wobble:
                        // 220ms - 260ms memberikan transisi pelepasan yang sangat mulus tanpa lonjakan mendadak
                        int glideDurationMs = isFastPull ? 260 : 220;
                        double glideOffset = -deltaY;
                        var glideAnim = new DoubleAnimation(glideOffset, 0.0, TimeSpan.FromMilliseconds(glideDurationMs))
                        {
                            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                        };
                        glideAnim.Completed += (s, args) =>
                        {
                            IslandTranslate.BeginAnimation(TranslateTransform.YProperty, null);
                            IslandTranslate.Y = 0.0;
                        };
                        IslandTranslate.BeginAnimation(TranslateTransform.YProperty, glideAnim);

                        PlayKineticJellyWobble(isFastPull);
                    }
                }
                else
                {
                    // Geser horizontal menempel di bezel
                    IslandScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                    IslandScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                    IslandScale.ScaleY = 1.0;
                    IslandScale.ScaleX = 1.0;

                    this.Left = _dragStartWindowLeft + deltaX;
                    this.Top = -TopOffset;
                    IslandTranslate.Y = 0.0;
                }
            }
            else
            {
                // Mode melayang: bebas digeser ke mana pun di layar
                this.Left = _dragStartWindowLeft + deltaX;
                this.Top = _dragStartWindowTop + deltaY;

                // Cek aura magnetik jika mendekati tepi atas layar
                double islandScreenY = this.Top + TopOffset;
                if (islandScreenY < 38.0)
                {
                    SetHoverGlow(true);
                }
                else if (!IslandContainer.IsMouseOver)
                {
                    SetHoverGlow(false);
                }
            }
        }
    }

    private void IslandContainer_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _isPotentialDrag = false;

        if (_isDragging)
        {
            _isDragging = false;
            IslandContainer.ReleaseMouseCapture();
            e.Handled = true; // Mencegah klik membuka State 3 saat melepaskan drag

            if (_currentState == IslandState.State1_Idle)
            {
                if (IslandContainer.IsMouseOver)
                    SetEyeExpression(EyeExpression.Happy);
                else
                    StartIdleCountdown();
            }

            double islandScreenY = this.Top + TopOffset;
            if (islandScreenY < 38.0)
            {
                // ==========================================
                // MAGNETIC RE-DOCK SNAP TO TOP BEZEL!
                // ==========================================
                _isDocked = true;

                IslandTranslate.BeginAnimation(TranslateTransform.YProperty, null);
                IslandTranslate.Y = 0.0;

                this.BeginAnimation(Window.TopProperty, null);
                var dockAnim = new DoubleAnimation(-TopOffset, TimeSpan.FromMilliseconds(220))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                dockAnim.Completed += (s, args) =>
                {
                    // KRUSIAL: Lepaskan animation clock agar Window.Top tidak terkunci untuk drag berikutnya!
                    this.BeginAnimation(Window.TopProperty, null);
                    this.Top = -TopOffset;
                };
                this.BeginAnimation(Window.TopProperty, dockAnim);

                UpdateIslandGeometry(this.NotchWidth, this.NotchHeight, isDocked: true);
                PlayDockTouchdownBounce();
                SavePositionSettings();
            }
            else
            {
                // Tetap melayang di posisi baru
                _isDocked = false;
                this.BeginAnimation(Window.TopProperty, null);
                this.BeginAnimation(Window.LeftProperty, null);
                UpdateIslandGeometry(this.NotchWidth, this.NotchHeight, isDocked: false);
                SavePositionSettings();
            }
            return;
        }
    }

    /// <summary>
    /// Animasi Fisika Karet Cair (Apple Liquid Jelly Wobble) saat terputus dari bezel:
    /// - High Energy (isHighEnergy = true): Sentakan cepat memicu peregangan kinetik tinggi dan osilasi membal jeli organik.
    /// - Low Energy (isHighEnergy = false): Tarikan perlahan memicu pantulan jeli pegas elastis yang membal memuaskan (Stage 1 & Stage 3).
    /// </summary>
    private void PlayKineticJellyWobble(bool isHighEnergy)
    {
        bool isLargeStage = this.NotchHeight > 60.0;
        int durationMs = isHighEnergy ? (isLargeStage ? 440 : 460) : (isLargeStage ? 340 : 360);

        var bounceAnimY = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(durationMs) };
        var bounceAnimX = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(durationMs) };

        double defaultStartY = isLargeStage ? 1.14 : 1.16;
        double defaultStartX = isLargeStage ? 0.96 : 0.95;
        double startScaleY = IslandScale.ScaleY > 1.0 ? IslandScale.ScaleY : defaultStartY;
        double startScaleX = IslandScale.ScaleX < 1.0 ? IslandScale.ScaleX : defaultStartX;

        if (isHighEnergy)
        {
            // Sentakan Cepat (High Energy Jelly Wobble) - Membal kinetik penuh
            double peakY = isLargeStage ? 1.16 : 1.18;
            double troughY = isLargeStage ? 0.91 : 0.90;
            double reboundY = isLargeStage ? 1.05 : 1.05;

            bounceAnimY.KeyFrames.Add(new EasingDoubleKeyFrame(startScaleY, KeyTime.FromPercent(0.0)));
            bounceAnimY.KeyFrames.Add(new EasingDoubleKeyFrame(peakY, KeyTime.FromPercent(0.15), new CubicEase { EasingMode = EasingMode.EaseOut }));
            bounceAnimY.KeyFrames.Add(new EasingDoubleKeyFrame(troughY, KeyTime.FromPercent(0.40), new CubicEase { EasingMode = EasingMode.EaseInOut }));
            bounceAnimY.KeyFrames.Add(new EasingDoubleKeyFrame(reboundY, KeyTime.FromPercent(0.65), new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
            bounceAnimY.KeyFrames.Add(new EasingDoubleKeyFrame(0.99, KeyTime.FromPercent(0.85), new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
            bounceAnimY.KeyFrames.Add(new EasingDoubleKeyFrame(1.00, KeyTime.FromPercent(1.00), new QuadraticEase { EasingMode = EasingMode.EaseOut }));

            double troughX = isLargeStage ? 0.93 : 0.92;
            double peakX = isLargeStage ? 1.06 : 1.07;
            double reboundX = isLargeStage ? 0.98 : 0.98;

            bounceAnimX.KeyFrames.Add(new EasingDoubleKeyFrame(startScaleX, KeyTime.FromPercent(0.0)));
            bounceAnimX.KeyFrames.Add(new EasingDoubleKeyFrame(troughX, KeyTime.FromPercent(0.15), new CubicEase { EasingMode = EasingMode.EaseOut }));
            bounceAnimX.KeyFrames.Add(new EasingDoubleKeyFrame(peakX, KeyTime.FromPercent(0.40), new CubicEase { EasingMode = EasingMode.EaseInOut }));
            bounceAnimX.KeyFrames.Add(new EasingDoubleKeyFrame(reboundX, KeyTime.FromPercent(0.65), new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
            bounceAnimX.KeyFrames.Add(new EasingDoubleKeyFrame(1.01, KeyTime.FromPercent(0.85), new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
            bounceAnimX.KeyFrames.Add(new EasingDoubleKeyFrame(1.00, KeyTime.FromPercent(1.00), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        }
        else
        {
            // Tarikan Perlahan (Soft Spring Jelly Bounce) - Membal elastis organik yang halus di kedua stage!
            double troughY = isLargeStage ? 0.93 : 0.92;
            double reboundY = isLargeStage ? 1.04 : 1.05;

            bounceAnimY.KeyFrames.Add(new EasingDoubleKeyFrame(startScaleY, KeyTime.FromPercent(0.0)));
            bounceAnimY.KeyFrames.Add(new EasingDoubleKeyFrame(troughY, KeyTime.FromPercent(0.35), new CubicEase { EasingMode = EasingMode.EaseInOut }));
            bounceAnimY.KeyFrames.Add(new EasingDoubleKeyFrame(reboundY, KeyTime.FromPercent(0.65), new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
            bounceAnimY.KeyFrames.Add(new EasingDoubleKeyFrame(0.99, KeyTime.FromPercent(0.85), new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
            bounceAnimY.KeyFrames.Add(new EasingDoubleKeyFrame(1.00, KeyTime.FromPercent(1.00), new QuadraticEase { EasingMode = EasingMode.EaseOut }));

            double peakX = isLargeStage ? 1.04 : 1.05;
            double reboundX = isLargeStage ? 0.98 : 0.97;

            bounceAnimX.KeyFrames.Add(new EasingDoubleKeyFrame(startScaleX, KeyTime.FromPercent(0.0)));
            bounceAnimX.KeyFrames.Add(new EasingDoubleKeyFrame(peakX, KeyTime.FromPercent(0.35), new CubicEase { EasingMode = EasingMode.EaseInOut }));
            bounceAnimX.KeyFrames.Add(new EasingDoubleKeyFrame(reboundX, KeyTime.FromPercent(0.65), new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
            bounceAnimX.KeyFrames.Add(new EasingDoubleKeyFrame(1.01, KeyTime.FromPercent(0.85), new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
            bounceAnimX.KeyFrames.Add(new EasingDoubleKeyFrame(1.00, KeyTime.FromPercent(1.00), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        }

        bounceAnimY.Completed += (s, e) =>
        {
            IslandScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            IslandScale.ScaleY = 1.0;
        };

        bounceAnimX.Completed += (s, e) =>
        {
            IslandScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            IslandScale.ScaleX = 1.0;
        };

        IslandScale.BeginAnimation(ScaleTransform.ScaleYProperty, bounceAnimY);
        IslandScale.BeginAnimation(ScaleTransform.ScaleXProperty, bounceAnimX);
    }

    /// <summary>
    /// Animasi mendarat (touchdown settle) saat Dynamic Island menempel kembali ke bezel atas monitor.
    /// </summary>
    private void PlayDockTouchdownBounce()
    {
        bool isLargeStage = this.NotchHeight > 60.0;
        var bounceAnimY = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(360)
        };
        var bounceAnimX = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(360)
        };

        double peakY = isLargeStage ? 1.06 : 1.08;
        double troughY = isLargeStage ? 0.97 : 0.96;

        bounceAnimY.KeyFrames.Add(new EasingDoubleKeyFrame(peakY, KeyTime.FromPercent(0.20), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        bounceAnimY.KeyFrames.Add(new EasingDoubleKeyFrame(troughY, KeyTime.FromPercent(0.55), new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
        bounceAnimY.KeyFrames.Add(new EasingDoubleKeyFrame(1.00, KeyTime.FromPercent(1.00), new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 1, Springiness = 4 }));

        double troughX = isLargeStage ? 0.97 : 0.96;
        double peakX = isLargeStage ? 1.02 : 1.03;

        bounceAnimX.KeyFrames.Add(new EasingDoubleKeyFrame(troughX, KeyTime.FromPercent(0.20), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        bounceAnimX.KeyFrames.Add(new EasingDoubleKeyFrame(peakX, KeyTime.FromPercent(0.55), new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
        bounceAnimX.KeyFrames.Add(new EasingDoubleKeyFrame(1.00, KeyTime.FromPercent(1.00), new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 1, Springiness = 4 }));

        bounceAnimY.Completed += (s, e) =>
        {
            IslandScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            IslandScale.ScaleY = 1.0;
        };

        bounceAnimX.Completed += (s, e) =>
        {
            IslandScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            IslandScale.ScaleX = 1.0;
        };

        IslandScale.BeginAnimation(ScaleTransform.ScaleYProperty, bounceAnimY);
        IslandScale.BeginAnimation(ScaleTransform.ScaleXProperty, bounceAnimX);
    }

    private static T? FindVisualParent<T>(DependencyObject? child) where T : DependencyObject
    {
        while (child != null)
        {
            if (child is T typed) return typed;
            child = VisualTreeHelper.GetParent(child);
        }
        return null;
    }

    private void SavePositionSettings()
    {
        try
        {
            var configPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "island_settings.json");
            var config = new
            {
                IsDocked = _isDocked,
                Left = this.Left,
                Top = this.Top
            };
            var json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(configPath, json);
        }
        catch { }
    }

    private void LoadPositionSettings()
    {
        try
        {
            var configPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "island_settings.json");
            if (File.Exists(configPath))
            {
                var json = File.ReadAllText(configPath);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.TryGetProperty("IsDocked", out var isDockedProp))
                {
                    _isDocked = isDockedProp.GetBoolean();
                }

                if (root.TryGetProperty("Left", out var leftProp) && root.TryGetProperty("Top", out var topProp))
                {
                    double savedLeft = leftProp.GetDouble();
                    double savedTop = topProp.GetDouble();

                    if (savedLeft >= -this.Width / 2 && savedLeft <= SystemParameters.VirtualScreenWidth - 100)
                    {
                        this.Left = savedLeft;
                    }
                    else
                    {
                        this.Left = (SystemParameters.PrimaryScreenWidth - this.Width) / 2.0;
                    }

                    if (_isDocked)
                    {
                        this.Top = -TopOffset;
                    }
                    else if (savedTop >= -TopOffset && savedTop <= SystemParameters.VirtualScreenHeight - 100)
                    {
                        this.Top = savedTop;
                    }
                    else
                    {
                        this.Top = -TopOffset;
                        _isDocked = true;
                    }
                    return;
                }
            }
        }
        catch { }

        this.Left = (SystemParameters.PrimaryScreenWidth - this.Width) / 2.0;
        this.Top = -TopOffset;
        _isDocked = true;
    }

    private void IslandContainer_MouseEnter(object sender, MouseEventArgs e)
    {
        _hoverDebounceTimer.Stop();

        // Hanya nyalakan pendaran glow saat hover tanpa memicu animasi ukuran yang bergetar
        if (!_isDragging)
        {
            SetHoverGlow(true);
            if (_currentState == IslandState.State1_Idle)
            {
                StopIdleCountdown();
                SetEyeExpression(EyeExpression.Happy);
            }
        }
    }

    private void IslandContainer_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_isDragging) return;

        _hoverDebounceTimer.Stop();
        _hoverDebounceTimer.Start();

        if (_currentState == IslandState.State1_Idle)
        {
            StartIdleCountdown();
        }
    }

    private void IslandContainer_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        // Jangan buka State 3 jika aksi adalah drag
        if (_isDragging) return;

        // Jika sedang di State 2, klik membuka ke State 3 (Full Karaoke Dashboard)
        if (_currentState == IslandState.State2_Music)
        {
            TransitionToState(IslandState.State3_Full);
        }
        else if (_currentState == IslandState.State1_Idle)
        {
            StopIdleCountdown();
            // Interaksi klik pada 2 bar mata saat idle: kedip genit (wink)!
            SetEyeExpression(EyeExpression.Wink, force: true);
            _eyeResetTimer.Stop();
            _eyeResetTimer.Start();
        }
    }

    private void IslandContainer_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_currentState == IslandState.State1_Idle && !_isDragging)
        {
            StopIdleCountdown();
            // Interaksi klik kanan pada State 1: kaget panik (shocked + sweatdrop)!
            SetEyeExpression(EyeExpression.Shocked, force: true);
            _eyeResetTimer.Stop();
            _eyeResetTimer.Start();
            e.Handled = true;
        }
    }

    /// <summary>
    /// Tombol klik ulang icon / cover art / icon 💬 untuk melipat kembali:
    /// Ke State 2 jika lagu sedang berputar, atau ke State 1 jika sedang idle
    /// </summary>
    private void BtnFoldToState1_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_isPlaying && _currentTrack != null)
        {
            TransitionToState(IslandState.State2_Music);
        }
        else
        {
            TransitionToState(IslandState.State1_Idle);
        }
    }

    #endregion

    #region Media Player Controls

    private async void BtnPlayPause_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        await _mediaListener.TogglePlayPauseAsync();
    }

    private async void BtnPrev_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        await _mediaListener.SkipPreviousAsync();
    }

    private async void BtnNext_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        await _mediaListener.SkipNextAsync();
    }

    private void SliderProgress_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        _isDraggingSlider = true;
    }

    private async void SliderProgress_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        _isDraggingSlider = false;
        var seekSeconds = SliderProgress.Value;
        await _mediaListener.SeekToAsync(TimeSpan.FromSeconds(seekSeconds));
    }

    private void SliderProgress_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isDraggingSlider)
        {
            var pos = TimeSpan.FromSeconds(SliderProgress.Value);
            TxtElapsed.Text = FormatTime(pos);
            if (_currentDuration > pos)
            {
                TxtRemaining.Text = $"-{FormatTime(_currentDuration - pos)}";
            }
        }
    }

    private void BtnSyncMinus_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _mediaListener.AdjustOffset(TimeSpan.FromSeconds(-3));
        if (_currentPosition > TimeSpan.FromSeconds(3))
            _currentPosition -= TimeSpan.FromSeconds(3);
        else
            _currentPosition = TimeSpan.Zero;

        SliderProgress.Value = Math.Min(_currentPosition.TotalSeconds, SliderProgress.Maximum);
        TxtElapsed.Text = FormatTime(_currentPosition);
        Update3LineLyrics();
    }

    private void BtnSyncPlus_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _mediaListener.AdjustOffset(TimeSpan.FromSeconds(3));
        _currentPosition += TimeSpan.FromSeconds(3);

        SliderProgress.Value = Math.Min(_currentPosition.TotalSeconds, SliderProgress.Maximum);
        TxtElapsed.Text = FormatTime(_currentPosition);
        Update3LineLyrics();
    }

    private async void TxtLyricPrev_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_lastActiveLyricIndex > 0 && _lastActiveLyricIndex - 1 < _currentLyrics.Count)
        {
            var targetTime = _currentLyrics[_lastActiveLyricIndex - 1].Timestamp;
            await _mediaListener.SeekToAsync(targetTime);
            _currentPosition = targetTime;
            SliderProgress.Value = Math.Min(_currentPosition.TotalSeconds, SliderProgress.Maximum);
            TxtElapsed.Text = FormatTime(_currentPosition);
            Update3LineLyrics();
        }
    }

    private async void TxtLyricActive_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_lastActiveLyricIndex >= 0 && _lastActiveLyricIndex < _currentLyrics.Count)
        {
            var targetTime = _currentLyrics[_lastActiveLyricIndex].Timestamp;
            await _mediaListener.SeekToAsync(targetTime);
            _currentPosition = targetTime;
            SliderProgress.Value = Math.Min(_currentPosition.TotalSeconds, SliderProgress.Maximum);
            TxtElapsed.Text = FormatTime(_currentPosition);
            Update3LineLyrics();
        }
    }

    private async void TxtLyricNext_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_lastActiveLyricIndex + 1 < _currentLyrics.Count)
        {
            var targetTime = _currentLyrics[_lastActiveLyricIndex + 1].Timestamp;
            await _mediaListener.SeekToAsync(targetTime);
            _currentPosition = targetTime;
            SliderProgress.Value = Math.Min(_currentPosition.TotalSeconds, SliderProgress.Maximum);
            TxtElapsed.Text = FormatTime(_currentPosition);
            Update3LineLyrics();
        }
    }

    #endregion

    #region Media Events & Lyric Fetching

    private void MediaListener_TrackChanged(MediaTrackInfo track)
    {
        Dispatcher.Invoke(() =>
        {
            _currentTrack = track;
            _isPlaying = track.IsPlaying;
            UpdateTrackDisplay(track);
            FetchLyricsForTrack(track);

            if (_isPlaying && _currentState == IslandState.State1_Idle)
            {
                TransitionToState(IslandState.State2_Music);
            }
            else if (!_isPlaying && _currentState == IslandState.State2_Music)
            {
                TransitionToState(IslandState.State1_Idle);
            }
        });
    }

    private void MediaListener_PlaybackStateChanged(bool isPlaying)
    {
        Dispatcher.Invoke(() =>
        {
            _isPlaying = isPlaying;
            UpdatePlayPauseIcon(isPlaying);
            SetSpectrumPlaying(isPlaying);

            if (isPlaying)
            {
                if (_currentState == IslandState.State1_Idle)
                {
                    TransitionToState(IslandState.State2_Music);
                }
            }
            else
            {
                if (_currentState == IslandState.State2_Music)
                {
                    TransitionToState(IslandState.State1_Idle);
                }
            }
        });
    }

    private void UpdatePlayPauseIcon(bool isPlaying)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => UpdatePlayPauseIcon(isPlaying));
            return;
        }

        if (IconPlay != null && IconPause != null)
        {
            IconPlay.Visibility = isPlaying ? Visibility.Collapsed : Visibility.Visible;
            IconPause.Visibility = isPlaying ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void MediaListener_PositionChanged(TimeSpan pos)
    {
        _currentPosition = pos;
    }

    private void UpdateTrackDisplay(MediaTrackInfo track)
    {
        _lastStage1LyricText = "";
        _lastActiveLyricText = "";

        // Judul & Artis
        var displayTitle = !string.IsNullOrWhiteSpace(track.CleanTitle) ? track.CleanTitle : track.Title;
        var displayArtist = !string.IsNullOrWhiteSpace(track.CleanArtist) ? track.CleanArtist : track.Artist;

        // Stage 1 menampilkan format standar audio: "Artis - Judul Lagu"
        string songInfo;
        if (!string.IsNullOrWhiteSpace(displayArtist) && !string.IsNullOrWhiteSpace(displayTitle))
        {
            if (displayTitle.IndexOf(displayArtist, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                songInfo = displayTitle;
            }
            else
            {
                songInfo = $"{displayArtist} - {displayTitle}";
            }
        }
        else
        {
            songInfo = !string.IsNullOrWhiteSpace(displayTitle) ? displayTitle : (!string.IsNullOrWhiteSpace(displayArtist) ? displayArtist : "Menunggu musik...");
        }

        // State 1 Compact (Hanya info lagu saja dengan smooth full-scroll & fade statis)
        UpdateStage1Marquee(songInfo);

        // State 2 Hover (Auto full-scroll jika judul lagu panjang)
        UpdateStage2Title(displayTitle, displayArtist);

        // State 3 Full (Auto full-scroll jika judul atau artis panjang)
        UpdateStage3Title(displayTitle, !string.IsNullOrWhiteSpace(track.Album) ? $"{displayArtist} - {track.Album}" : displayArtist);

        UpdatePlayPauseIcon(track.IsPlaying);
        SetSpectrumPlaying(track.IsPlaying);

        // Durasi
        if (track.Duration > TimeSpan.Zero)
        {
            _currentDuration = track.Duration;
            SliderProgress.Maximum = _currentDuration.TotalSeconds;
        }

        // Tampilkan cover thumbnail jika ada dan BUKAN ikon aplikasi (seperti logo Chrome)
        bool hasValidEmbeddedCover = track.ThumbnailBytes != null && 
                                     track.ThumbnailBytes.Length > 0 && 
                                     !SystemMediaListener.IsLikelyAppIcon(track.ThumbnailBytes, track.SourceApp);

        if (hasValidEmbeddedCover)
        {
            SetCoverImage(track.ThumbnailBytes!);
        }
        else
        {
            ResetCoverImage();
        }

        // SELALU ambil cover art asli beresolusi tinggi secara online (iTunes / Deezer),
        // sehingga jika lagu diputar di Chrome/browser, gambar cover asli lagu selalu diperbarui dan tidak digantikan ikon Chrome!
        var trackKey = $"{track.CleanTitle}:{track.CleanArtist}";
        _ = LoadOnlineCoverArtAsync(track.CleanTitle, track.CleanArtist, trackKey, fallbackBytes: hasValidEmbeddedCover ? null : track.ThumbnailBytes);
    }

    private CancellationTokenSource? _coverArtCts;

    private async Task LoadOnlineCoverArtAsync(string title, string artist, string expectedTrackKey, byte[]? fallbackBytes = null)
    {
        _coverArtCts?.Cancel();
        _coverArtCts = new CancellationTokenSource();
        var token = _coverArtCts.Token;

        try
        {
            var bytes = await CoverArtService.GetCoverArtAsync(title, artist, token);
            if (token.IsCancellationRequested) return;

            if (bytes != null && bytes.Length > 0)
            {
                Dispatcher.Invoke(() =>
                {
                    if (_currentTrack != null && $"{_currentTrack.CleanTitle}:{_currentTrack.CleanArtist}" == expectedTrackKey)
                    {
                        SetCoverImage(bytes);
                    }
                });
            }
            else if (fallbackBytes != null && fallbackBytes.Length > 0 && !SystemMediaListener.IsLikelyAppIcon(fallbackBytes, _currentTrack?.SourceApp ?? string.Empty))
            {
                Dispatcher.Invoke(() =>
                {
                    if (_currentTrack != null && $"{_currentTrack.CleanTitle}:{_currentTrack.CleanArtist}" == expectedTrackKey)
                    {
                        SetCoverImage(fallbackBytes);
                    }
                });
            }
        }
        catch { }
    }

    private void ResetCoverImage()
    {
        ImgFullThumb.Source = null;
    }

    private void SetCoverImage(byte[] imageBytes)
    {
        try
        {
            var bitmap = new BitmapImage();
            using var ms = new MemoryStream(imageBytes);
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = ms;
            bitmap.EndInit();
            bitmap.Freeze();

            ImgFullThumb.Source = bitmap;
        }
        catch { }
    }

    private async void FetchLyricsForTrack(MediaTrackInfo track)
    {
        _lyricCts?.Cancel();
        _lyricCts = new CancellationTokenSource();
        var token = _lyricCts.Token;

        _currentLyrics.Clear();
        _lastActiveLyricIndex = -1;
        _lastActiveLyricText = "";
        TxtLyricPrev.Text = "";
        TxtLyricActive.Text = "Mencari lirik lagu...";
        TxtLyricNext.Text = "";
        ResetLyricGlide();

        double? targetDurationSec = null;
        if (track.Duration > TimeSpan.Zero)
        {
            targetDurationSec = track.Duration.TotalSeconds;
        }
        else if (_currentDuration > TimeSpan.Zero)
        {
            targetDurationSec = _currentDuration.TotalSeconds;
        }

        try
        {
            var cleanTitle = !string.IsNullOrWhiteSpace(track.CleanTitle) ? track.CleanTitle : track.Title;
            var cleanArtist = !string.IsNullOrWhiteSpace(track.CleanArtist) ? track.CleanArtist : track.Artist;

            // Search engine cerdas dua arah & kebal dari error 503
            var bestTrack = await _lyricService.SearchLyricsSmartAsync(
                cleanTitle, 
                cleanArtist, 
                track.AltTitle, 
                track.AltArtist, 
                track.Album, 
                targetDurationSec, 
                token);

            if (token.IsCancellationRequested) return;

            if (bestTrack != null)
            {
                if (bestTrack.Duration.HasValue && bestTrack.Duration.Value > 0 && _currentDuration <= TimeSpan.Zero)
                {
                    _currentDuration = TimeSpan.FromSeconds(bestTrack.Duration.Value);
                    SliderProgress.Maximum = _currentDuration.TotalSeconds;
                }

                if (!string.IsNullOrWhiteSpace(bestTrack.SyncedLyrics))
                {
                    _currentLyrics = LyricLine.ParseLrc(bestTrack.SyncedLyrics);
                    Update3LineLyrics();
                }
                else if (!string.IsNullOrWhiteSpace(bestTrack.PlainLyrics))
                {
                    // Lirik teks biasa (tanpa timestamp)
                    var plainLines = bestTrack.PlainLyrics.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                    _currentLyrics = plainLines.Select(line => new LyricLine { Text = line }).ToList();
                }
            }

            if (_currentLyrics.Count == 0)
            {
                _lastActiveLyricIndex = -1;
                _lastActiveLyricText = "";
                TxtLyricPrev.Text = "";
                TxtLyricActive.Text = "Lirik tidak ditemukan";
                TxtLyricNext.Text = "";
                ResetLyricGlide();
            }
        }
        catch (OperationCanceledException) { }
        catch
        {
            _lastActiveLyricIndex = -1;
            _lastActiveLyricText = "";
            TxtLyricPrev.Text = "";
            TxtLyricActive.Text = "Gagal memuat lirik";
            TxtLyricNext.Text = "";
            ResetLyricGlide();
        }
    }

    #endregion

    #region Timer Sync & 3-Line Karaoke Update

    private void SyncTimer_Tick(object? sender, EventArgs e)
    {
        var pos = _mediaListener.GetCurrentPosition();
        if (pos.HasValue)
        {
            _currentPosition = pos.Value;
        }

        var dur = _mediaListener.GetDuration();
        if (dur.HasValue && dur.Value > TimeSpan.Zero)
        {
            _currentDuration = dur.Value;
            SliderProgress.Maximum = _currentDuration.TotalSeconds;
        }

        // Update Slider & Labels jika user tidak sedang menggeser
        if (!_isDraggingSlider)
        {
            SliderProgress.Value = Math.Min(_currentPosition.TotalSeconds, SliderProgress.Maximum);
            TxtElapsed.Text = FormatTime(_currentPosition);

            if (_currentDuration > TimeSpan.Zero)
            {
                var remaining = _currentDuration > _currentPosition ? _currentDuration - _currentPosition : TimeSpan.Zero;
                TxtRemaining.Text = $"-{FormatTime(remaining)}";
            }
            else
            {
                TxtRemaining.Text = "-00:00";
            }
        }

        // Update 3-Baris Lirik Sinkronisasi (Hanya untuk State 3, State 1 tetap menampilkan info lagu)
        Update3LineLyrics();
    }

    private string _lastStage1LyricText = "";
    private string _lastActiveLyricText = "";
    private int _lastActiveLyricIndex = -1;

    private static readonly LinearGradientBrush HorizontalFadeMask = CreateHorizontalFadeMask();

    private static LinearGradientBrush CreateHorizontalFadeMask()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0.5),
            EndPoint = new Point(1, 0.5)
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), 0.06));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), 0.94));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0));
        brush.Freeze();
        return brush;
    }

    private void Update3LineLyrics()
    {
        if (_currentLyrics.Count == 0)
        {
            if (_currentState == IslandState.State2_Music && _lastStage1LyricText != _currentSongInfo)
            {
                _lastStage1LyricText = _currentSongInfo;
                UpdateStage1Marquee(_currentSongInfo);
            }
            return;
        }

        // Cari baris lirik aktif berdasarkan detik lagu saat ini
        int activeIndex = -1;
        for (int i = 0; i < _currentLyrics.Count; i++)
        {
            if (_currentLyrics[i].Timestamp <= _currentPosition)
            {
                activeIndex = i;
            }
            else
            {
                break;
            }
        }

        if (activeIndex >= 0 && activeIndex < _currentLyrics.Count)
        {
            var prevText = activeIndex > 0 ? _currentLyrics[activeIndex - 1].Text : "";
            var activeText = _currentLyrics[activeIndex].Text;
            var nextText = (activeIndex + 1 < _currentLyrics.Count) ? _currentLyrics[activeIndex + 1].Text : "";

            // Hitung durasi baris aktif
            double lineDuration = 4.0;
            if (activeIndex + 1 < _currentLyrics.Count)
            {
                var diff = (_currentLyrics[activeIndex + 1].Timestamp - _currentLyrics[activeIndex].Timestamp).TotalSeconds;
                if (diff >= 1.5 && diff <= 12.0)
                    lineDuration = diff;
            }

            // === STAGE 1: TAMPILKAN LIRIK YANG AKTIF SAJA! ===
            if (_lastStage1LyricText != activeText)
            {
                _lastStage1LyricText = activeText;
                UpdateStage1Lyric(activeText, lineDuration);
            }

            // === STAGE 3: 3-BARIS LIRIK SINKRONISASI (SMOOTH VERTICAL GLIDE UP & AUTO-WRAP) ===
            if (_lastActiveLyricIndex != activeIndex)
            {
                bool isRewind = _lastActiveLyricIndex != -1 && activeIndex < _lastActiveLyricIndex;
                _lastActiveLyricIndex = activeIndex;
                _lastActiveLyricText = activeText;
                TxtLyricPrev.Text = prevText;
                TxtLyricActive.Text = activeText;
                TxtLyricNext.Text = nextText;
                AnimateLyricGlideUp(isRewind);
            }
        }
        else
        {
            // Intro sebelum bait pertama lirik: tampilkan info lagu di Stage 1
            if (_lastStage1LyricText != _currentSongInfo)
            {
                _lastStage1LyricText = _currentSongInfo;
                UpdateStage1Marquee(_currentSongInfo);
            }

            if (_lastActiveLyricIndex != -1)
            {
                _lastActiveLyricIndex = -1;
                _lastActiveLyricText = "";
                TxtLyricPrev.Text = "";
                TxtLyricActive.Text = _currentLyrics.Count > 0 ? "..." : "";
                TxtLyricNext.Text = _currentLyrics.Count > 0 ? _currentLyrics[0].Text : "";
                ResetLyricGlide();
            }
        }
    }

    /// <summary>
    /// Menampilkan baris lirik aktif di Stage 1 secara instan & statis (Zero Marquee, 100% Utuh, Auto-Wrap 2 baris).
    /// </summary>
    private void UpdateStage1Lyric(string text, double lineDuration = 4.0)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => UpdateStage1Lyric(text, lineDuration));
            return;
        }

        TxtMiniTitle1.Text = text?.Trim() ?? "";
    }

    /// <summary>
    /// Animasi transisi vertikal halus saat berganti baris lirik (bergeser dari bawah ke atas).
    /// </summary>
    private void AnimateLyricGlideUp(bool isRewind = false)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => AnimateLyricGlideUp(isRewind));
            return;
        }

        if (LyricsGlideTransform == null || TxtLyricActive == null) return;

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(280);

        // Bergeser vertikal dari bawah ke atas (+14px -> 0px) saat maju ke lirik berikutnya
        double startY = isRewind ? -14.0 : 14.0;
        var glideAnim = new DoubleAnimation(startY, 0.0, duration)
        {
            EasingFunction = ease
        };
        glideAnim.Completed += (s, e) =>
        {
            LyricsGlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
            LyricsGlideTransform.Y = 0;
        };
        Timeline.SetDesiredFrameRate(glideAnim, 60);
        LyricsGlideTransform.BeginAnimation(TranslateTransform.YProperty, glideAnim);

        // Opasitas lirik aktif fade-in dari 0.25 ke 1.0
        var fadeAnim = new DoubleAnimation(0.25, 1.0, duration)
        {
            EasingFunction = ease
        };
        fadeAnim.Completed += (s, e) =>
        {
            TxtLyricActive.BeginAnimation(UIElement.OpacityProperty, null);
            TxtLyricActive.Opacity = 1.0;
        };
        Timeline.SetDesiredFrameRate(fadeAnim, 60);
        TxtLyricActive.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
    }

    private void ResetLyricGlide()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(ResetLyricGlide);
            return;
        }

        LyricsGlideTransform?.BeginAnimation(TranslateTransform.YProperty, null);
        if (LyricsGlideTransform != null) LyricsGlideTransform.Y = 0;
        TxtLyricActive?.BeginAnimation(UIElement.OpacityProperty, null);
        if (TxtLyricActive != null) TxtLyricActive.Opacity = 1.0;
    }

    /// <summary>
    /// Logika Winamp Continuous Ticker Ribbon untuk Judul di Stage 2 & 3:
    /// Teks yang melebihi lebar display dihubungkan secara seamless menjadi pita tanpa putus (infinite ribbon).
    /// Mengalir stabil dan tenang dengan OpacityMask gradien halus di kedua sisi tanpa memotong/memutilasi huruf.
    /// </summary>
    private void SetupFullScrollMarquee(
        TextBlock textBlock,
        TranslateTransform transform,
        Border? fadeLeft,
        Border? fadeRight,
        FrameworkElement container,
        string text)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => SetupFullScrollMarquee(textBlock, transform, fadeLeft, fadeRight, container, text));
            return;
        }

        text = text?.Trim() ?? "";

        if (string.IsNullOrWhiteSpace(text))
        {
            textBlock.Tag = "";
            textBlock.Text = "";
            transform.BeginAnimation(TranslateTransform.XProperty, null);
            transform.X = 0;
            container.OpacityMask = null;
            return;
        }

        double containerWidth = container.ActualWidth > 0 ? container.ActualWidth : 180.0;
        string tagKey = $"{text}|{(int)containerWidth}";
        if (string.Equals(textBlock.Tag as string, tagKey, StringComparison.Ordinal) && transform.HasAnimatedProperties)
        {
            return;
        }
        textBlock.Tag = tagKey;

        // Reset transform animation
        transform.BeginAnimation(TranslateTransform.XProperty, null);
        transform.X = 0;

        // Pengukuran teks unconstrained menggunakan FormattedText untuk akurasi subpixel 100%
        var typeface = new Typeface(textBlock.FontFamily, textBlock.FontStyle, textBlock.FontWeight, textBlock.FontStretch);
#pragma warning disable CS0618
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            typeface,
            textBlock.FontSize,
            Brushes.White,
            VisualTreeHelper.GetDpi(textBlock).PixelsPerDip
        );
#pragma warning restore CS0618

        double textWidth = formatted.WidthIncludingTrailingWhitespace;
        double overflow = textWidth - containerWidth;

        // Jika teks muat di dalam container: tidak perlu ticker ribbon, tampilkan apa adanya tanpa fade
        if (overflow <= 1.0)
        {
            textBlock.Text = text;
            transform.X = 0;
            container.OpacityMask = null;
            return;
        }

        // Teks melebihi lebar display! Terapkan Winamp Continuous Ticker Ribbon
        container.OpacityMask = HorizontalFadeMask;

        const string separator = "        •        ";
        string unit = text + separator;

#pragma warning disable CS0618
        var formattedUnit = new FormattedText(
            unit,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            typeface,
            textBlock.FontSize,
            Brushes.White,
            VisualTreeHelper.GetDpi(textBlock).PixelsPerDip
        );
#pragma warning restore CS0618
        double unitWidth = formattedUnit.WidthIncludingTrailingWhitespace;

        int copies = (int)Math.Ceiling((containerWidth * 2.0) / Math.Max(1.0, unitWidth)) + 2;
        textBlock.Text = string.Concat(Enumerable.Repeat(unit, Math.Max(3, copies)));

        // Kecepatan membaca stabil & tenang: 22 px/detik
        double speed = 22.0;
        double durationSeconds = Math.Max(3.0, unitWidth / speed);

        var ribbonAnim = new DoubleAnimation
        {
            From = 0.0,
            To = -unitWidth,
            Duration = TimeSpan.FromSeconds(durationSeconds),
            RepeatBehavior = RepeatBehavior.Forever
        };

        Timeline.SetDesiredFrameRate(ribbonAnim, 60);
        transform.BeginAnimation(TranslateTransform.XProperty, ribbonAnim);
    }

    private static string FormatTime(TimeSpan ts)
    {
        return $"{(int)ts.TotalMinutes:D2}:{ts.Seconds:D2}";
    }

    #endregion
}

public class CornerRadiusAnimation : AnimationTimeline
{
    public override Type TargetPropertyType => typeof(CornerRadius);

    protected override Freezable CreateInstanceCore() => new CornerRadiusAnimation();

    public static readonly DependencyProperty FromProperty =
        DependencyProperty.Register(nameof(From), typeof(CornerRadius?), typeof(CornerRadiusAnimation));

    public static readonly DependencyProperty ToProperty =
        DependencyProperty.Register(nameof(To), typeof(CornerRadius?), typeof(CornerRadiusAnimation));

    public static readonly DependencyProperty EasingFunctionProperty =
        DependencyProperty.Register(nameof(EasingFunction), typeof(IEasingFunction), typeof(CornerRadiusAnimation));

    public CornerRadius? From
    {
        get => (CornerRadius?)GetValue(FromProperty);
        set => SetValue(FromProperty, value);
    }

    public CornerRadius? To
    {
        get => (CornerRadius?)GetValue(ToProperty);
        set => SetValue(ToProperty, value);
    }

    public IEasingFunction? EasingFunction
    {
        get => (IEasingFunction?)GetValue(EasingFunctionProperty);
        set => SetValue(EasingFunctionProperty, value);
    }

    public override object GetCurrentValue(object defaultOriginValue, object defaultDestinationValue, AnimationClock animationClock)
    {
        var fromVal = From ?? (defaultOriginValue is CornerRadius origin ? origin : new CornerRadius(0));
        var toVal = To ?? (defaultDestinationValue is CornerRadius dest ? dest : fromVal);

        double progress = animationClock.CurrentProgress ?? 0.0;
        if (EasingFunction != null)
        {
            progress = EasingFunction.Ease(progress);
        }

        return new CornerRadius(
            fromVal.TopLeft + (toVal.TopLeft - fromVal.TopLeft) * progress,
            fromVal.TopRight + (toVal.TopRight - fromVal.TopRight) * progress,
            fromVal.BottomRight + (toVal.BottomRight - fromVal.BottomRight) * progress,
            fromVal.BottomLeft + (toVal.BottomLeft - fromVal.BottomLeft) * progress
        );
    }
}
