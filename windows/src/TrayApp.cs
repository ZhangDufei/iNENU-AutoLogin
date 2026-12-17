using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace INenuPortable
{
    public enum TrayVisualState
    {
        Idle,
        Working,
        Online,
        Warning
    }

    public class TrayApp : ApplicationContext
    {
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

        private readonly NotifyIcon _notifyIcon;
        private readonly ToolStripMenuItem _miStatus;
        private readonly ToolStripMenuItem _miAutoStart;
        private readonly System.Windows.Forms.Timer _pollTimer;
        private readonly SynchronizationContext _uiContext;
        private readonly WlanHelper _wlanHelper;
        private readonly EventWaitHandle _showSettingsEvent;
        private readonly Thread _ipcListenerThread;
        private readonly Dictionary<string, DateTime> _badBssids = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private AppConfig _config;
        private int _isCheckingFlag;
        private bool _pausedForManualAction;
        private DateTime _lastLoginAttemptUtc = DateTime.MinValue;
        private DateTime _lastSelfHealUtc = DateTime.MinValue;
        private int _consecutiveSelfHealsWithoutSuccess;
        private Icon _currentIcon;
        private TrayVisualState? _lastVisualState;
        private string _lastStatusText;
        private bool _settingsOpen;
        private volatile bool _exiting;

        public TrayApp(bool openSettingsOnStart, EventWaitHandle showSettingsEvent)
        {
            _showSettingsEvent = showSettingsEvent;
            _uiContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            _config = ConfigStore.Load();

            var menu = new ContextMenuStrip();
            _miStatus = new ToolStripMenuItem("状态：正在启动...") { Enabled = false };

            var miLoginNow = new ToolStripMenuItem("立即重新登录", null, (s, e) =>
            {
                _pausedForManualAction = false;
                _consecutiveSelfHealsWithoutSuccess = 0;
                TriggerCheckAsync("手动点击登录", true);
            });

            var miReconnectWifi = new ToolStripMenuItem("断开并重连校园网 Wi-Fi", null, (s, e) =>
            {
                TriggerManualReconnectWifiAsync();
            });

            var miSettings = new ToolStripMenuItem("修改账号和设置...", null, (s, e) => OpenSettingsDialog());

            var miOpenPortal = new ToolStripMenuItem("打开校园网登录页", null, (s, e) =>
            {
                try { Process.Start("http://" + _config.Gateway); } catch { }
            });

            var miOpenFolder = new ToolStripMenuItem("打开软件所在文件夹", null, (s, e) =>
            {
                try { Process.Start("explorer.exe", PortablePaths.DataDir); } catch { }
            });

            _miAutoStart = new ToolStripMenuItem("开机自动运行")
            {
                CheckOnClick = true,
                Checked = ConfigStore.IsAutoStartEnabled()
            };
            _miAutoStart.Click += (s, e) =>
            {
                try
                {
                    ConfigStore.SetAutoStart(_miAutoStart.Checked, PortablePaths.ExePath);
                }
                catch
                {
                    _miAutoStart.Checked = ConfigStore.IsAutoStartEnabled();
                }
            };

            var miExit = new ToolStripMenuItem("退出", null, (s, e) => ExitApplication());

            menu.Items.Add(_miStatus);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miLoginNow);
            menu.Items.Add(miReconnectWifi);
            menu.Items.Add(miSettings);
            menu.Items.Add(miOpenPortal);
            menu.Items.Add(miOpenFolder);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_miAutoStart);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miExit);

            _notifyIcon = new NotifyIcon
            {
                ContextMenuStrip = menu,
                Visible = true,
                Text = "iNENU 校园网自动登录"
            };
            _notifyIcon.DoubleClick += (s, e) => OpenSettingsDialog();
            UpdateVisual(TrayVisualState.Idle, "正在启动...");

            _wlanHelper = new WlanHelper();
            _wlanHelper.StartMonitoring(OnWlanEvent);
            NetworkChange.NetworkAddressChanged += OnNetworkChanged;
            NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailabilityChanged;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;

            _pollTimer = new System.Windows.Forms.Timer();
            _pollTimer.Interval = Math.Max(30, _config.CheckIntervalSeconds) * 1000;
            _pollTimer.Tick += (s, e) => TriggerCheckAsync("定时检查", false);
            _pollTimer.Start();

            _ipcListenerThread = new Thread(ListenForShowSettingsSignal)
            {
                IsBackground = true
            };
            _ipcListenerThread.Start();

            Logger.Info("软件已启动");

            if (openSettingsOnStart || !ConfigStore.HasCredentials(_config))
            {
                _uiContext.Post(_ => OpenSettingsDialog(), null);
            }
            else
            {
                TriggerCheckAsync("启动检查", false);
            }
        }

        private void ListenForShowSettingsSignal()
        {
            while (!_exiting)
            {
                try
                {
                    if (_showSettingsEvent != null && _showSettingsEvent.WaitOne(1000))
                    {
                        if (_exiting) break;
                        _uiContext.Post(_ => OpenSettingsDialog(), null);
                    }
                }
                catch
                {
                    break;
                }
            }
        }

        private void OnWlanEvent(string evtName)
        {
            if (_exiting) return;
            if (evtName == "CONNECTED")
            {
                ScheduleDelayedCheck(1500, "连上Wi-Fi");
                ScheduleDelayedCheck(4500, "连上Wi-Fi复查");
            }
            else if (evtName == "DISCONNECTED")
            {
                PostUi(() => UpdateVisual(TrayVisualState.Idle, "Wi-Fi 已断开，待机中"));
            }
        }

        private void OnNetworkChanged(object sender, EventArgs e)
        {
            if (!_exiting) ScheduleDelayedCheck(1800, "网络变化");
        }

        private void OnNetworkAvailabilityChanged(object sender, NetworkAvailabilityEventArgs e)
        {
            if (!_exiting && e.IsAvailable) ScheduleDelayedCheck(2000, "网络恢复");
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (!_exiting && e.Mode == PowerModes.Resume)
            {
                _consecutiveSelfHealsWithoutSuccess = 0;
                ScheduleDelayedCheck(3000, "电脑休眠唤醒");
            }
        }

        private void ScheduleDelayedCheck(int delayMs, string reason)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Thread.Sleep(delayMs);
                if (!_exiting) TriggerCheckAsync(reason, false);
            });
        }

        private void TriggerCheckAsync(string reason, bool force)
        {
            if (_exiting) return;
            if (!force && _pausedForManualAction) return;
            if (Interlocked.CompareExchange(ref _isCheckingFlag, 1, 0) != 0) return;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    PerformCheckAndLogin(reason, force);
                }
                catch (Exception ex)
                {
                    Logger.Error("检查过程出错: " + ex.Message);
                }
                finally
                {
                    Interlocked.Exchange(ref _isCheckingFlag, 0);
                }
            });
        }

        private void TriggerManualReconnectWifiAsync()
        {
            if (_exiting) return;
            if (Interlocked.CompareExchange(ref _isCheckingFlag, 1, 0) != 0) return;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    WlanStatus cur = WlanHelper.GetCurrentStatus();
                    HashSet<string> saved = WlanHelper.GetSavedProfileNames();
                    string target = ChooseSavedCampusProfile(_config, cur.Connected ? cur.Ssid : "", saved, GetActiveBlacklist(), false);
                    if (string.IsNullOrEmpty(target))
                    {
                        PostUi(() => ShowBalloon("无法自动重连 Wi-Fi", "请先在 Windows 右下角手动连过一次校园网 Wi-Fi。", ToolTipIcon.Warning));
                        return;
                    }

                    Logger.Info("手动重连 Wi-Fi：" + target);
                    PostUi(() => UpdateVisual(TrayVisualState.Working, "正在重连 " + target + "..."));
                    WlanHelper.ReconnectSafely(target, GetActiveBlacklist());
                    _consecutiveSelfHealsWithoutSuccess = 0;
                    _lastSelfHealUtc = DateTime.UtcNow;
                    ScheduleDelayedCheck(4500, "手动重连后检查");
                }
                finally
                {
                    Interlocked.Exchange(ref _isCheckingFlag, 0);
                }
            });
        }

        private void PerformCheckAndLogin(string reason, bool force)
        {
            AppConfig cfg = _config;
            WlanStatus wlan = WlanHelper.GetCurrentStatus();

            if (!wlan.Connected || string.IsNullOrEmpty(wlan.Ssid))
            {
                PostUi(() => UpdateVisual(TrayVisualState.Idle, "未连接 Wi-Fi，待机中"));
                return;
            }

            bool isTargetSsid = cfg.TargetSsids.Any(
                s => string.Equals(s, wlan.Ssid, StringComparison.OrdinalIgnoreCase));

            if (!isTargetSsid)
            {
                PostUi(() => UpdateVisual(TrayVisualState.Idle, "当前连着「" + wlan.Ssid + "」，非校园网"));
                return;
            }

            string password = ConfigStore.DecryptPassword(cfg.EncryptedPassword);
            if (string.IsNullOrWhiteSpace(cfg.Username) || string.IsNullOrEmpty(password))
            {
                PostUi(() => UpdateVisual(TrayVisualState.Warning, "还没填写校园网账号密码"));
                return;
            }

            var client = new SrunClient(cfg.Gateway);
            OnlineInfo online = client.CheckOnline();

            if (!online.GatewayReachable)
            {
                HandleUnreachableGateway(cfg, wlan, client, reason, force);
                return;
            }

            // Gateway responded normally -> reset self-heal guard counter
            _consecutiveSelfHealsWithoutSuccess = 0;

            if (online.IsOnline)
            {
                PostUi(() => UpdateVisual(TrayVisualState.Online, "已联网（" + wlan.Ssid + "）"));
                return;
            }

            TimeSpan sinceLast = DateTime.UtcNow - _lastLoginAttemptUtc;
            if (!force && sinceLast.TotalSeconds < 15) return;

            _lastLoginAttemptUtc = DateTime.UtcNow;
            Logger.Info("检测到未登录，正在自动登录 " + wlan.Ssid + "...");
            PostUi(() => UpdateVisual(TrayVisualState.Working, "正在自动登录（" + wlan.Ssid + "）..."));

            LoginResult res = client.Login(cfg.Username, password, cfg.EnableMacAuth);

            if (res.Success)
            {
                _pausedForManualAction = false;
                Logger.Info("校园网自动登录成功（" + wlan.Ssid + "）");
                PostUi(() =>
                {
                    UpdateVisual(TrayVisualState.Online, "已联网（" + wlan.Ssid + "）");
                    if (!res.AlreadyOnline && cfg.NotifyOnReconnect)
                    {
                        ShowBalloon("校园网已自动连上", "已通过「" + wlan.Ssid + "」自动完成登录，可以正常上网了。", ToolTipIcon.Info);
                    }
                });
            }
            else if (res.RequiresManualAction)
            {
                _pausedForManualAction = true;
                Logger.Warn("暂停自动登录：" + res.Message);
                PostUi(() =>
                {
                    UpdateVisual(TrayVisualState.Warning, "已暂停：" + res.Message);
                    ShowBalloon("需要你手动处理一下", res.Message, ToolTipIcon.Warning);
                });
            }
            else
            {
                Logger.Warn("登录暂未成功：" + res.Message);
                PostUi(() => UpdateVisual(TrayVisualState.Warning, "登录失败，稍后会自动重试"));
            }
        }

        /// <summary>
        /// Ultra-conservative Wi-Fi self-heal:
        /// 1. Only runs if enabled and not right after initial connect.
        /// 2. Requires 3 consecutive gateway failures (~18s) AND real internet probe ALSO failing.
        /// 3. Only reconnects to a Wi-Fi profile that already exists on this PC.
        /// 4. Enforces 5-minute cooldown and max 2 consecutive attempts without recovery.
        /// </summary>
        private void HandleUnreachableGateway(AppConfig cfg, WlanStatus wlan, SrunClient client, string reason, bool force)
        {
            PostUi(() => UpdateVisual(TrayVisualState.Warning, "暂时连不上校园网，正在确认..."));

            if (!cfg.EnableSelfHeal) return;
            if (!force && reason == "连上Wi-Fi") return;

            // Step 1: confirm 3 consecutive gateway failures over ~18s
            for (int probe = 2; probe <= 3; probe++)
            {
                Thread.Sleep(6000);
                if (_exiting) return;

                WlanStatus recheckWlan = WlanHelper.GetCurrentStatus();
                if (!recheckWlan.Connected || !string.Equals(recheckWlan.Ssid, wlan.Ssid, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                OnlineInfo probeInfo = client.CheckOnline();
                if (probeInfo.GatewayReachable)
                {
                    _consecutiveSelfHealsWithoutSuccess = 0;
                    if (probeInfo.IsOnline)
                    {
                        PostUi(() => UpdateVisual(TrayVisualState.Online, "已联网（" + recheckWlan.Ssid + "）"));
                    }
                    else
                    {
                        ScheduleDelayedCheck(500, "网络恢复后登录");
                    }
                    return;
                }
            }

            // Step 2: double-check if internet is actually working (e.g. wired/VPN/other subnet)
            if (client.IsInternetWorking())
            {
                PostUi(() => UpdateVisual(TrayVisualState.Online, "网络正常（" + wlan.Ssid + "）"));
                return;
            }

            // Step 3: enforce safety limits (max 2 consecutive attempts, 5-minute cooldown)
            if (!force && _consecutiveSelfHealsWithoutSuccess >= 2)
            {
                PostUi(() => UpdateVisual(TrayVisualState.Warning, "多次重连仍无网，请检查校园网是否故障"));
                return;
            }

            TimeSpan sinceHeal = DateTime.UtcNow - _lastSelfHealUtc;
            if (!force && sinceHeal.TotalSeconds < 300)
            {
                return;
            }

            // Step 4: only pick a campus Wi-Fi that is ACTUALLY saved on this classmate's computer
            HashSet<string> savedProfiles = WlanHelper.GetSavedProfileNames();
            if (!string.IsNullOrEmpty(wlan.Bssid))
            {
                _badBssids[wlan.Bssid] = DateTime.UtcNow.AddMinutes(30);
            }
            HashSet<string> activeBlacklist = GetActiveBlacklist();

            string targetSsid = ChooseSavedCampusProfile(cfg, wlan.Ssid, savedProfiles, activeBlacklist, true);
            if (string.IsNullOrEmpty(targetSsid))
            {
                return;
            }

            _lastSelfHealUtc = DateTime.UtcNow;
            _consecutiveSelfHealsWithoutSuccess++;

            Logger.Warn("检测到连着「" + wlan.Ssid + "」但完全没网，自动断开并重连「" + targetSsid + "」");
            PostUi(() => UpdateVisual(TrayVisualState.Working, "检测到假连断网，正在自动重连 " + targetSsid + "..."));

            WlanHelper.ReconnectSafely(targetSsid, activeBlacklist);

            if (cfg.NotifyOnReconnect)
            {
                PostUi(() => ShowBalloon(
                    "已自动重连校园网",
                    "刚才连着「" + wlan.Ssid + "」但上不了网，已自动帮你断开重连「" + targetSsid + "」。",
                    ToolTipIcon.Info));
            }

            ScheduleDelayedCheck(5000, "自动重连后检查");
        }

        private HashSet<string> GetActiveBlacklist()
        {
            DateTime now = DateTime.UtcNow;
            var expired = _badBssids.Where(kv => kv.Value <= now).Select(kv => kv.Key).ToList();
            foreach (string key in expired) _badBssids.Remove(key);
            return new HashSet<string>(_badBssids.Keys, StringComparer.OrdinalIgnoreCase);
        }

        private static string ChooseSavedCampusProfile(
            AppConfig cfg,
            string currentSsid,
            HashSet<string> savedProfiles,
            HashSet<string> blacklist,
            bool avoidCurrentIfBroken)
        {
            var savedCampus = cfg.TargetSsids
                .Where(s => savedProfiles.Contains(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (savedCampus.Count == 0)
            {
                return savedProfiles.Contains(currentSsid) ? currentSsid : "";
            }

            // Prefer a saved campus SSID that has a healthy strong Wi-Fi 6 AP available
            foreach (string ssid in savedCampus)
            {
                var cands = WlanHelper.GetCachedBssCandidates(ssid);
                if (cands.Any(c => c.IsWifi6OrHigher && c.LinkQuality >= 50 && !blacklist.Contains(c.Bssid)))
                {
                    return ssid;
                }
            }

            if (avoidCurrentIfBroken)
            {
                string alt = savedCampus.FirstOrDefault(s => !string.Equals(s, currentSsid, StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrEmpty(alt)) return alt;
            }

            return savedCampus[0];
        }

        private void OpenSettingsDialog()
        {
            if (_settingsOpen) return;
            _settingsOpen = true;
            try
            {
                string detectedUser = "";
                if (string.IsNullOrWhiteSpace(_config.Username))
                {
                    try
                    {
                        var info = new SrunClient(_config.Gateway).CheckOnline();
                        if (info.IsOnline && !string.IsNullOrWhiteSpace(info.UserName))
                        {
                            detectedUser = info.UserName;
                        }
                    }
                    catch { }
                }

                using (var form = new SettingsForm(_config, detectedUser, _currentIcon))
                {
                    if (form.ShowDialog() == DialogResult.OK && form.ResultConfig != null)
                    {
                        _config = form.ResultConfig;
                        ConfigStore.Save(_config);
                        _pollTimer.Interval = Math.Max(30, _config.CheckIntervalSeconds) * 1000;
                        _pausedForManualAction = false;
                        _consecutiveSelfHealsWithoutSuccess = 0;

                        try
                        {
                            ConfigStore.SetAutoStart(form.AutoStartRequested, PortablePaths.ExePath);
                            _miAutoStart.Checked = ConfigStore.IsAutoStartEnabled();
                        }
                        catch { }

                        Logger.Info("已保存账号和设置");
                        TriggerCheckAsync("保存设置后检查", true);
                    }
                }
            }
            finally
            {
                _settingsOpen = false;
            }
        }

        private void PostUi(Action action)
        {
            if (_exiting) return;
            try
            {
                _uiContext.Post(_ => { if (!_exiting) action(); }, null);
            }
            catch { }
        }

        private void UpdateVisual(TrayVisualState state, string statusText)
        {
            bool stateChanged = !_lastVisualState.HasValue || _lastVisualState.Value != state;
            bool textChanged = !string.Equals(_lastStatusText, statusText, StringComparison.Ordinal);

            if (!stateChanged && !textChanged) return;

            if (textChanged)
            {
                _lastStatusText = statusText;
                _miStatus.Text = "状态：" + statusText;
                string tooltip = "iNENU 校园网\n" + statusText;
                if (tooltip.Length > 63) tooltip = tooltip.Substring(0, 60) + "...";
                _notifyIcon.Text = tooltip;
            }

            if (stateChanged)
            {
                _lastVisualState = state;
                Icon newIcon = CreateStateIcon(state);
                Icon oldIcon = _currentIcon;
                _notifyIcon.Icon = newIcon;
                _currentIcon = newIcon;
                if (oldIcon != null) oldIcon.Dispose();
            }
        }

        private void ShowBalloon(string title, string text, ToolTipIcon icon)
        {
            try { _notifyIcon.ShowBalloonTip(4000, title, text, icon); } catch { }
        }

        private static Icon CreateStateIcon(TrayVisualState state)
        {
            Color bg;
            switch (state)
            {
                case TrayVisualState.Online:  bg = Color.FromArgb(46, 160, 67); break;
                case TrayVisualState.Working: bg = Color.FromArgb(24, 118, 210); break;
                case TrayVisualState.Warning: bg = Color.FromArgb(217, 58, 58); break;
                default:                      bg = Color.FromArgb(120, 128, 138); break;
            }

            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var bgBrush = new SolidBrush(bg))
                {
                    g.FillEllipse(bgBrush, 1, 1, 30, 30);
                }

                using (var pen = new Pen(Color.White, 2.6f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawArc(pen, 6, 8, 20, 20, 225, 90);
                    g.DrawArc(pen, 10, 12, 12, 12, 225, 90);
                }
                using (var dotBrush = new SolidBrush(Color.White))
                {
                    g.FillEllipse(dotBrush, 14, 20, 4, 4);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon tmp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)tmp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        private void ExitApplication()
        {
            _exiting = true;
            try { _pollTimer.Stop(); _pollTimer.Dispose(); } catch { }
            try { NetworkChange.NetworkAddressChanged -= OnNetworkChanged; } catch { }
            try { NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged; } catch { }
            try { SystemEvents.PowerModeChanged -= OnPowerModeChanged; } catch { }
            try { _wlanHelper.Dispose(); } catch { }
            try { _notifyIcon.Visible = false; _notifyIcon.Dispose(); } catch { }
            if (_currentIcon != null) { try { _currentIcon.Dispose(); } catch { } }
            Logger.Info("软件已退出");
            ExitThread();
        }
    }
}
