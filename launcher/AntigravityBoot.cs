using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace AntigravityBoot
{
    public class SplashWindow : Window
    {
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const int SW_RESTORE = 9;
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_LAYERED = 0x00080000;
        private const uint LWA_ALPHA = 0x00000002;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern bool SetLayeredWindowAttributes(IntPtr hWnd, uint crKey, byte bAlpha, uint dwFlags);

        private readonly string _baseDir;
        private readonly string _videoPath;
        private readonly string _agyExe;
        private readonly string _logPath;
        private readonly Stopwatch _sw;

        private MediaElement _player;
        private Border _hintPill;
        private bool _agyLaunched = false;
        private bool _closing = false;
        private DispatcherTimer _launchTimer;
        private DispatcherTimer _wallPrewarmTimer;
        private DispatcherTimer _safetyTimer;
        private DispatcherTimer _dimTimer;
        private bool _wallLaunched = false;
        private Stopwatch _fadeSw;
        private EventHandler _fadeHandler;
        private IntPtr _fadeHwnd = IntPtr.Zero;

        private readonly bool _noLaunch;
        private readonly int _exitAfterMs;

        public SplashWindow(Stopwatch sw, bool noLaunch, int exitAfterMs)
        {
            _sw = sw;
            _noLaunch = noLaunch;
            _exitAfterMs = exitAfterMs;
            _baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _videoPath = Path.Combine(_baseDir, "boot.mp4");
            _logPath = Path.Combine(_baseDir, "boot.log");
            _agyExe = ResolveAntigravityExe(_baseDir);

            InitLog();

            // Pure pitch-black borderless fullscreen window: ZERO gray screen, ZERO maximize animation
            Title = "Antigravity Splash";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Background = new SolidColorBrush(Color.FromRgb(7, 7, 10));
            Cursor = Cursors.Hand;

            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = 0;
            Top = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = SystemParameters.PrimaryScreenHeight;

            var grid = new Grid
            {
                Background = new SolidColorBrush(Color.FromRgb(7, 7, 10))
            };

            _player = new MediaElement
            {
                LoadedBehavior = MediaState.Manual,
                UnloadedBehavior = MediaState.Manual,
                Stretch = Stretch.UniformToFill,
                IsMuted = true,
                Volume = 0,
                Opacity = 0,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            _player.MediaOpened += OnMediaOpened;
            _player.MediaEnded += OnMediaEnded;
            _player.MediaFailed += OnMediaFailed;
            grid.Children.Add(_player);

            var hintText = new TextBlock
            {
                Text = "点击屏幕或按 Esc 跳过",
                Foreground = new SolidColorBrush(Color.FromArgb(160, 235, 238, 250)),
                FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
                FontSize = 12
            };
            _hintPill = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(115, 14, 15, 24)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(12, 5, 12, 5),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 24, 18),
                IsHitTestVisible = false,
                Child = hintText
            };
            grid.Children.Add(_hintPill);

            Content = grid;

            Loaded += OnLoaded;
            Deactivated += OnDeactivated;
            KeyDown += OnKeyDown;
            MouseLeftButtonDown += OnMouseDown;
        }

        private static string ResolveAntigravityExe(string baseDir)
        {
            try
            {
                string cfg = Path.Combine(baseDir, "agy-path.txt");
                if (File.Exists(cfg))
                {
                    string custom = File.ReadAllText(cfg, Encoding.UTF8).Trim().Trim('"');
                    if (File.Exists(custom)) return custom;
                }
            }
            catch { }

            string[] candidates = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\antigravity\Antigravity.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Antigravity\Antigravity.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Antigravity\Antigravity.exe")
            };
            foreach (string c in candidates)
            {
                if (File.Exists(c)) return c;
            }
            try
            {
                foreach (Process p in Process.GetProcessesByName("Antigravity"))
                {
                    try
                    {
                        string path = p.MainModule.FileName;
                        if (File.Exists(path)) return path;
                    }
                    catch { }
                }
            }
            catch { }
            return candidates[0];
        }

        private void InitLog()
        {
            try
            {
                File.WriteAllText(_logPath, "=== Antigravity Native WPF Boot Launcher ===" + Environment.NewLine, Encoding.UTF8);
                Log("Process started");
            }
            catch { }
        }

        private void Log(string msg)
        {
            try
            {
                string line = string.Format("[+{0,5}ms] {1}{2}", _sw.ElapsedMilliseconds, msg, Environment.NewLine);
                File.AppendAllText(_logPath, line, Encoding.UTF8);
            }
            catch { }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            Log(string.Format("Fullscreen pitch-black window ready ({0}x{1})", (int)ActualWidth, (int)ActualHeight));
            KeepTopmost(false);

            if (!File.Exists(_videoPath))
            {
                Log("ERROR: boot.mp4 not found at " + _videoPath);
                LaunchAntigravity();
                FinishAndExit("missing-video");
                return;
            }

            _player.Source = new Uri(_videoPath, UriKind.Absolute);
            _player.Play();

            // Launch Antigravity cleanly at t=1.6s (after GPU video decode is already locked at 60fps)
            if (!_noLaunch)
            {
                _launchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
                _launchTimer.Tick += delegate
                {
                    _launchTimer.Stop();
                    LaunchAntigravity();
                };
                _launchTimer.Start();

                // Pre-warm and pre-attach full-window wallpaper BEHIND the TOPMOST splash at t=4.5s
                // so the wallpaper is 100% rendered & attached BEFORE splash exits (zero black flash / zero entry hitch!)
                _wallPrewarmTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(4500) };
                _wallPrewarmTimer.Tick += delegate
                {
                    _wallPrewarmTimer.Stop();
                    LaunchWallOverlay();
                };
                _wallPrewarmTimer.Start();
            }

            // Dim skip hint gently after 2.4s
            _dimTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2400) };
            _dimTimer.Tick += delegate
            {
                _dimTimer.Stop();
                var anim = new DoubleAnimation(0.28, TimeSpan.FromMilliseconds(600));
                _hintPill.BeginAnimation(OpacityProperty, anim);
            };
            _dimTimer.Start();

            // Hard safety timeout (or short smoke-test timer if requested)
            int maxMs = _exitAfterMs > 0 ? _exitAfterMs : 15500;
            _safetyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(maxMs) };
            _safetyTimer.Tick += delegate
            {
                _safetyTimer.Stop();
                FinishAndExit("safety-timeout");
            };
            _safetyTimer.Start();
        }

        private void OnMediaOpened(object sender, RoutedEventArgs e)
        {
            Log(string.Format("Video opened ({0}x{1}, dur={2})",
                _player.NaturalVideoWidth,
                _player.NaturalVideoHeight,
                _player.NaturalDuration.HasTimeSpan ? _player.NaturalDuration.TimeSpan.TotalSeconds.ToString("F2") + "s" : "auto"));
            _player.Opacity = 1.0;
        }

        private void OnMediaEnded(object sender, RoutedEventArgs e)
        {
            FinishAndExit("media-ended");
        }

        private void OnMediaFailed(object sender, ExceptionRoutedEventArgs e)
        {
            Log("MediaFailed: " + (e.ErrorException != null ? e.ErrorException.Message : "unknown"));
            FinishAndExit("media-failed");
        }

        private void OnDeactivated(object sender, EventArgs e)
        {
            if (!_closing)
            {
                // Event-driven topmost guard: zero polling overhead while playing!
                KeepTopmost(true);
            }
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape || e.Key == Key.Space || e.Key == Key.Enter)
            {
                FinishAndExit("user-key-" + e.Key);
            }
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            FinishAndExit("user-click");
        }

        private void KeepTopmost(bool noActivate)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    uint flags = SWP_NOMOVE | SWP_NOSIZE | (noActivate ? SWP_NOACTIVATE : 0);
                    SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, flags);
                }
            }
            catch { }
        }

        private void LaunchAntigravity()
        {
            if (_agyLaunched) return;
            _agyLaunched = true;
            try
            {
                if (File.Exists(_agyExe))
                {
                    Log("Launching Antigravity.exe");
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = _agyExe,
                        UseShellExecute = true
                    });
                }
                else
                {
                    Log("WARNING: Antigravity.exe not found at " + _agyExe);
                }
            }
            catch (Exception ex)
            {
                Log("Launch error: " + ex.Message);
            }
        }

        private void ActivateAntigravity()
        {
            try
            {
                Process[] procs = Process.GetProcessesByName("Antigravity");
                foreach (Process p in procs)
                {
                    if (p.MainWindowHandle != IntPtr.Zero)
                    {
                        if (IsIconic(p.MainWindowHandle))
                            ShowWindow(p.MainWindowHandle, SW_RESTORE);
                        SetForegroundWindow(p.MainWindowHandle);
                        Log("Activated Antigravity window (PID=" + p.Id + ")");
                        break;
                    }
                }
            }
            catch { }
        }

        private void LaunchWallOverlay()
        {
            if (_wallLaunched) return;
            _wallLaunched = true;
            try
            {
                string wallExe = Path.Combine(_baseDir, "AntigravityWall.exe");
                if (File.Exists(wallExe))
                {
                    Log("Launching AntigravityWall.exe (pre-warm)");
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = wallExe,
                        WorkingDirectory = _baseDir,
                        UseShellExecute = true
                    });
                }
            }
            catch (Exception ex)
            {
                Log("Wall launch error: " + ex.Message);
            }
        }

        private void FinishAndExit(string reason)
        {
            if (_closing) return;
            _closing = true;
            Log("Finishing splash (" + reason + ")");

            if (_launchTimer != null) _launchTimer.Stop();
            if (_wallPrewarmTimer != null) _wallPrewarmTimer.Stop();
            if (_safetyTimer != null) _safetyTimer.Stop();
            if (_dimTimer != null) _dimTimer.Stop();

            if (!_noLaunch)
            {
                LaunchAntigravity();
                LaunchWallOverlay();
                ActivateAntigravity();
            }

            // Hold TOPMOST cleanly for 80ms so AntigravityWall locks Z-order behind splash,
            // then crossfade smoothly on native 75Hz DirectX VSync (CompositionTarget.Rendering)
            try { _player.Pause(); } catch { }
            var holdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(_noLaunch ? 10 : 80) };
            holdTimer.Tick += delegate
            {
                holdTimer.Stop();
                StartVsyncFadeOut();
            };
            holdTimer.Start();
        }

        private void StartVsyncFadeOut()
        {
            try
            {
                _fadeHwnd = new WindowInteropHelper(this).Handle;
                if (_fadeHwnd == IntPtr.Zero) { CompleteShutdown(); return; }
                int ex = GetWindowLong(_fadeHwnd, GWL_EXSTYLE);
                SetWindowLong(_fadeHwnd, GWL_EXSTYLE, ex | WS_EX_LAYERED);
                SetLayeredWindowAttributes(_fadeHwnd, 0, 255, LWA_ALPHA);
                _fadeSw = Stopwatch.StartNew();
                _fadeHandler = new EventHandler(OnVsyncFadeFrame);
                CompositionTarget.Rendering += _fadeHandler;
            }
            catch
            {
                CompleteShutdown();
            }
        }

        private void OnVsyncFadeFrame(object sender, EventArgs e)
        {
            const double fadeMs = 220.0;
            double u = _fadeSw.Elapsed.TotalMilliseconds / fadeMs;
            if (u >= 1.0)
            {
                CompositionTarget.Rendering -= _fadeHandler;
                SetLayeredWindowAttributes(_fadeHwnd, 0, 0, LWA_ALPHA);
                CompleteShutdown();
                return;
            }
            // Smooth ease-out curve at exact monitor VSync (75Hz = every 13.33ms)
            double eased = 1.0 - (1.0 - u) * (1.0 - u);
            byte alpha = (byte)Math.Max(0, Math.Min(255, (int)((1.0 - eased) * 255.0 + 0.5)));
            SetLayeredWindowAttributes(_fadeHwnd, 0, alpha, LWA_ALPHA);
        }

        private void CompleteShutdown()
        {
            try { _player.Stop(); _player.Close(); } catch { }
            Topmost = false;
            Close();
            Application.Current.Shutdown(0);
        }
    }

    public static class EntryPoint
    {
        [STAThread]
        public static void Main(string[] args)
        {
            var sw = Stopwatch.StartNew();
            bool noLaunch = false;
            int exitAfterMs = 0;
            foreach (string a in args)
            {
                if (a == "--no-launch") noLaunch = true;
                else if (a.StartsWith("--exit-after-ms="))
                    int.TryParse(a.Substring("--exit-after-ms=".Length), out exitAfterMs);
            }
            var app = new Application();
            var win = new SplashWindow(sw, noLaunch, exitAfterMs);
            app.Run(win);
        }
    }
}
