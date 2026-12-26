using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AntigravityWall
{
    public enum BlendMode
    {
        SoftAdditive = 0, // DWM hardware additive (A=0) with gentle snow highlight knee for razor-sharp muted text
        PureAdditive = 1, // DWM hardware pure additive (A=0)
        SmartAlpha   = 2  // Luminance-weighted standard SRC_OVER alpha
    }

    public class OverlayForm : Form
    {
        // Window styles
        private const int WS_EX_LAYERED     = 0x00080000;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW  = 0x00000080;
        private const int WS_EX_NOACTIVATE  = 0x08000000;

        // Window messages
        private const int WM_HOTKEY         = 0x0312;
        private const int WM_MOUSEACTIVATE  = 0x0021;
        private const int MA_NOACTIVATE     = 3;

        // Hotkeys
        private const uint MOD_ALT          = 0x0001;
        private const uint MOD_CONTROL      = 0x0002;
        private const uint MOD_NOREPEAT     = 0x4000;
        private const int HK_TOGGLE         = 1001;
        private const int HK_MODE           = 1002;
        private const int HK_UP             = 1003;
        private const int HK_DOWN           = 1004;

        // SetWindowPos
        private static readonly IntPtr HWND_TOP = IntPtr.Zero;
        private const uint SWP_NOSIZE       = 0x0001;
        private const uint SWP_NOMOVE       = 0x0002;
        private const uint SWP_NOZORDER     = 0x0004;
        private const uint SWP_NOACTIVATE   = 0x0010;
        private const uint SWP_SHOWWINDOW   = 0x0040;
        private const uint SWP_HIDEWINDOW   = 0x0080;
        private const uint GW_HWNDPREV      = 3;
        private const int SW_HIDE           = 0;
        private const int SW_SHOWNOACTIVATE = 4;

        // DWM / WinEventHook
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        private const uint WINEVENT_OUTOFCONTEXT      = 0x0000;
        private const uint EVENT_SYSTEM_FOREGROUND    = 0x0003;
        private const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
        private const uint EVENT_SYSTEM_MINIMIZEEND   = 0x0017;
        private const uint EVENT_OBJECT_DESTROY       = 0x8001;
        private const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;

        // Layered window
        private const byte AC_SRC_OVER      = 0;
        private const byte AC_SRC_ALPHA     = 1;
        private const int ULW_ALPHA         = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount;
            public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant;
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hWinEventHook);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObject);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint iUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        private readonly string _baseDir;
        private readonly string _imagePath;
        private readonly string _configPath;
        private readonly string _logPath;
        private readonly string _agyExe;

        private Bitmap _sourceBmp;
        private IntPtr _targetHwnd = IntPtr.Zero;
        private uint _targetPid = 0;
        private Process _targetProc;

        private IntPtr _hookLoc = IntPtr.Zero;
        private IntPtr _hookMin = IntPtr.Zero;
        private IntPtr _hookFg  = IntPtr.Zero;
        private IntPtr _hookDst = IntPtr.Zero;
        private WinEventDelegate _winEventCb; // Keep rooted so GC never collects delegate

        private System.Windows.Forms.Timer _watchdog;
        private NotifyIcon _tray;
        private ToolStripMenuItem _miToggle;
        private ToolStripMenuItem _miModeSoft;
        private ToolStripMenuItem _miModePure;
        private ToolStripMenuItem _miModeAlpha;

        private BlendMode _mode = BlendMode.SoftAdditive;
        private int _strengthPct = 32; // 10..50
        private bool _enabled = true;
        private bool _isVisibleNow = false;
        private bool _isFocused = true;
        private int _lastX = int.MinValue, _lastY = int.MinValue;
        private int _lastW = 0, _lastH = 0;
        private int _renderedW = 0, _renderedH = 0;
        private BlendMode _renderedMode = (BlendMode)(-1);
        private int _renderedStrength = -1;
        private int _findRetries = 0;
        private int _missingTicks = 0;

        public OverlayForm()
        {
            _baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _imagePath = Path.Combine(_baseDir, "wall.png");
            _configPath = Path.Combine(_baseDir, "wall-config.txt");
            _logPath = Path.Combine(_baseDir, "wall.log");
            _agyExe = ResolveAntigravityExe(_baseDir);

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            Bounds = new Rectangle(-32000, -32000, 1, 1);
            Text = "Antigravity Full-Window Wallpaper";

            InitLog();
            LoadConfig();
            LoadWallpaper();
            SetupTray();

            _winEventCb = new WinEventDelegate(OnWinEvent);

            _watchdog = new System.Windows.Forms.Timer { Interval = 200 };
            _watchdog.Tick += OnWatchdogTick;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RegisterHotKey(Handle, HK_TOGGLE, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.W);
            RegisterHotKey(Handle, HK_MODE,   MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.M);
            RegisterHotKey(Handle, HK_UP,     MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.Up);
            RegisterHotKey(Handle, HK_DOWN,   MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.Down);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ShowWindow(Handle, SW_HIDE);
            _isVisibleNow = false;

            if (!AttachToAntigravity())
            {
                Log("Antigravity window not ready yet; waiting...");
            }
            _watchdog.Start();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)MA_NOACTIVATE;
                return;
            }
            if (m.Msg == WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HK_TOGGLE) ToggleEnabled();
                else if (id == HK_MODE) CycleBlendMode();
                else if (id == HK_UP) AdjustStrength(+4);
                else if (id == HK_DOWN) AdjustStrength(-4);
                return;
            }
            base.WndProc(ref m);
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
            return candidates[0];
        }

        private void InitLog()
        {
            try
            {
                File.WriteAllText(_logPath, "=== Antigravity Full-Window Overlay ===" + Environment.NewLine, Encoding.UTF8);
                Log("Overlay started");
            }
            catch { }
        }

        private void Log(string msg)
        {
            try
            {
                string line = string.Format("[{0}] {1}{2}", DateTime.Now.ToString("HH:mm:ss.fff"), msg, Environment.NewLine);
                File.AppendAllText(_logPath, line, Encoding.UTF8);
            }
            catch { }
        }

        private void LoadConfig()
        {
            try
            {
                if (!File.Exists(_configPath)) return;
                foreach (string raw in File.ReadAllLines(_configPath))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = raw.Substring(0, eq).Trim();
                    string v = raw.Substring(eq + 1).Trim();
                    if (k == "mode")
                    {
                        int m;
                        if (int.TryParse(v, out m) && m >= 0 && m <= 2) _mode = (BlendMode)m;
                    }
                    else if (k == "strength")
                    {
                        int s;
                        if (int.TryParse(v, out s)) _strengthPct = Math.Max(8, Math.Min(50, s));
                    }
                    else if (k == "enabled")
                    {
                        bool b;
                        if (bool.TryParse(v, out b)) _enabled = b;
                    }
                }
            }
            catch { }
        }

        private void SaveConfig()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("mode=" + (int)_mode);
                sb.AppendLine("strength=" + _strengthPct);
                sb.AppendLine("enabled=" + _enabled);
                File.WriteAllText(_configPath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        private void LoadWallpaper()
        {
            string[] candidates = new string[]
            {
                _imagePath,
                Path.Combine(_baseDir, "wall.jpg"),
                Path.Combine(_baseDir, "wall.jpeg"),
                Path.Combine(_baseDir, @"assets\wall.png")
            };
            string path = null;
            foreach (string c in candidates)
            {
                if (File.Exists(c)) { path = c; break; }
            }
            if (path == null)
            {
                Log("ERROR: Wallpaper not found in " + _baseDir);
                return;
            }
            if (_sourceBmp != null) { _sourceBmp.Dispose(); _sourceBmp = null; }
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var tmp = Image.FromStream(fs))
            {
                _sourceBmp = new Bitmap(tmp.Width, tmp.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(_sourceBmp))
                {
                    g.DrawImage(tmp, 0, 0, tmp.Width, tmp.Height);
                }
            }
            Log(string.Format("Loaded wallpaper {0} ({1}x{2})", path, _sourceBmp.Width, _sourceBmp.Height));
        }

        private void PickCustomWallpaper()
        {
            try
            {
                using (var dlg = new OpenFileDialog())
                {
                    dlg.Title = "选择新的 Antigravity 全界面壁纸 (PNG / JPG / BMP)";
                    dlg.Filter = "图片文件 (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp";
                    if (dlg.ShowDialog() == DialogResult.OK && File.Exists(dlg.FileName))
                    {
                        using (var fs = new FileStream(dlg.FileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (var img = Image.FromStream(fs))
                        {
                            img.Save(_imagePath, ImageFormat.Png);
                        }
                        LoadWallpaper();
                        SyncOverlay(true);
                    }
                }
            }
            catch (Exception ex)
            {
                Log("PickCustomWallpaper error: " + ex.Message);
            }
        }

        private void SetupTray()
        {
            Icon ic = SystemIcons.Application;
            try
            {
                if (File.Exists(_agyExe)) ic = Icon.ExtractAssociatedIcon(_agyExe);
            }
            catch { }

            var menu = new ContextMenuStrip();
            _miToggle = new ToolStripMenuItem("启用全界面壁纸 (Ctrl+Alt+W)", null, delegate { ToggleEnabled(); });
            menu.Items.Add(_miToggle);
            menu.Items.Add(new ToolStripSeparator());

            _miModeSoft  = new ToolStripMenuItem("模式：DWM 柔光加色（推荐，护灰字）", null, delegate { SetMode(BlendMode.SoftAdditive); });
            _miModePure  = new ToolStripMenuItem("模式：DWM 纯加色（仿 CSS Screen）", null, delegate { SetMode(BlendMode.PureAdditive); });
            _miModeAlpha = new ToolStripMenuItem("模式：智能护字半透明（标准 Alpha）", null, delegate { SetMode(BlendMode.SmartAlpha); });
            menu.Items.Add(_miModeSoft);
            menu.Items.Add(_miModePure);
            menu.Items.Add(_miModeAlpha);
            menu.Items.Add(new ToolStripSeparator());

            var miStrength = new ToolStripMenuItem("壁纸强度 (Ctrl+Alt+↑/↓)");
            foreach (int pct in new int[] { 18, 24, 32, 38, 44 })
            {
                int captured = pct;
                miStrength.DropDownItems.Add(captured + "%", null, delegate { SetStrength(captured); });
            }
            menu.Items.Add(miStrength);
            menu.Items.Add("更换壁纸图片...", null, delegate { PickCustomWallpaper(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出壁纸覆盖", null, delegate { CleanExit("tray-exit"); });

            _tray = new NotifyIcon
            {
                Icon = ic,
                ContextMenuStrip = menu,
                Visible = true
            };
            _tray.DoubleClick += delegate { ToggleEnabled(); };
            UpdateTrayState();
        }

        private void UpdateTrayState()
        {
            if (_tray == null) return;
            _miToggle.Checked = _enabled;
            _miModeSoft.Checked = (_mode == BlendMode.SoftAdditive);
            _miModePure.Checked = (_mode == BlendMode.PureAdditive);
            _miModeAlpha.Checked = (_mode == BlendMode.SmartAlpha);
            string modeLabel = _mode == BlendMode.SoftAdditive ? "柔光加色" : (_mode == BlendMode.PureAdditive ? "纯加色" : "护字半透明");
            string tip = string.Format("Antigravity 壁纸：{0} {1}% ({2})", modeLabel, _strengthPct, _enabled ? "开" : "关");
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            _tray.Text = tip;
        }

        private void ToggleEnabled()
        {
            _enabled = !_enabled;
            SaveConfig();
            UpdateTrayState();
            Log("Toggled enabled=" + _enabled);
            SyncOverlay(true);
        }

        private void CycleBlendMode()
        {
            _mode = (BlendMode)(((int)_mode + 1) % 3);
            SaveConfig();
            UpdateTrayState();
            Log("Switched mode=" + _mode);
            SyncOverlay(true);
        }

        private void SetMode(BlendMode m)
        {
            _mode = m;
            SaveConfig();
            UpdateTrayState();
            Log("Set mode=" + _mode);
            SyncOverlay(true);
        }

        private void AdjustStrength(int delta)
        {
            SetStrength(_strengthPct + delta);
        }

        private void SetStrength(int pct)
        {
            _strengthPct = Math.Max(8, Math.Min(50, pct));
            SaveConfig();
            UpdateTrayState();
            Log("Set strength=" + _strengthPct + "%");
            SyncOverlay(true);
        }

        private bool AttachToAntigravity()
        {
            IntPtr bestHwnd = IntPtr.Zero;
            uint bestPid = 0;
            long bestArea = 0;

            Process[] procs = Process.GetProcessesByName("Antigravity");
            if (procs.Length == 0) return false;

            var pidSet = new System.Collections.Generic.HashSet<uint>();
            foreach (Process p in procs) pidSet.Add((uint)p.Id);

            IntPtr fg = GetForegroundWindow();

            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (hWnd == Handle) return true;
                if (!IsWindowVisible(hWnd) && !IsIconic(hWnd)) return true;
                uint pid;
                GetWindowThreadProcessId(hWnd, out pid);
                if (!pidSet.Contains(pid)) return true;

                var cls = new StringBuilder(128);
                GetClassName(hWnd, cls, cls.Capacity);
                if (!cls.ToString().StartsWith("Chrome_WidgetWin", StringComparison.OrdinalIgnoreCase)) return true;

                bool iconic = IsIconic(hWnd);
                long area;
                if (iconic)
                {
                    if (GetWindowTextLength(hWnd) <= 0) return true;
                    area = 500000L;
                }
                else
                {
                    RECT r;
                    if (!GetVisibleBounds(hWnd, out r)) return true;
                    long w = r.Right - r.Left;
                    long h = r.Bottom - r.Top;
                    if (w < 300 || h < 200) return true;
                    area = w * h + (hWnd == fg ? 100000000L : 0L);
                }
                if (area > bestArea)
                {
                    bestArea = area;
                    bestHwnd = hWnd;
                    bestPid = pid;
                }
                return true;
            }, IntPtr.Zero);

            if (bestHwnd == IntPtr.Zero) return false;

            _targetHwnd = bestHwnd;
            _targetPid = bestPid;
            try { _targetProc = Process.GetProcessById((int)bestPid); } catch { }

            InstallHooks();
            Log(string.Format("Attached to Antigravity HWND=0x{0:X} PID={1}", _targetHwnd.ToInt64(), _targetPid));
            SyncOverlay(true);
            return true;
        }

        private void InstallHooks()
        {
            RemoveHooks();
            _hookLoc = SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, _winEventCb, _targetPid, 0, WINEVENT_OUTOFCONTEXT);
            _hookMin = SetWinEventHook(EVENT_SYSTEM_MINIMIZESTART, EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero, _winEventCb, _targetPid, 0, WINEVENT_OUTOFCONTEXT);
            _hookDst = SetWinEventHook(EVENT_OBJECT_DESTROY, EVENT_OBJECT_DESTROY, IntPtr.Zero, _winEventCb, _targetPid, 0, WINEVENT_OUTOFCONTEXT);
            _hookFg  = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _winEventCb, 0, 0, WINEVENT_OUTOFCONTEXT);
        }

        private void RemoveHooks()
        {
            if (_hookLoc != IntPtr.Zero) { UnhookWinEvent(_hookLoc); _hookLoc = IntPtr.Zero; }
            if (_hookMin != IntPtr.Zero) { UnhookWinEvent(_hookMin); _hookMin = IntPtr.Zero; }
            if (_hookDst != IntPtr.Zero) { UnhookWinEvent(_hookDst); _hookDst = IntPtr.Zero; }
            if (_hookFg  != IntPtr.Zero) { UnhookWinEvent(_hookFg);  _hookFg  = IntPtr.Zero; }
        }

        private void OnWinEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (IsDisposed) return;

            if (eventType == EVENT_OBJECT_DESTROY && hwnd == _targetHwnd && idObject == 0)
            {
                CleanExit("target-window-destroyed");
                return;
            }
            if (eventType == EVENT_OBJECT_LOCATIONCHANGE && hwnd == _targetHwnd && idObject == 0)
            {
                SyncOverlay(false);
                return;
            }
            if (eventType == EVENT_SYSTEM_MINIMIZESTART || eventType == EVENT_SYSTEM_MINIMIZEEND)
            {
                if (hwnd == _targetHwnd) SyncOverlay(false);
                return;
            }
            if (eventType == EVENT_SYSTEM_FOREGROUND)
            {
                bool nowFocused = (hwnd == _targetHwnd);
                if (nowFocused != _isFocused)
                {
                    _isFocused = nowFocused;
                    Log(_isFocused ? "Target focused (active)" : "Target unfocused (paused/idle)");
                }
                SyncZOrderOnly();
            }
        }

        private void OnWatchdogTick(object sender, EventArgs e)
        {
            if (_targetHwnd == IntPtr.Zero)
            {
                _findRetries++;
                if (AttachToAntigravity()) { _missingTicks = 0; return; }
                if (_findRetries > 150) // ~30 seconds without Antigravity window -> exit cleanly
                {
                    CleanExit("target-not-found-timeout");
                }
                return;
            }

            if (!IsWindow(_targetHwnd) || (_targetProc != null && _targetProc.HasExited))
            {
                if (AttachToAntigravity())
                {
                    _missingTicks = 0;
                    return;
                }
                // Brief grace while Electron replaces splash/reloads; exit immediately once process is gone
                bool anyProc = Process.GetProcessesByName("Antigravity").Length > 0;
                _missingTicks++;
                if (!anyProc || _missingTicks > 8)
                {
                    CleanExit("target-exited");
                }
                return;
            }

            _missingTicks = 0;
            SyncOverlay(false);
        }

        private bool GetVisibleBounds(IntPtr hwnd, out RECT rect)
        {
            int hr = DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf(typeof(RECT)));
            if (hr == 0 && rect.Right > rect.Left && rect.Bottom > rect.Top) return true;
            return GetWindowRect(hwnd, out rect);
        }

        private void SyncZOrderOnly()
        {
            if (!_isVisibleNow || _targetHwnd == IntPtr.Zero) return;
            IntPtr prev = GetWindow(_targetHwnd, GW_HWNDPREV);
            if (prev == Handle) return; // Already sitting immediately above targetHwnd!
            IntPtr insertAfter = (prev == IntPtr.Zero) ? HWND_TOP : prev;
            SetWindowPos(Handle, insertAfter, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        private void SyncOverlay(bool forceRedraw)
        {
            if (_targetHwnd == IntPtr.Zero || _sourceBmp == null) return;

            if (!_enabled || !IsWindowVisible(_targetHwnd) || IsIconic(_targetHwnd))
            {
                if (_isVisibleNow)
                {
                    ShowWindow(Handle, SW_HIDE);
                    _isVisibleNow = false;
                }
                return;
            }

            RECT r;
            if (!GetVisibleBounds(_targetHwnd, out r)) return;
            int x = r.Left;
            int y = r.Top;
            int w = r.Right - r.Left;
            int h = r.Bottom - r.Top;
            if (w <= 0 || h <= 0) return;

            bool needRedraw = forceRedraw || w != _renderedW || h != _renderedH || _mode != _renderedMode || _strengthPct != _renderedStrength;
            bool needMove = needRedraw || x != _lastX || y != _lastY || w != _lastW || h != _lastH;

            if (needRedraw)
            {
                RenderAndUploadSurface(x, y, w, h);
                _renderedW = w;
                _renderedH = h;
                _renderedMode = _mode;
                _renderedStrength = _strengthPct;
                _lastX = x; _lastY = y; _lastW = w; _lastH = h;
            }
            else if (needMove)
            {
                SetWindowPos(Handle, IntPtr.Zero, x, y, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
                _lastX = x; _lastY = y; _lastW = w; _lastH = h;
            }

            if (!_isVisibleNow)
            {
                ShowWindow(Handle, SW_SHOWNOACTIVATE);
                _isVisibleNow = true;
            }

            SyncZOrderOnly();
        }

        private void RenderAndUploadSurface(int x, int y, int w, int h)
        {
            // Scale wallpaper with aspect-ratio-preserving object-cover (fast bilinear/bicubic)
            var swRender = Stopwatch.StartNew();
            using (var scaled = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(scaled))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.CompositingQuality = CompositingQuality.HighSpeed;
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode = PixelOffsetMode.Half;

                    double srcAspect = (double)_sourceBmp.Width / _sourceBmp.Height;
                    double dstAspect = (double)w / h;
                    RectangleF srcRect;
                    if (dstAspect > srcAspect)
                    {
                        float cropH = (float)(_sourceBmp.Width / dstAspect);
                        Rectangle mon = Screen.FromHandle(_targetHwnd).Bounds;
                        // When maximized / top-anchored at full monitor width on any 768p/1080p/2K/4K screen,
                        // pin cropY=0 so the bottom edge aligns cleanly with the taskbar boundary.
                        float cropY = (y <= mon.Top + 2 && w >= mon.Width - 4) ? 0f : (float)((_sourceBmp.Height - cropH) * 0.28);
                        srcRect = new RectangleF(0, cropY, _sourceBmp.Width, cropH);
                    }
                    else
                    {
                        float cropW = (float)(_sourceBmp.Height * dstAspect);
                        float cropX = (float)((_sourceBmp.Width - cropW) * 0.5);
                        srcRect = new RectangleF(cropX, 0, cropW, _sourceBmp.Height);
                    }
                    g.DrawImage(_sourceBmp, new RectangleF(0, 0, w, h), srcRect, GraphicsUnit.Pixel);
                }

                // Fast integer LUT pixel conversion -> raw DWM premultiplied BGRA DIB section
                var bd = scaled.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                int byteCount = w * h * 4;
                byte[] pixels = new byte[byteCount];
                Marshal.Copy(bd.Scan0, pixels, 0, byteCount);
                scaled.UnlockBits(bd);

                double k = _strengthPct / 100.0;

                if (_mode == BlendMode.SoftAdditive)
                {
                    // Precompute 256-entry fixed-point multiplier table keyed by integer luminance (0..255)
                    int[] multLut = new int[256];
                    for (int l = 0; l < 256; l++)
                    {
                        double lum = l / 255.0;
                        double knee = lum > 0.70 ? (1.0 - 0.34 * ((lum - 0.70) / 0.30)) : 1.0;
                        multLut[l] = (int)(k * knee * 256.0 + 0.5);
                    }
                    for (int i = 0; i < byteCount; i += 4)
                    {
                        int b = pixels[i + 0];
                        int g = pixels[i + 1];
                        int r = pixels[i + 2];
                        int lumIdx = (54 * r + 183 * g + 19 * b) >> 8;
                        int m = multLut[lumIdx];
                        pixels[i + 0] = (byte)((b * m) >> 8);
                        pixels[i + 1] = (byte)((g * m) >> 8);
                        pixels[i + 2] = (byte)((r * m) >> 8);
                        pixels[i + 3] = 0;
                    }
                }
                else if (_mode == BlendMode.PureAdditive)
                {
                    byte[] chanLut = new byte[256];
                    for (int v = 0; v < 256; v++) chanLut[v] = (byte)Math.Min(255, (int)(v * k + 0.5));
                    for (int i = 0; i < byteCount; i += 4)
                    {
                        pixels[i + 0] = chanLut[pixels[i + 0]];
                        pixels[i + 1] = chanLut[pixels[i + 1]];
                        pixels[i + 2] = chanLut[pixels[i + 2]];
                        pixels[i + 3] = 0;
                    }
                }
                else // SmartAlpha (luminance-weighted SRC_OVER)
                {
                    double baseAlpha = Math.Min(0.32, k * 0.72);
                    int[] aLut = new int[256];
                    byte[] aByteLut = new byte[256];
                    for (int l = 0; l < 256; l++)
                    {
                        double a = baseAlpha * (0.45 + 0.55 * (l / 255.0));
                        aLut[l] = (int)(a * 256.0 + 0.5);
                        aByteLut[l] = (byte)Math.Min(255, (int)(255.0 * a + 0.5));
                    }
                    for (int i = 0; i < byteCount; i += 4)
                    {
                        int b = pixels[i + 0];
                        int g = pixels[i + 1];
                        int r = pixels[i + 2];
                        int lumIdx = (54 * r + 183 * g + 19 * b) >> 8;
                        int m = aLut[lumIdx];
                        pixels[i + 0] = (byte)((b * m) >> 8);
                        pixels[i + 1] = (byte)((g * m) >> 8);
                        pixels[i + 2] = (byte)((r * m) >> 8);
                        pixels[i + 3] = aByteLut[lumIdx];
                    }
                }

                IntPtr screenDc = GetDC(IntPtr.Zero);
                IntPtr memDc = CreateCompatibleDC(screenDc);
                var bmi = new BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER)),
                    biWidth = w,
                    biHeight = -h,
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = 0
                };
                IntPtr ppvBits;
                IntPtr hBmp = CreateDIBSection(memDc, ref bmi, 0, out ppvBits, IntPtr.Zero, 0);
                Marshal.Copy(pixels, 0, ppvBits, byteCount);
                IntPtr oldBmp = SelectObject(memDc, hBmp);

                var ptDst = new POINT { x = x, y = y };
                var sz = new SIZE { cx = w, cy = h };
                var ptSrc = new POINT { x = 0, y = 0 };
                var bf = new BLENDFUNCTION
                {
                    BlendOp = AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = AC_SRC_ALPHA
                };
                UpdateLayeredWindow(Handle, screenDc, ref ptDst, ref sz, memDc, ref ptSrc, 0, ref bf, ULW_ALPHA);

                SelectObject(memDc, oldBmp);
                DeleteObject(hBmp);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
            Log(string.Format("Uploaded surface {0}x{1} ({2} {3}%) in {4}ms", w, h, _mode, _strengthPct, swRender.ElapsedMilliseconds));
        }

        private void CleanExit(string reason)
        {
            Log("Exiting overlay (" + reason + ")");
            if (_watchdog != null) _watchdog.Stop();
            RemoveHooks();
            try
            {
                UnregisterHotKey(Handle, HK_TOGGLE);
                UnregisterHotKey(Handle, HK_MODE);
                UnregisterHotKey(Handle, HK_UP);
                UnregisterHotKey(Handle, HK_DOWN);
            }
            catch { }
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
            if (_sourceBmp != null) { _sourceBmp.Dispose(); _sourceBmp = null; }
            Close();
            Application.Exit();
        }
    }

    public static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        private static Mutex _mutex;

        [STAThread]
        public static void Main()
        {
            bool created;
            _mutex = new Mutex(true, @"Local\AntigravityWallOverlayMutex", out created);
            if (!created) return;

            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4
                if (!SetProcessDpiAwarenessContext(new IntPtr(-4))) SetProcessDPIAware();
            }
            catch
            {
                try { SetProcessDPIAware(); } catch { }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new OverlayForm());

            try { _mutex.ReleaseMutex(); _mutex.Dispose(); } catch { }
        }
    }
}
