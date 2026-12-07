using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PromptSpark
{
    internal class ClipboardListenerWindow : NativeWindow, IDisposable
    {
        private static readonly int WM_TASKBARCREATED = NativeWin32.RegisterWindowMessage("TaskbarCreated");

        public event EventHandler ClipboardChanged;
        public event EventHandler TaskbarRecreated;

        public ClipboardListenerWindow()
        {
            CreateParams cp = new CreateParams();
            cp.Caption = "PromptSpark_ClipboardHost";
            this.CreateHandle(cp);
            NativeWin32.AddClipboardFormatListener(this.Handle);
        }

        public void ReattachClipboardListener()
        {
            if (this.Handle != IntPtr.Zero)
            {
                try { NativeWin32.RemoveClipboardFormatListener(this.Handle); } catch { }
                try { NativeWin32.AddClipboardFormatListener(this.Handle); } catch { }
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeWin32.WM_CLIPBOARDUPDATE)
            {
                EventHandler handler = ClipboardChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
            else if (WM_TASKBARCREATED != 0 && m.Msg == WM_TASKBARCREATED)
            {
                EventHandler handler = TaskbarRecreated;
                if (handler != null) handler(this, EventArgs.Empty);
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (this.Handle != IntPtr.Zero)
            {
                NativeWin32.RemoveClipboardFormatListener(this.Handle);
                this.DestroyHandle();
            }
        }
    }

    public class TrayAppContext : ApplicationContext
    {
        private readonly AppConfig _config;
        private readonly ClipboardListenerWindow _clipWindow;
        private readonly FloatingBubbleForm _bubble;
        private readonly NotifyIcon _trayIcon;
        private readonly Icon _appIcon;

        private ToolStripMenuItem _miToggle;
        private ToolStripMenuItem _miTriggerCtrlA;
        private ToolStripMenuItem _miCtrlAOnlyInput;
        private ToolStripMenuItem _miTriggerCopy;
        private ToolStripMenuItem _miStyleGeneral;
        private ToolStripMenuItem _miStyleCoding;
        private ToolStripMenuItem _miStyleConcise;
        private ToolStripMenuItem _miAutoStart;

        private SettingsForm _settingsForm;
        private CancellationTokenSource _activeCts;

        private IntPtr _kbHook = IntPtr.Zero;
        private NativeWin32.LowLevelKeyboardProc _kbProc;
        private bool _aKeyHeld = false;
        private long _lastCtrlATicks = 0;
        private int _ctrlASeq = 0;
        private readonly SynchronizationContext _uiContext;

        private string _pendingSourceText = "";
        private bool _pendingLazyCopy = false;
        private IntPtr _pendingSourceHwnd = IntPtr.Zero;
        private DateTime _suppressClipboardUntilUtc = DateTime.MinValue;
        private string _lastSelfWrittenText = null;
        private string _lastErrorDetail = "";

        public TrayAppContext()
        {
            _config = AppConfig.Load();
            _appIcon = CreateSparkIcon();

            _bubble = new FloatingBubbleForm();
            _bubble.OptimizeClicked += OnOptimizeClicked;
            _bubble.CancelClicked += OnCancelClicked;
            _bubble.ErrorClicked += OnErrorClicked;

            _clipWindow = new ClipboardListenerWindow();
            _clipWindow.ClipboardChanged += OnClipboardChanged;
            _clipWindow.TaskbarRecreated += OnTaskbarRecreated;

            _uiContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            InstallKeyboardHook();
            SystemEvents.PowerModeChanged += OnPowerModeChanged;

            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = _appIcon;
            _trayIcon.Text = "PromptSpark - 连按 Ctrl+AA 弹出提示词优化";
            _trayIcon.ContextMenuStrip = BuildTrayMenu();
            _trayIcon.DoubleClick += delegate { OpenSettings(); };
            _trayIcon.Visible = true;

            RefreshMenuChecks();

            if (string.IsNullOrWhiteSpace(_config.ApiKey) && !IsLocalEndpoint(_config.ApiBaseUrl))
            {
                _trayIcon.ShowBalloonTip(
                    3500,
                    "PromptSpark 已启动",
                    "请先填写大模型 API Key（点击托盘图标或设置窗口即可配置）。",
                    ToolTipIcon.Info);
                OpenSettings();
            }
        }

        private void InstallKeyboardHook()
        {
            if (_kbHook != IntPtr.Zero)
            {
                try { NativeWin32.UnhookWindowsHookEx(_kbHook); } catch { }
                _kbHook = IntPtr.Zero;
            }
            _kbProc = new NativeWin32.LowLevelKeyboardProc(KeyboardHookCallback);
            using (Process curProcess = Process.GetCurrentProcess())
            using (ProcessModule curModule = curProcess.MainModule)
            {
                IntPtr hMod = NativeWin32.GetModuleHandle(curModule.ModuleName);
                _kbHook = NativeWin32.SetWindowsHookEx(NativeWin32.WH_KEYBOARD_LL, _kbProc, hMod, 0);
            }
        }

        private void OnTaskbarRecreated(object sender, EventArgs e)
        {
            try
            {
                _trayIcon.Visible = false;
                _trayIcon.Visible = true;
            }
            catch (Exception ex)
            {
                CrashLogger.Log("OnTaskbarRecreated", ex);
            }
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume)
            {
                _uiContext.Post(delegate
                {
                    try
                    {
                        _aKeyHeld = false;
                        _lastCtrlATicks = 0;
                        InstallKeyboardHook();
                        _clipWindow.ReattachClipboardListener();
                    }
                    catch (Exception ex)
                    {
                        CrashLogger.Log("PowerResume", ex);
                    }
                }, null);
            }
        }

        private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0 && _config.Enabled)
                {
                    NativeWin32.KBDLLHOOKSTRUCT kb =
                        (NativeWin32.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(NativeWin32.KBDLLHOOKSTRUCT));

                    if ((kb.flags & NativeWin32.LLKHF_INJECTED) == 0)
                    {
                        int msg = wParam.ToInt32();
                        int vk = (int)kb.vkCode;

                        if (msg == NativeWin32.WM_KEYDOWN || msg == NativeWin32.WM_SYSKEYDOWN)
                        {
                            bool ctrl = NativeWin32.IsKeyDown(NativeWin32.VK_CONTROL);
                            bool alt = NativeWin32.IsKeyDown(NativeWin32.VK_MENU);
                            bool shift = NativeWin32.IsKeyDown(NativeWin32.VK_SHIFT);
                            bool win = NativeWin32.IsKeyDown(NativeWin32.VK_LWIN) || NativeWin32.IsKeyDown(NativeWin32.VK_RWIN);

                            if (vk == NativeWin32.VK_A && ctrl && !alt && !shift && !win)
                            {
                                // Ignore OS key auto-repeat while A is physically held down
                                if (!_aKeyHeld)
                                {
                                    _aKeyHeld = true;
                                    if (_config.TriggerOnCtrlA)
                                    {
                                        long now = Stopwatch.GetTimestamp();
                                        double elapsedMs = (_lastCtrlATicks > 0)
                                            ? ((now - _lastCtrlATicks) * 1000.0 / Stopwatch.Frequency)
                                            : double.MaxValue;
                                        int thresholdMs = (_config.DoubleTapMs >= 200 && _config.DoubleTapMs <= 1000)
                                            ? _config.DoubleTapMs
                                            : 450;

                                        if (elapsedMs <= thresholdMs)
                                        {
                                            _lastCtrlATicks = 0;
                                            _uiContext.Post(delegate { OnCtrlAATriggered(); }, null);
                                        }
                                        else
                                        {
                                            _lastCtrlATicks = now;
                                        }
                                    }
                                }
                            }
                            else if (!NativeWin32.IsPureModifierKey(vk))
                            {
                                _lastCtrlATicks = 0;
                                if (vk == NativeWin32.VK_A)
                                {
                                    _aKeyHeld = true;
                                }

                                // Any non-modifier key (Backspace, Delete, Ctrl+V, typing, Esc, arrows)
                                // dismisses a Ready bubble immediately so normal workflows have zero interference.
                                // Keep visible on Ctrl+C so Ctrl+AA -> Ctrl+C flows seamlessly.
                                bool isCtrlC = (vk == NativeWin32.VK_C && ctrl && !alt && !shift && !win);
                                if (!isCtrlC)
                                {
                                    Interlocked.Increment(ref _ctrlASeq);
                                    if (_bubble.CurrentState == BubbleState.Ready)
                                    {
                                        _uiContext.Post(delegate { _bubble.HideBubble(); }, null);
                                    }
                                }
                            }
                        }
                        else if (msg == NativeWin32.WM_KEYUP || msg == NativeWin32.WM_SYSKEYUP)
                        {
                            if (vk == NativeWin32.VK_A)
                            {
                                _aKeyHeld = false;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                CrashLogger.Log("KeyboardHookCallback", ex);
            }
            return NativeWin32.CallNextHookEx(_kbHook, nCode, wParam, lParam);
        }

        private async void OnCtrlAATriggered()
        {
            try
            {
                if (!_config.Enabled || !_config.TriggerOnCtrlA) return;
                if (_bubble.CurrentState == BubbleState.Loading) return;

                IntPtr fg = NativeWin32.GetForegroundWindow();
                if (fg == IntPtr.Zero) return;
                if (_settingsForm != null && !_settingsForm.IsDisposed && fg == _settingsForm.Handle) return;
                if (_bubble.IsHandleCreated && fg == _bubble.Handle) return;
                if (NativeWin32.IsNonEditableShellContext(fg)) return;

                int seq = Interlocked.Increment(ref _ctrlASeq);
                Point cursorPos = NativeWin32.GetMousePosition();

                if (_config.CtrlAOnlyInInputBox)
                {
                    bool isEditable = await InputFocusDetector.IsEditableFocusAsync(fg, 350);
                    if (seq != _ctrlASeq) return;
                    if (!_config.Enabled || !_config.TriggerOnCtrlA) return;
                    if (_bubble.CurrentState == BubbleState.Loading) return;
                    if (NativeWin32.GetForegroundWindow() != fg) return;
                    if (!isEditable) return;

                    // If user quickly pressed Ctrl+C during the check and clipboard already upgraded the bubble, keep it.
                    if (_bubble.CurrentState == BubbleState.Ready && !_pendingLazyCopy && _pendingSourceHwnd == fg)
                    {
                        return;
                    }
                }

                _pendingSourceText = "";
                _pendingLazyCopy = true;
                _pendingSourceHwnd = fg;

                _bubble.ShowReady(cursorPos, _pendingSourceHwnd, _config.AutoHideMs);
            }
            catch (Exception ex)
            {
                CrashLogger.Log("OnCtrlAATriggered", ex);
            }
        }

        private ContextMenuStrip BuildTrayMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();

            _miToggle = new ToolStripMenuItem("运行中（点击暂停）");
            _miToggle.Click += delegate
            {
                _config.Enabled = !_config.Enabled;
                _config.Save();
                if (!_config.Enabled) _bubble.HideBubble();
                RefreshMenuChecks();
            };
            menu.Items.Add(_miToggle);

            ToolStripMenuItem miTrigger = new ToolStripMenuItem("触发方式");
            _miTriggerCtrlA = new ToolStripMenuItem("连按 Ctrl+AA 弹出（推荐 · 零误触）");
            _miTriggerCtrlA.Click += delegate
            {
                _config.TriggerOnCtrlA = !_config.TriggerOnCtrlA;
                _config.Save();
                RefreshMenuChecks();
            };
            _miCtrlAOnlyInput = new ToolStripMenuItem("仅在输入框内触发（可选限制）");
            _miCtrlAOnlyInput.Click += delegate
            {
                _config.CtrlAOnlyInInputBox = !_config.CtrlAOnlyInInputBox;
                _config.Save();
                RefreshMenuChecks();
            };
            _miTriggerCopy = new ToolStripMenuItem("按 Ctrl+C 复制弹出（局部选中）");
            _miTriggerCopy.Click += delegate
            {
                _config.TriggerOnCopy = !_config.TriggerOnCopy;
                _config.Save();
                RefreshMenuChecks();
            };
            miTrigger.DropDownItems.Add(_miTriggerCtrlA);
            miTrigger.DropDownItems.Add(_miCtrlAOnlyInput);
            miTrigger.DropDownItems.Add(new ToolStripSeparator());
            miTrigger.DropDownItems.Add(_miTriggerCopy);
            menu.Items.Add(miTrigger);

            ToolStripMenuItem miStyle = new ToolStripMenuItem("切换优化风格");
            _miStyleGeneral = new ToolStripMenuItem(AppConfig.StyleGeneral);
            _miStyleGeneral.Click += delegate { SwitchStyle(AppConfig.StyleGeneral); };
            _miStyleCoding = new ToolStripMenuItem(AppConfig.StyleCoding);
            _miStyleCoding.Click += delegate { SwitchStyle(AppConfig.StyleCoding); };
            _miStyleConcise = new ToolStripMenuItem(AppConfig.StyleConcise);
            _miStyleConcise.Click += delegate { SwitchStyle(AppConfig.StyleConcise); };
            miStyle.DropDownItems.Add(_miStyleGeneral);
            miStyle.DropDownItems.Add(_miStyleCoding);
            miStyle.DropDownItems.Add(_miStyleConcise);
            menu.Items.Add(miStyle);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miSettings = new ToolStripMenuItem("设置 API 与提示词...");
            miSettings.Click += delegate { OpenSettings(); };
            menu.Items.Add(miSettings);

            _miAutoStart = new ToolStripMenuItem("开机自动启动");
            _miAutoStart.Click += delegate
            {
                bool next = !AutoStartHelper.IsEnabled();
                AutoStartHelper.SetEnabled(next);
                RefreshMenuChecks();
            };
            menu.Items.Add(_miAutoStart);

            ToolStripMenuItem miOpenFolder = new ToolStripMenuItem("打开程序与配置目录");
            miOpenFolder.Click += delegate
            {
                try
                {
                    Process.Start("explorer.exe", AppDomain.CurrentDomain.BaseDirectory);
                }
                catch { }
            };
            menu.Items.Add(miOpenFolder);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miExit = new ToolStripMenuItem("退出 PromptSpark");
            miExit.Click += delegate { ExitThread(); };
            menu.Items.Add(miExit);

            return menu;
        }

        private void SwitchStyle(string style)
        {
            _config.ActiveStyle = style;
            _config.SystemPrompt = AppConfig.GetDefaultPrompt(style);
            _config.Save();
            RefreshMenuChecks();
            _trayIcon.ShowBalloonTip(1800, "PromptSpark", "已切换为：" + style, ToolTipIcon.None);
        }

        private void RefreshMenuChecks()
        {
            _miToggle.Checked = _config.Enabled;
            _miToggle.Text = _config.Enabled ? "运行中（点击暂停）" : "已暂停（点击恢复）";
            _miTriggerCtrlA.Checked = _config.TriggerOnCtrlA;
            _miCtrlAOnlyInput.Checked = _config.CtrlAOnlyInInputBox;
            _miCtrlAOnlyInput.Enabled = _config.TriggerOnCtrlA;
            _miTriggerCopy.Checked = _config.TriggerOnCopy;
            _miStyleGeneral.Checked = _config.ActiveStyle == AppConfig.StyleGeneral;
            _miStyleCoding.Checked = _config.ActiveStyle == AppConfig.StyleCoding;
            _miStyleConcise.Checked = _config.ActiveStyle == AppConfig.StyleConcise;
            _miAutoStart.Checked = AutoStartHelper.IsEnabled();
            _trayIcon.Text = string.Format("PromptSpark ({0}) - {1}",
                _config.Enabled ? "运行中" : "已暂停",
                _config.ActiveStyle);
        }

        private void OpenSettings()
        {
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.Activate();
                return;
            }
            _bubble.HideBubble();
            _settingsForm = new SettingsForm(_config, RefreshMenuChecks);
            _settingsForm.Icon = _appIcon;
            _settingsForm.Show();
            _settingsForm.Activate();
        }

        private void OnClipboardChanged(object sender, EventArgs e)
        {
            try
            {
                if (!_config.Enabled) return;
                if (DateTime.UtcNow < _suppressClipboardUntilUtc) return;

                IntPtr fg = NativeWin32.GetForegroundWindow();
                if (_settingsForm != null && !_settingsForm.IsDisposed && fg == _settingsForm.Handle)
                {
                    return;
                }
                if (_bubble.IsHandleCreated && fg == _bubble.Handle)
                {
                    return;
                }
                if (_bubble.CurrentState == BubbleState.Loading)
                {
                    return;
                }

                string text = TryReadClipboardText();
                if (string.IsNullOrWhiteSpace(text)) return;
                string trimmed = text.Trim();
                if (trimmed.Length < 2 || trimmed.Length > 20000) return;

                if (_lastSelfWrittenText != null && string.Equals(text, _lastSelfWrittenText, StringComparison.Ordinal))
                {
                    _lastSelfWrittenText = null;
                    return;
                }

                // If user pressed Ctrl+AA (bubble already open in lazy mode) and then pressed Ctrl+C out of habit,
                // seamlessly upgrade to direct text without hiding/repositioning the bubble.
                if (_pendingLazyCopy && _bubble.CurrentState == BubbleState.Ready && fg == _pendingSourceHwnd)
                {
                    _pendingSourceText = text;
                    _pendingLazyCopy = false;
                    return;
                }

                if (!_config.TriggerOnCopy) return;

                _pendingSourceText = text;
                _pendingLazyCopy = false;
                _pendingSourceHwnd = fg;

                Point cursorPos = NativeWin32.GetMousePosition();
                _bubble.ShowReady(cursorPos, _pendingSourceHwnd, _config.AutoHideMs);
            }
            catch (Exception ex)
            {
                CrashLogger.Log("OnClipboardChanged", ex);
            }
        }

        private async void OnOptimizeClicked(object sender, EventArgs e)
        {
            if (!_pendingLazyCopy && string.IsNullOrWhiteSpace(_pendingSourceText))
            {
                _bubble.HideBubble();
                return;
            }

            if (string.IsNullOrWhiteSpace(_config.ApiKey) && !IsLocalEndpoint(_config.ApiBaseUrl))
            {
                _bubble.HideBubble();
                OpenSettings();
                return;
            }

            CancelActiveRequest();
            _activeCts = new CancellationTokenSource();
            CancellationToken token = _activeCts.Token;

            bool needLazyCopy = _pendingLazyCopy;
            string inputSnapshot = _pendingSourceText;
            IntPtr targetHwnd = _pendingSourceHwnd;

            _bubble.ShowLoading();

            try
            {
                if (needLazyCopy)
                {
                    IntPtr fgNow = NativeWin32.GetForegroundWindow();
                    if (targetHwnd != IntPtr.Zero && fgNow != targetHwnd)
                    {
                        _bubble.ShowError("窗口已切换，请重新全选", 2000);
                        return;
                    }

                    inputSnapshot = await LazyCopySelectedTextAsync(token);
                    if (token.IsCancellationRequested) return;
                    if (string.IsNullOrWhiteSpace(inputSnapshot) || inputSnapshot.Trim().Length < 2)
                    {
                        _bubble.ShowError("未检测到选中文本", 2000);
                        return;
                    }
                    if (inputSnapshot.Length > 20000)
                    {
                        _bubble.ShowError("选中文本过长（超过 20000 字）", 2400);
                        return;
                    }
                }

                string optimized = await LlmClient.OptimizePromptAsync(_config, inputSnapshot, token);
                if (token.IsCancellationRequested) return;

                string clipErr;
                bool written = await TryWriteClipboardTextAsync(optimized, token);
                if (token.IsCancellationRequested) return;
                if (!written)
                {
                    clipErr = "无法写入系统剪贴板（当前占用者：" + NativeWin32.DescribeClipboardLocker() + "），请稍后重试。";
                    CrashLogger.LogMessage("WriteClipboardFailed: " + clipErr);
                    _lastErrorDetail = clipErr;
                    _bubble.ShowError("写入剪贴板失败", 3000);
                    return;
                }

                IntPtr currentFg = NativeWin32.GetForegroundWindow();
                bool sameWindow = targetHwnd != IntPtr.Zero && currentFg == targetHwnd;

                if (_config.AutoPaste && sameWindow)
                {
                    await Task.Delay(40);
                    NativeWin32.SendCtrlV();
                    _bubble.ShowSuccess("已替换 · Ctrl+Z 可撤销", 2000);
                }
                else
                {
                    _bubble.ShowSuccess("已优化并复制，按 Ctrl+V 粘贴", 2400);
                }
            }
            catch (OperationCanceledException)
            {
                _bubble.HideBubble();
            }
            catch (Exception ex)
            {
                _lastErrorDetail = ex.Message;
                _bubble.ShowError("失败：" + ex.Message, 3600);
            }
        }

        private async Task<string> LazyCopySelectedTextAsync(CancellationToken token)
        {
            uint beforeSeq = NativeWin32.GetClipboardSequenceNumber();
            _suppressClipboardUntilUtc = DateTime.UtcNow.AddMilliseconds(1000);

            NativeWin32.SendCtrlC();

            bool changed = false;
            for (int i = 0; i < 16; i++)
            {
                await Task.Delay(25, token);
                if (NativeWin32.GetClipboardSequenceNumber() != beforeSeq)
                {
                    changed = true;
                    break;
                }
            }

            if (!changed)
            {
                return null;
            }

            await Task.Delay(20, token);
            _suppressClipboardUntilUtc = DateTime.UtcNow.AddMilliseconds(400);
            return await TryReadClipboardTextAsync(token);
        }

        private void OnCancelClicked(object sender, EventArgs e)
        {
            CancelActiveRequest();
            _bubble.HideBubble();
        }

        private void OnErrorClicked(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(_lastErrorDetail))
            {
                DialogResult dr = MessageBox.Show(
                    "优化失败：\n" + _lastErrorDetail + "\n\n是否打开设置检查 API 配置？",
                    "PromptSpark",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (dr == DialogResult.Yes)
                {
                    OpenSettings();
                }
            }
        }

        private void CancelActiveRequest()
        {
            if (_activeCts != null)
            {
                try { _activeCts.Cancel(); } catch { }
                try { _activeCts.Dispose(); } catch { }
                _activeCts = null;
            }
        }

        private static bool IsLocalEndpoint(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            return url.IndexOf("localhost", StringComparison.OrdinalIgnoreCase) >= 0
                || url.IndexOf("127.0.0.1", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private string TryReadClipboardText()
        {
            IntPtr owner = _clipWindow != null ? _clipWindow.Handle : IntPtr.Zero;
            for (int i = 0; i < 6; i++)
            {
                string text;
                int err;
                if (NativeWin32.TryGetClipboardUnicodeText(owner, out text, out err))
                {
                    return text;
                }
                Thread.Sleep(20);
            }
            try
            {
                if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                {
                    return Clipboard.GetText(TextDataFormat.UnicodeText);
                }
            }
            catch { }
            return null;
        }

        private async Task<string> TryReadClipboardTextAsync(CancellationToken token)
        {
            IntPtr owner = _clipWindow != null ? _clipWindow.Handle : IntPtr.Zero;
            for (int i = 0; i < 14; i++)
            {
                string text;
                int err;
                if (NativeWin32.TryGetClipboardUnicodeText(owner, out text, out err))
                {
                    return text;
                }
                int delayMs = (i < 5) ? 20 : ((i < 10) ? 40 : 60);
                await Task.Delay(delayMs, token);
            }
            try
            {
                if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                {
                    return Clipboard.GetText(TextDataFormat.UnicodeText);
                }
            }
            catch { }
            return null;
        }

        private async Task<bool> TryWriteClipboardTextAsync(string text, CancellationToken token)
        {
            _suppressClipboardUntilUtc = DateTime.UtcNow.AddMilliseconds(1800);
            _lastSelfWrittenText = text;
            IntPtr owner = _clipWindow != null ? _clipWindow.Handle : IntPtr.Zero;
            int lastErr = 0;

            // Primary path: direct Win32 OpenClipboard + SetClipboardData(CF_UNICODETEXT)
            // Avoids WinForms OleSetClipboard / OleFlushClipboard transient CLIPBRD_E_CANT_OPEN failures,
            // and uses non-blocking async backoff so the UI message pump stays responsive.
            for (int i = 0; i < 20; i++)
            {
                if (NativeWin32.TrySetClipboardUnicodeText(owner, text, out lastErr))
                {
                    _suppressClipboardUntilUtc = DateTime.UtcNow.AddMilliseconds(700);
                    return true;
                }
                int delayMs = (i < 6) ? 20 : ((i < 13) ? 45 : 75);
                await Task.Delay(delayMs, token);
            }

            // Secondary fallback: WinForms OLE clipboard with built-in retry
            try
            {
                Clipboard.SetDataObject(text, true, 6, 40);
                _suppressClipboardUntilUtc = DateTime.UtcNow.AddMilliseconds(700);
                return true;
            }
            catch (Exception ex)
            {
                CrashLogger.LogMessage(string.Format("ClipboardWriteFallbackFailed: win32Err={0}, locker={1}, ex={2}",
                    lastErr, NativeWin32.DescribeClipboardLocker(), ex.Message));
            }
            return false;
        }

        private static Icon CreateSparkIcon()
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (LinearGradientBrush bg = new LinearGradientBrush(
                    new Rectangle(2, 2, 28, 28),
                    Color.FromArgb(48, 108, 250),
                    Color.FromArgb(118, 72, 238),
                    45f))
                {
                    g.FillEllipse(bg, 2, 2, 28, 28);
                }

                float cx = 16f, cy = 16f, r = 9.5f;
                PointF[] star = new PointF[]
                {
                    new PointF(cx, cy - r),
                    new PointF(cx + r * 0.28f, cy - r * 0.28f),
                    new PointF(cx + r, cy),
                    new PointF(cx + r * 0.28f, cy + r * 0.28f),
                    new PointF(cx, cy + r),
                    new PointF(cx - r * 0.28f, cy + r * 0.28f),
                    new PointF(cx - r, cy),
                    new PointF(cx - r * 0.28f, cy - r * 0.28f)
                };
                using (SolidBrush starBrush = new SolidBrush(Color.FromArgb(255, 224, 102)))
                {
                    g.FillPolygon(starBrush, star);
                }

                IntPtr hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
        }

        protected override void ExitThreadCore()
        {
            try { SystemEvents.PowerModeChanged -= OnPowerModeChanged; } catch { }
            CancelActiveRequest();
            if (_kbHook != IntPtr.Zero)
            {
                NativeWin32.UnhookWindowsHookEx(_kbHook);
                _kbHook = IntPtr.Zero;
            }
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _clipWindow.Dispose();
            _bubble.Dispose();
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.Dispose();
            }
            base.ExitThreadCore();
        }
    }
}
