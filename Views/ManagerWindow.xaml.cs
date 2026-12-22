using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DesktopPocket.Models;
using DesktopPocket.Services;

namespace DesktopPocket.Views
{
    public partial class ManagerWindow : Window
    {
        private List<ScanCandidate> _candidates = new List<ScanCandidate>();
        private bool _isInitializingTheme;
        public ObservableCollection<string> CategoryOptions { get; private set; }

        public ManagerWindow()
        {
            InitializeComponent();
            Title = string.Format("DesktopPocket {0} - 桌面收纳整理中心", PocketStorageService.GetAppVersionString());
            Icon = App.GetAppWindowIcon();
            CategoryOptions = new ObservableCollection<string>();
            InitThemeSelector();
            SyncAutoAbsorbCheckBox();
            SyncAutoStartCheckBox();
            RefreshCategoryOptions();
            RefreshScan();
        }

        private void InitThemeSelector()
        {
            _isInitializingTheme = true;
            string savedMode = PocketStorageService.LoadThemeMode();
            foreach (object obj in ThemeComboBox.Items)
            {
                ComboBoxItem item = obj as ComboBoxItem;
                if (item != null && string.Equals(item.Tag as string, savedMode, StringComparison.OrdinalIgnoreCase))
                {
                    ThemeComboBox.SelectedItem = item;
                    break;
                }
            }
            if (ThemeComboBox.SelectedItem == null && ThemeComboBox.Items.Count > 0)
            {
                ThemeComboBox.SelectedIndex = 0;
            }
            ApplyTheme(savedMode);
            _isInitializingTheme = false;
        }

