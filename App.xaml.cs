using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopPocket.Models;
using DesktopPocket.Services;
using DesktopPocket.Views;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace DesktopPocket
{
    public partial class App : Application
    {
        private const string MutexName = @"Local\DesktopPocket_SingleInstance_Mutex";
        private const string WakeEventName = @"Local\DesktopPocket_ShowManager_Event";

        public static App CurrentApp
        {
            get { return (App)Current; }
        }

        public List<PocketGroup> Groups { get; private set; }
        private readonly Dictionary<string, PocketCardWindow> _cardWindows = new Dictionary<string, PocketCardWindow>();
        private PocketExpandedWindow _expandedWindow;
        private ManagerWindow _managerWindow;
        private UpdateWindow _updateWindow;
        private Forms.NotifyIcon _trayIcon;
        private Forms.ToolStripMenuItem _autoStartMenuItem;
        private Forms.ToolStripMenuItem _autoAbsorbMenuItem;
        private readonly List<FileSystemWatcher> _desktopWatchers = new List<FileSystemWatcher>();
        private bool _cardsVisible = true;
        private bool _hasShownPermissionBalloon;

        private Mutex _singleInstanceMutex;
        private EventWaitHandle _wakeEvent;
        private RegisteredWaitHandle _wakeWaitHandle;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            bool createdNew;
            _singleInstanceMutex = new Mutex(true, MutexName, out createdNew);

            bool isElevatedArg = false;
            bool shouldSweepOnStart = false;
            if (e.Args != null)
            {
                foreach (string arg in e.Args)
                {
                    if (string.Equals(arg, "--elevated", StringComparison.OrdinalIgnoreCase))
                    {
                        isElevatedArg = true;
                    }
                    else if (string.Equals(arg, "--sweep", StringComparison.OrdinalIgnoreCase))
                    {
                        shouldSweepOnStart = true;
                    }
                }
            }

            if (!createdNew)
            {
                if (isElevatedArg)
                {
                    if (_singleInstanceMutex.WaitOne(3000))
                    {
                        createdNew = true;
                    }
                }
            }

            if (!createdNew)
            {
                try
                {
                    using (EventWaitHandle existingEvent = EventWaitHandle.OpenExisting(WakeEventName))
                    {
                        existingEvent.Set();
                    }
                }
                catch
                {
                }
                Shutdown();
                return;
            }

            RegisterWakeListener();
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

            Groups = PocketStorageService.LoadGroups();
            InitTrayIcon();
            SyncCardsAndSave();
            InitDesktopWatchers();

            if (Groups.Count == 0)
            {
                ShowManagerWindow();
            }

            if (shouldSweepOnStart)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    RunDuplicateSweep(false);
                }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            }
            else if (PocketStorageService.LoadAutoAbsorbDuplicates())
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Thread.Sleep(1000);
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        RunDuplicateSweep(true);
                    }));
                });
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateCheckResult updateResult = PocketStorageService.CheckForUpdates(true);
                if (updateResult != null && updateResult.HasUpdate && !updateResult.SuppressedByPreference)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        ShowUpdateWindowIfNeeded(updateResult);
                    }));
                }
            });
        }

        private void RegisterWakeListener()
        {
            _wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);
            _wakeWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                _wakeEvent,
                delegate
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        SetCardsVisible(true);
                        ShowManagerWindow();
                    }));
                },
                null,
                -1,
                false);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            CleanupBeforeExit();
            base.OnExit(e);
        }

        private void CleanupBeforeExit()
        {
            try { SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; } catch { }
            DisposeDesktopWatchers();
            if (_wakeWaitHandle != null)
            {
                try { _wakeWaitHandle.Unregister(null); } catch { }
                _wakeWaitHandle = null;
            }
            if (_wakeEvent != null)
            {
                try { _wakeEvent.Close(); } catch { }
                _wakeEvent = null;
            }
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            if (_singleInstanceMutex != null)
            {
                try { _singleInstanceMutex.ReleaseMutex(); } catch { }
                try { _singleInstanceMutex.Dispose(); } catch { }
                _singleInstanceMutex = null;
            }
        }

        public static ImageSource GetAppWindowIcon()
        {
            try
            {
                Uri iconUri = new Uri("pack://application:,,,/Assets/app.ico", UriKind.Absolute);
                return BitmapFrame.Create(iconUri);
            }
            catch
            {
                return null;
            }
        }

        private Icon GetAppDrawingIcon()
        {
            try
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                Icon extracted = Icon.ExtractAssociatedIcon(exePath);
                if (extracted != null)
                {
                    return extracted;
                }
            }
            catch
            {
            }
            return SystemIcons.Application;
        }

        private void InitTrayIcon()
        {
            _trayIcon = new Forms.NotifyIcon();
            _trayIcon.Icon = GetAppDrawingIcon();
            _trayIcon.Text = string.Format("DesktopPocket {0} - 桌面手机式收纳盒", PocketStorageService.GetAppVersionString());
            _trayIcon.Visible = true;

            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
            menu.Items.Add("打开整理中心", null, delegate { ShowManagerWindow(); });
            menu.Items.Add("新建收纳盒", null, delegate
            {
                string name = PocketCardWindow.PromptForName("新建收纳盒", "请输入收纳盒名称：", "新分组");
                if (!string.IsNullOrWhiteSpace(name))
                {
                    GetOrCreateGroup(name.Trim());
                    SyncCardsAndSave();
                }
            });
            menu.Items.Add("更新桌面快捷方式", null, delegate
            {
                try
                {
                    PocketStorageService.CreateOrUpdateDesktopShortcut(null);
                    PocketStorageService.CreateOrUpdateStartMenuShortcut(null);
                    MessageBox.Show("已更新桌面和开始菜单快捷方式！", "DesktopPocket", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("创建快捷方式失败：" + ex.Message, "DesktopPocket", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            });
            menu.Items.Add("检查更新", null, delegate { CheckUpdates(false); });
            menu.Items.Add("更改安装位置...", null, delegate { ChangeInstallLocation(); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("显示全部收纳盒", null, delegate { SetCardsVisible(true); });
            menu.Items.Add("隐藏全部收纳盒", null, delegate { SetCardsVisible(false); });
            menu.Items.Add("归位所有收纳盒到当前屏幕", null, delegate { ResetAllCardPositionsToCurrentScreen(); });
            menu.Items.Add(new Forms.ToolStripSeparator());

            _autoAbsorbMenuItem = new Forms.ToolStripMenuItem("自动吸收桌面重复图标");
            _autoAbsorbMenuItem.Checked = PocketStorageService.LoadAutoAbsorbDuplicates();
            _autoAbsorbMenuItem.Click += delegate
            {
                bool target = !PocketStorageService.LoadAutoAbsorbDuplicates();
                PocketStorageService.SaveAutoAbsorbDuplicates(target);
                SyncAutoAbsorbUI();
                if (target)
                {
                    RunDuplicateSweep(true);
                }
            };
            menu.Items.Add(_autoAbsorbMenuItem);

            menu.Items.Add("立即清理桌面重复图标", null, delegate { RunDuplicateSweep(false); });
            menu.Items.Add(new Forms.ToolStripSeparator());

            _autoStartMenuItem = new Forms.ToolStripMenuItem("开机自启动");
            _autoStartMenuItem.Checked = PocketStorageService.IsAutoStartEnabled();
            _autoStartMenuItem.Click += delegate
            {
                bool target = !PocketStorageService.IsAutoStartEnabled();
                try
                {
                    PocketStorageService.SetAutoStart(target);
                    SyncAutoStartUI();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("设置开机自启动失败：" + ex.Message, "DesktopPocket", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            menu.Items.Add(_autoStartMenuItem);

            menu.Items.Add("一键还原桌面", null, delegate
            {
                MessageBoxResult res = MessageBox.Show(
                    "确定将所有收纳盒中的图标和文件还原回桌面吗？",
                    "确认还原",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (res == MessageBoxResult.Yes)
                {
                    RestoreAllToDesktop();
                }
            });
            menu.Items.Add("退出 DesktopPocket", null, delegate { Shutdown(); });

            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += delegate { ShowManagerWindow(); };
        }

        public void SyncAutoStartUI()
        {
            bool enabled = PocketStorageService.IsAutoStartEnabled();
            if (_autoStartMenuItem != null)
            {
                _autoStartMenuItem.Checked = enabled;
            }
            if (_managerWindow != null && _managerWindow.IsLoaded)
            {
                _managerWindow.SyncAutoStartCheckBox();
            }
        }

        public void SyncAutoAbsorbUI()
        {
            bool enabled = PocketStorageService.LoadAutoAbsorbDuplicates();
            if (_autoAbsorbMenuItem != null)
            {
                _autoAbsorbMenuItem.Checked = enabled;
            }
            if (_managerWindow != null && _managerWindow.IsLoaded)
            {
                _managerWindow.SyncAutoAbsorbCheckBox();
            }
        }

        private void InitDesktopWatchers()
        {
            DisposeDesktopWatchers();
            string[] dirs = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            };

            foreach (string dir in dirs)
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                {
                    continue;
                }

                try
                {
                    FileSystemWatcher watcher = new FileSystemWatcher(dir);
                    watcher.Filter = "*.*";
                    watcher.IncludeSubdirectories = false;
                    watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.CreationTime | NotifyFilters.LastWrite;
                    watcher.Created += OnDesktopFileChanged;
                    watcher.Renamed += OnDesktopFileRenamed;
                    watcher.EnableRaisingEvents = true;
                    _desktopWatchers.Add(watcher);
                }
                catch
                {
                }
            }
        }

        private void DisposeDesktopWatchers()
        {
            foreach (FileSystemWatcher watcher in _desktopWatchers)
            {
                try
                {
                    watcher.EnableRaisingEvents = false;
                    watcher.Created -= OnDesktopFileChanged;
                    watcher.Renamed -= OnDesktopFileRenamed;
                    watcher.Dispose();
                }
                catch
                {
                }
            }
            _desktopWatchers.Clear();
        }

        private void OnDesktopFileChanged(object sender, FileSystemEventArgs e)
        {
            ScheduleAbsorbCheck(e.FullPath);
        }

        private void OnDesktopFileRenamed(object sender, RenamedEventArgs e)
        {
            ScheduleAbsorbCheck(e.FullPath);
        }

        private void ScheduleAbsorbCheck(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath))
            {
                return;
            }
            string ext = (Path.GetExtension(fullPath) ?? string.Empty).ToLowerInvariant();
            if (ext != ".lnk" && ext != ".url")
            {
                return;
            }
            if (!PocketStorageService.LoadAutoAbsorbDuplicates() ||
                DateTime.UtcNow < PocketStorageService.SuppressAutoAbsorbUntilUtc)
            {
                return;
            }

            string capturedPath = fullPath;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Thread.Sleep(1500);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!PocketStorageService.LoadAutoAbsorbDuplicates() ||
                        DateTime.UtcNow < PocketStorageService.SuppressAutoAbsorbUntilUtc)
                    {
                        return;
                    }
                    PocketGroup affected;
                    bool permissionDenied;
                    if (PocketStorageService.AbsorbDuplicateShortcut(capturedPath, Groups, out affected, out permissionDenied))
                    {
                        RefreshCardForGroup(affected);
                        if (_expandedWindow != null && _expandedWindow.IsLoaded)
                        {
                            _expandedWindow.RefreshItems();
                        }
                        if (_managerWindow != null && _managerWindow.IsLoaded)
                        {
                            _managerWindow.RefreshScan();
                        }
                        SaveState();
                    }
                    else if (permissionDenied && !PocketStorageService.IsRunningAsAdministrator())
                    {
                        ShowPermissionBalloonOnce(new List<string> { capturedPath });
                    }
                }));
            });
        }

        private string FormatShortcutNames(List<string> paths)
        {
            List<string> names = new List<string>();
            if (paths != null)
            {
                int limit = Math.Min(6, paths.Count);
                for (int i = 0; i < limit; i++)
                {
                    names.Add(Path.GetFileNameWithoutExtension(paths[i]));
                }
                if (paths.Count > limit)
                {
                    names.Add(string.Format("等 {0} 个", paths.Count));
                }
            }
            return string.Join("、", names.ToArray());
        }

        private void ShowPermissionBalloonOnce(List<string> deniedPaths)
        {
            if (_hasShownPermissionBalloon || _trayIcon == null || deniedPaths == null || deniedPaths.Count == 0)
            {
                return;
            }
            _hasShownPermissionBalloon = true;
            try
            {
                string summary = FormatShortcutNames(deniedPaths);
                _trayIcon.ShowBalloonTip(
                    5000,
                    "发现公共桌面重复图标",
                    string.Format("检测到 {0} 需要管理员权限才能清理。右键托盘点击「立即清理桌面重复图标」即可一键提权清理。", summary),
                    Forms.ToolTipIcon.Info);
            }
            catch
            {
            }
        }

        public void RunDuplicateSweep(bool silent)
        {
            DuplicateSweepResult result = PocketStorageService.SweepDesktopDuplicatesDetailed(Groups);
            if (result.AbsorbedCount > 0)
            {
                foreach (PocketGroup g in result.AffectedGroups)
                {
                    RefreshCardForGroup(g);
                }
                if (_expandedWindow != null && _expandedWindow.IsLoaded)
                {
                    _expandedWindow.RefreshItems();
                }
                if (_managerWindow != null && _managerWindow.IsLoaded)
                {
                    _managerWindow.RefreshScan();
                }
                SaveState();
            }

            bool hasDenied = result.PermissionDeniedPaths != null && result.PermissionDeniedPaths.Count > 0;
            if (silent)
            {
                if (hasDenied && !PocketStorageService.IsRunningAsAdministrator())
                {
                    ShowPermissionBalloonOnce(result.PermissionDeniedPaths);
                }
                return;
            }

            if (hasDenied && !PocketStorageService.IsRunningAsAdministrator())
            {
                string names = FormatShortcutNames(result.PermissionDeniedPaths);
                string prefix = result.AbsorbedCount > 0
                    ? string.Format("已清理 {0} 个用户桌面重复图标。\n", result.AbsorbedCount)
                    : string.Empty;
                MessageBoxResult ask = MessageBox.Show(
                    string.Format("{0}检测到 {1} 个公共桌面重复快捷方式（{2}），需要一次管理员授权来删除公共桌面上的重复图标（不会重启软件，也不影响桌面拖拽）。\n\n是否立即授权清理？",
                        prefix,
                        result.PermissionDeniedPaths.Count,
                        names),
                    "需要管理员授权",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (ask == MessageBoxResult.Yes)
                {
                    List<PocketGroup> elevAffected;
                    int elevCount = PocketStorageService.FinishAbsorbPublicShortcutsElevated(result.PermissionDeniedPaths, Groups, out elevAffected);
                    if (elevCount > 0)
                    {
                        foreach (PocketGroup g in elevAffected)
                        {
                            RefreshCardForGroup(g);
                        }
                        if (_expandedWindow != null && _expandedWindow.IsLoaded)
                        {
                            _expandedWindow.RefreshItems();
                        }
                        if (_managerWindow != null && _managerWindow.IsLoaded)
                        {
                            _managerWindow.RefreshScan();
                        }
                        SaveState();
                        MessageBox.Show(
                            string.Format("已清理 {0} 个公共桌面重复快捷方式（已同步更新至对应收纳盒）。", elevCount),
                            "清理完成",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                    }
                    else
                    {
                        MessageBox.Show(
                            "未完成清理（可能已取消管理员授权）。",
                            "提示",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                    }
                }
                return;
            }

            if (result.AbsorbedCount > 0)
            {
                MessageBox.Show(
                    string.Format("已自动吸收并清理 {0} 个桌面重复快捷方式（已同步更新至对应收纳盒）。", result.AbsorbedCount),
                    "清理完成",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show(
                    "未检测到与收纳盒重复的桌面快捷方式。",
                    "检查完成",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }

        public void RestartAsAdministrator()
        {
            RestartAsAdministrator("--elevated");
        }

        public void RestartAsAdministrator(string arguments)
        {
            try
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                CleanupBeforeExit();
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = string.IsNullOrEmpty(arguments) ? "--elevated" : arguments,
                    Verb = "runas",
                    UseShellExecute = true
                };
                Process.Start(psi);
                Shutdown();
            }
            catch
            {
                RegisterWakeListener();
            }
        }

        public PocketGroup GetOrCreateGroup(string name)
        {
            foreach (PocketGroup g in Groups)
            {
                if (string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return g;
                }
            }

            Rect workArea = SystemParameters.WorkArea;
            int index = Groups.Count;
            int cols = 4;
            int col = index % cols;
            int row = index / cols;

            double x = workArea.Left + 40 + col * 176;
            double y = workArea.Top + 40 + row * 204;
            if (x + 160 > workArea.Right)
            {
                x = workArea.Left + 40;
            }
            if (y + 188 > workArea.Bottom)
            {
                y = workArea.Top + 40;
            }

            PocketGroup created = new PocketGroup
            {
                Name = name,
                X = x,
                Y = y
            };
            Groups.Add(created);
            return created;
        }

        public void SyncCardsAndSave()
        {
            HashSet<string> activeIds = new HashSet<string>();
            foreach (PocketGroup g in Groups)
            {
                activeIds.Add(g.Id);
                PocketCardWindow card;
                if (!_cardWindows.TryGetValue(g.Id, out card))
                {
                    card = new PocketCardWindow(g);
                    _cardWindows[g.Id] = card;
                    if (_cardsVisible)
                    {
                        card.Show();
                    }
                }
                else
                {
                    card.RefreshView();
                    if (_cardsVisible && !card.IsVisible)
                    {
                        card.Show();
                    }
                }
            }

            List<string> toRemove = new List<string>();
            foreach (KeyValuePair<string, PocketCardWindow> kv in _cardWindows)
            {
                if (!activeIds.Contains(kv.Key))
                {
                    kv.Value.Close();
                    toRemove.Add(kv.Key);
                }
            }
            foreach (string id in toRemove)
            {
                _cardWindows.Remove(id);
            }

            SaveState();
        }

        public void RefreshCardForGroup(PocketGroup group)
        {
            if (group == null)
            {
                return;
            }
            PocketCardWindow card;
            if (_cardWindows.TryGetValue(group.Id, out card))
            {
                card.RefreshView();
            }
        }

        public void SaveState()
        {
            PocketStorageService.SaveGroups(Groups);
        }

        public void SetCardsVisible(bool visible)
        {
            _cardsVisible = visible;
            foreach (PocketCardWindow card in _cardWindows.Values)
            {
                if (visible)
                {
                    card.Show();
                }
                else
                {
                    card.Hide();
                }
            }
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                foreach (PocketCardWindow card in _cardWindows.Values)
                {
                    card.ApplyResponsivePosition();
                }
                SaveState();
            }));
        }

        public void ResetAllCardPositionsToCurrentScreen()
        {
            SetCardsVisible(true);
            Rect workArea = SystemParameters.WorkArea;
            double cursorX = workArea.Left + 32;
            double cursorY = workArea.Top + 32;
            double rowMaxHeight = 0;

            foreach (PocketGroup g in Groups)
            {
                PocketCardWindow card;
                if (!_cardWindows.TryGetValue(g.Id, out card))
                {
                    continue;
                }

                if (cursorX + card.Width > workArea.Right - 16)
                {
                    cursorX = workArea.Left + 32;
                    cursorY += rowMaxHeight + 16;
                    rowMaxHeight = 0;
                }

                if (cursorY + card.Height > workArea.Bottom - 16)
                {
                    cursorY = workArea.Top + 32;
                }

                card.MoveToPositionAndUpdateRelative(cursorX, cursorY);
                cursorX += card.Width + 16;
                if (card.Height > rowMaxHeight)
                {
                    rowMaxHeight = card.Height;
                }
            }

            SaveState();
        }

        public void ShowExpandedForGroup(PocketCardWindow card)
        {
            if (_expandedWindow != null)
            {
                try
                {
                    _expandedWindow.Close();
                }
                catch
                {
                }
                _expandedWindow = null;
            }

            _expandedWindow = new PocketExpandedWindow(card);
            card.NotifyExpandedWindowState(true);
            _expandedWindow.Closed += delegate
            {
                _expandedWindow = null;
                card.NotifyExpandedWindowState(false);
            };
            _expandedWindow.Show();
            _expandedWindow.Activate();
        }

        public void ShowManagerWindow()
        {
            if (_managerWindow == null || !_managerWindow.IsLoaded)
            {
                _managerWindow = new ManagerWindow();
                _managerWindow.Closed += delegate
                {
                    _managerWindow = null;
                };
                _managerWindow.Show();
            }
            else
            {
                if (_managerWindow.WindowState == WindowState.Minimized)
                {
                    _managerWindow.WindowState = WindowState.Normal;
                }
                _managerWindow.RefreshScan();
                _managerWindow.Activate();
            }
        }

        public void CheckUpdates(bool isAutoCheck)
        {
            UpdateCheckResult result = PocketStorageService.CheckForUpdates(isAutoCheck);
            if (!result.HasUpdate)
            {
                if (!isAutoCheck)
                {
                    MessageBox.Show(
                        string.Format("当前已是最新版本 ({0})，无需更新。", PocketStorageService.GetAppVersionString()),
                        "检查更新",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
                return;
            }

            if (isAutoCheck && result.SuppressedByPreference)
            {
                return;
            }

            ShowUpdateWindowIfNeeded(result);
        }

        private void ShowUpdateWindowIfNeeded(UpdateCheckResult result)
        {
            if (_updateWindow == null || !_updateWindow.IsLoaded)
            {
                _updateWindow = new UpdateWindow(result);
                _updateWindow.Closed += delegate
                {
                    _updateWindow = null;
                };
                _updateWindow.Show();
                _updateWindow.Activate();
            }
            else
            {
                _updateWindow.Activate();
            }
        }

        public void ChangeInstallLocation()
        {
            using (Forms.FolderBrowserDialog dlg = new Forms.FolderBrowserDialog())
            {
                dlg.Description = "选择 DesktopPocket 的新安装位置（将自动迁移程序并更新快捷方式）";
                dlg.SelectedPath = PocketStorageService.GetEffectiveInstallDir();
                if (dlg.ShowDialog() != Forms.DialogResult.OK || string.IsNullOrWhiteSpace(dlg.SelectedPath))
                {
                    return;
                }

                string selected = dlg.SelectedPath.Trim();
                string root = System.IO.Path.GetPathRoot(selected);
                if (string.Equals(selected.TrimEnd('\\'), (root ?? string.Empty).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    selected = System.IO.Path.Combine(selected, "DesktopPocket");
                }

                string currentDir = PocketStorageService.GetEffectiveInstallDir();
                if (string.Equals(selected.TrimEnd('\\'), currentDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show("所选路径与当前安装位置相同。", "DesktopPocket", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                try
                {
                    string currentExe = Assembly.GetExecutingAssembly().Location;
                    PocketStorageService.LaunchSelfUpdateFromPackage(currentExe, false, selected);
                    Shutdown();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("迁移安装位置失败：" + ex.Message, "DesktopPocket", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        public void DissolveGroup(PocketGroup group)
        {
            if (group == null)
            {
                return;
            }

            PocketStorageService.SuppressAutoAbsorbUntilUtc = DateTime.UtcNow.AddSeconds(3);
            List<PocketItem> itemsToRestore = new List<PocketItem>(group.Items);
            Groups.Remove(group);

            foreach (PocketItem item in itemsToRestore)
            {
                try
                {
                    PocketStorageService.RestoreItemToDesktop(item);
                }
                catch
                {
                }
            }

            SyncCardsAndSave();
            if (_managerWindow != null && _managerWindow.IsLoaded)
            {
                _managerWindow.RefreshScan();
            }
        }

        public int RestoreAllToDesktop()
        {
            PocketStorageService.SuppressAutoAbsorbUntilUtc = DateTime.UtcNow.AddSeconds(3);
            if (_expandedWindow != null)
            {
                try { _expandedWindow.Close(); } catch { }
                _expandedWindow = null;
            }

            int count = PocketStorageService.RestoreAllToDesktop(Groups);
            SyncCardsAndSave();
            return count;
        }
    }
}