        private void ThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializingTheme)
            {
                return;
            }
            ComboBoxItem item = ThemeComboBox.SelectedItem as ComboBoxItem;
            string mode = item != null ? (item.Tag as string) : "System";
            PocketStorageService.SaveThemeMode(mode);
            ApplyTheme(mode);
        }

        private void ApplyTheme(string mode)
        {
            bool useDark = false;
            if (string.Equals(mode, "Dark", StringComparison.OrdinalIgnoreCase))
            {
                useDark = true;
            }
            else if (string.Equals(mode, "Light", StringComparison.OrdinalIgnoreCase))
            {
                useDark = false;
            }
            else
            {
                useDark = PocketStorageService.IsSystemDarkTheme();
            }

            if (useDark)
            {
                SetBrushColor("WindowBgBrush", Color.FromRgb(17, 19, 24));
                SetBrushColor("SurfaceBgBrush", Color.FromRgb(27, 31, 39));
                SetBrushColor("CardBorderBrush", Color.FromRgb(45, 51, 64));
                SetBrushColor("TitleTextBrush", Color.FromRgb(243, 244, 246));
                SetBrushColor("SubTextBrush", Color.FromRgb(156, 163, 175));
                SetBrushColor("GridHeaderBgBrush", Color.FromRgb(37, 43, 54));
                SetBrushColor("GridAltRowBrush", Color.FromRgb(33, 38, 48));
                SetBrushColor("SecondaryBtnBgBrush", Color.FromRgb(38, 44, 54));
                SetBrushColor("SecondaryBtnBorderBrush", Color.FromRgb(59, 66, 82));

                RestoreAllButton.Background = new SolidColorBrush(Color.FromRgb(69, 26, 26));
                RestoreAllButton.Foreground = new SolidColorBrush(Color.FromRgb(254, 202, 202));
                RestoreAllButton.BorderBrush = new SolidColorBrush(Color.FromRgb(127, 29, 29));

                CheckUpdateButton.Background = new SolidColorBrush(Color.FromRgb(20, 51, 42));
                CheckUpdateButton.Foreground = new SolidColorBrush(Color.FromRgb(110, 231, 183));
                CheckUpdateButton.BorderBrush = new SolidColorBrush(Color.FromRgb(22, 101, 78));
            }
            else
            {
                SetBrushColor("WindowBgBrush", Color.FromRgb(245, 247, 251));
                SetBrushColor("SurfaceBgBrush", Color.FromRgb(255, 255, 255));
                SetBrushColor("CardBorderBrush", Color.FromRgb(229, 231, 235));
                SetBrushColor("TitleTextBrush", Color.FromRgb(17, 24, 39));
                SetBrushColor("SubTextBrush", Color.FromRgb(107, 114, 128));
                SetBrushColor("GridHeaderBgBrush", Color.FromRgb(243, 244, 246));
                SetBrushColor("GridAltRowBrush", Color.FromRgb(249, 250, 251));
                SetBrushColor("SecondaryBtnBgBrush", Color.FromRgb(255, 255, 255));
                SetBrushColor("SecondaryBtnBorderBrush", Color.FromRgb(209, 213, 219));

                RestoreAllButton.Background = new SolidColorBrush(Color.FromRgb(254, 242, 242));
                RestoreAllButton.Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28));
                RestoreAllButton.BorderBrush = new SolidColorBrush(Color.FromRgb(254, 202, 202));

                CheckUpdateButton.Background = new SolidColorBrush(Color.FromRgb(236, 253, 245));
                CheckUpdateButton.Foreground = new SolidColorBrush(Color.FromRgb(4, 120, 87));
                CheckUpdateButton.BorderBrush = new SolidColorBrush(Color.FromRgb(167, 243, 208));
            }
        }

        private void SetBrushColor(string key, Color color)
        {
            Resources[key] = new SolidColorBrush(color);
        }

        public void SyncAutoStartCheckBox()
        {
            AutoStartCheckBox.IsChecked = PocketStorageService.IsAutoStartEnabled();
        }

        private void RefreshCategoryOptions()
        {
            CategoryOptions.Clear();
            HashSet<string> added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (PocketGroup g in App.CurrentApp.Groups)
            {
                if (!string.IsNullOrWhiteSpace(g.Name) && added.Add(g.Name))
                {
                    CategoryOptions.Add(g.Name);
                }
            }

            List<string> customList = PocketStorageService.LoadCustomCategories();
            foreach (string def in customList)
            {
                if (!string.IsNullOrWhiteSpace(def) && added.Add(def))
                {
                    CategoryOptions.Add(def);
                }
            }
        }

        public void RefreshScan()
        {
            _candidates = ClassifierService.ScanDesktop();
            CandidatesGrid.ItemsSource = _candidates;
            EmptyStatePanel.Visibility = _candidates.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            SelectAllCheckBox.IsChecked = _candidates.Count > 0;
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            string adminTag = PocketStorageService.IsRunningAsAdministrator() ? "  |  管理员模式（系统限制桌面拖放）" : string.Empty;
            StatusText.Text = string.Format(
                "版本：{0}  |  当前桌面待整理项目：{1} 个  |  桌面收纳盒：{2} 个{3}",
                PocketStorageService.GetAppVersionString(),
                _candidates.Count,
                App.CurrentApp.Groups.Count,
                adminTag);
        }

        private void ScanButton_Click(object sender, RoutedEventArgs e)
        {
            RefreshCategoryOptions();
            RefreshScan();
        }

        private void SelectAllCheckBox_Click(object sender, RoutedEventArgs e)
        {
            bool target = SelectAllCheckBox.IsChecked == true;
            foreach (ScanCandidate c in _candidates)
            {
                c.IsSelected = target;
            }
            CandidatesGrid.Items.Refresh();
        }

        private void OrganizeButton_Click(object sender, RoutedEventArgs e)
        {
            int moved = 0;
            List<ScanCandidate> deniedCandidates = new List<ScanCandidate>();
            List<string> errors = new List<string>();

            foreach (ScanCandidate c in _candidates)
            {
                if (!c.IsSelected)
                {
                    continue;
                }

                string category = string.IsNullOrWhiteSpace(c.SuggestedCategory) ? "其他文件" : c.SuggestedCategory.Trim();
                try
                {
                    PocketGroup mergedGroup;
                    bool permissionDenied;
                    if (PocketStorageService.AbsorbDuplicateShortcut(c.FullPath, App.CurrentApp.Groups, out mergedGroup, out permissionDenied))
                    {
                        App.CurrentApp.RefreshCardForGroup(mergedGroup);
                        moved++;
                        continue;
                    }
                    if (permissionDenied)
                    {
                        deniedCandidates.Add(c);
                        continue;
                    }

                    PocketGroup group = App.CurrentApp.GetOrCreateGroup(category);
                    PocketItem added = PocketStorageService.AddPathToGroup(c.FullPath, group);
                    if (added != null)
                    {
                        moved++;
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    deniedCandidates.Add(c);
                }
                catch (Exception ex)
                {
                    errors.Add(string.Format("{0}: {1}", c.DisplayName, ex.Message));
                }
            }

            if (deniedCandidates.Count > 0 && !PocketStorageService.IsRunningAsAdministrator())
            {
                MessageBoxResult askElev = MessageBox.Show(
                    string.Format("有 {0} 个公共桌面项目需要一次管理员授权来完成移动（不会重启软件，也不影响桌面拖拽）。\n\n是否立即授权收纳？", deniedCandidates.Count),
                    "需要管理员授权",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (askElev == MessageBoxResult.Yes)
                {
                    List<string> sourcePathsToDelete = new List<string>();
                    List<PocketGroup> pendingGroups = new List<PocketGroup>();
                    List<PocketItem> pendingItems = new List<PocketItem>();
                    List<string> duplicatePathsToDelete = new List<string>();

                    foreach (ScanCandidate c in deniedCandidates)
                    {
                        PocketGroup existingGroup;
                        PocketItem existingItem = PocketStorageService.FindMatchingManagedShortcut(c.FullPath, App.CurrentApp.Groups, out existingGroup);
                        if (existingItem != null && existingGroup != null)
                        {
                            duplicatePathsToDelete.Add(c.FullPath);
                            continue;
                        }

                        try
                        {
                            string category = string.IsNullOrWhiteSpace(c.SuggestedCategory) ? "其他文件" : c.SuggestedCategory.Trim();
                            PocketGroup g = App.CurrentApp.GetOrCreateGroup(category);
                            PocketItem copied = PocketStorageService.CopyPathToVault(c.FullPath, g);
                            if (copied != null)
                            {
                                sourcePathsToDelete.Add(c.FullPath);
                                pendingGroups.Add(g);
                                pendingItems.Add(copied);
                            }
                        }
                        catch (Exception ex)
                        {
                            errors.Add(string.Format("{0}: {1}", c.DisplayName, ex.Message));
                        }
                    }

                    if (duplicatePathsToDelete.Count > 0)
                    {
                        List<PocketGroup> elevAffected;
                        moved += PocketStorageService.FinishAbsorbPublicShortcutsElevated(duplicatePathsToDelete, App.CurrentApp.Groups, out elevAffected);
                    }

                    if (sourcePathsToDelete.Count > 0)
                    {
                        PocketStorageService.DeletePathsElevated(sourcePathsToDelete);
                        for (int i = 0; i < sourcePathsToDelete.Count; i++)
                        {
                            string src = sourcePathsToDelete[i];
                            if (!System.IO.File.Exists(src) && !System.IO.Directory.Exists(src))
                            {
                                moved++;
                            }
                            else
                            {
                                pendingGroups[i].Items.Remove(pendingItems[i]);
                                try
                                {
                                    if (System.IO.File.Exists(pendingItems[i].StoredPath))
                                    {
                                        System.IO.File.Delete(pendingItems[i].StoredPath);
                                    }
                                    else if (System.IO.Directory.Exists(pendingItems[i].StoredPath))
                                    {
                                        System.IO.Directory.Delete(pendingItems[i].StoredPath, true);
                                    }
                                }
                                catch
                                {
                                }
                                errors.Add(string.Format("{0}: 未获管理员授权删除原文件", pendingItems[i].DisplayName));
                            }
                        }
                    }
                }
            }

            App.CurrentApp.SyncCardsAndSave();
            RefreshCategoryOptions();
            RefreshScan();

            if (errors.Count > 0)
            {
                MessageBox.Show(
                    string.Format("已收纳 {0} 个项目，但有 {1} 个项目未能移动：\n{2}",
                        moved,
                        errors.Count,
                        string.Join("\n", errors.ToArray())),
                    "部分完成",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            else if (moved > 0)
            {
                MessageBox.Show(
                    string.Format("成功将 {0} 个桌面项目收纳到桌面盒子中！\n现在可以在桌面卡片上直接看到图标并双击打开。", moved),
                    "收纳完成",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show("没有选中的可收纳项目。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void NewBoxButton_Click(object sender, RoutedEventArgs e)
        {
            string name = PocketCardWindow.PromptForName("新建收纳盒", "请输入新收纳盒名称：", "新建分组");
            if (!string.IsNullOrWhiteSpace(name))
            {
                App.CurrentApp.GetOrCreateGroup(name.Trim());
                App.CurrentApp.SyncCardsAndSave();
                RefreshCategoryOptions();
                UpdateStatus();
            }
        }

        private void CategoryManageButton_Click(object sender, RoutedEventArgs e)
        {
            CategoryManagerWindow dlg = new CategoryManagerWindow();
            dlg.Owner = this;
            dlg.ShowDialog();
            RefreshCategoryOptions();
            UpdateStatus();
        }

        private void RestoreAllButton_Click(object sender, RoutedEventArgs e)
        {
            if (App.CurrentApp.Groups.Count == 0)
            {
                MessageBox.Show("当前没有可还原的收纳盒。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            MessageBoxResult confirm = MessageBox.Show(
                "确定要将所有收纳盒里的图标和文件全部还原回桌面吗？",
                "确认一键还原",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm == MessageBoxResult.Yes)
            {
                int restored = App.CurrentApp.RestoreAllToDesktop();
                RefreshCategoryOptions();
                RefreshScan();
                MessageBox.Show(
                    string.Format("已还原 {0} 个项目回桌面。", restored),
                    "还原完成",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }

        public void SyncAutoAbsorbCheckBox()
        {
            AutoAbsorbCheckBox.IsChecked = PocketStorageService.LoadAutoAbsorbDuplicates();
        }

        private void AutoAbsorbCheckBox_Click(object sender, RoutedEventArgs e)
        {
            bool enabled = AutoAbsorbCheckBox.IsChecked == true;
            PocketStorageService.SaveAutoAbsorbDuplicates(enabled);
            App.CurrentApp.SyncAutoAbsorbUI();
            if (enabled)
            {
                App.CurrentApp.RunDuplicateSweep(true);
            }
        }

        private void AutoStartCheckBox_Click(object sender, RoutedEventArgs e)
        {
            bool enabled = AutoStartCheckBox.IsChecked == true;
            try
            {
                PocketStorageService.SetAutoStart(enabled);
                App.CurrentApp.SyncAutoStartUI();
            }
            catch (Exception ex)
            {
                MessageBox.Show("设置开机自启动失败：" + ex.Message, "DesktopPocket", MessageBoxButton.OK, MessageBoxImage.Warning);
                SyncAutoStartCheckBox();
            }
        }

        private void ShortcutButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                PocketStorageService.CreateOrUpdateDesktopShortcut(null);
                PocketStorageService.CreateOrUpdateStartMenuShortcut(null);
                MessageBox.Show("已在桌面和开始菜单创建/更新 DesktopPocket 快捷方式！", "DesktopPocket", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("创建快捷方式失败：" + ex.Message, "DesktopPocket", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void CheckUpdateButton_Click(object sender, RoutedEventArgs e)
        {
            App.CurrentApp.CheckUpdates(false);
        }
    }
}
