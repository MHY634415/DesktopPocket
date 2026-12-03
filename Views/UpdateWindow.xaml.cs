using System;
using System.IO;
using System.Threading;
using System.Windows;
using DesktopPocket.Services;
using Forms = System.Windows.Forms;

namespace DesktopPocket.Views
{
    public partial class UpdateWindow : Window
    {
        private readonly UpdateCheckResult _checkResult;

        public UpdateWindow(UpdateCheckResult checkResult)
        {
            InitializeComponent();
            Icon = App.GetAppWindowIcon();
            _checkResult = checkResult;
            BindData();
        }

        private void BindData()
        {
            UpdateManifest manifest = _checkResult.Manifest;
            TitleText.Text = string.Format("发现新版本 v{0}", manifest.Version.Trim().TrimStart('v', 'V'));
            CurrentVersionText.Text = string.Format("当前版本 {0}", _checkResult.CurrentVersion);
            InstallPathBox.Text = PocketStorageService.GetEffectiveInstallDir();

            if (string.IsNullOrWhiteSpace(manifest.Summary))
            {
                SummaryText.Visibility = Visibility.Collapsed;
            }
            else
            {
                SummaryText.Text = manifest.Summary;
            }

            bool hasImprovements = manifest.Improvements != null && manifest.Improvements.Count > 0;
            ImprovementsHeader.Visibility = hasImprovements ? Visibility.Visible : Visibility.Collapsed;
            ImprovementsList.Visibility = hasImprovements ? Visibility.Visible : Visibility.Collapsed;
            ImprovementsList.ItemsSource = manifest.Improvements;

            bool hasFixes = manifest.Fixes != null && manifest.Fixes.Count > 0;
            FixesHeader.Visibility = hasFixes ? Visibility.Visible : Visibility.Collapsed;
            FixesList.Visibility = hasFixes ? Visibility.Visible : Visibility.Collapsed;
            FixesList.ItemsSource = manifest.Fixes;
        }

        private void BrowseInstallDirButton_Click(object sender, RoutedEventArgs e)
        {
            using (Forms.FolderBrowserDialog dlg = new Forms.FolderBrowserDialog())
            {
                dlg.Description = "选择 DesktopPocket 的安装位置";
                dlg.SelectedPath = InstallPathBox.Text;
                if (dlg.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                {
                    string selected = dlg.SelectedPath.Trim();
                    string root = Path.GetPathRoot(selected);
                    if (string.Equals(selected.TrimEnd('\\'), (root ?? string.Empty).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    {
                        selected = Path.Combine(selected, "DesktopPocket");
                    }
                    InstallPathBox.Text = selected;
                }
            }
        }

        private void InstallNowButton_Click(object sender, RoutedEventArgs e)
        {
            string targetDir = (InstallPathBox.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(targetDir))
            {
                targetDir = PocketStorageService.GetEffectiveInstallDir();
            }

            string pkgPath = _checkResult.Manifest.PackagePath;
            if (!PocketStorageService.IsHttpUrl(pkgPath))
            {
                try
                {
                    PocketStorageService.LaunchSelfUpdateFromPackage(pkgPath, false, targetDir);
                    Close();
                    Application.Current.Shutdown();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("启动更新失败：" + ex.Message, "DesktopPocket", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                return;
            }

            InstallNowBtn.IsEnabled = false;
            InstallNowBtn.Content = "正在下载...";

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string downloadedFile = PocketStorageService.DownloadUpdatePackage(pkgPath);
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            PocketStorageService.LaunchSelfUpdateFromPackage(downloadedFile, true, targetDir);
                            Close();
                            Application.Current.Shutdown();
                        }
                        catch (Exception ex)
                        {
                            InstallNowBtn.IsEnabled = true;
                            InstallNowBtn.Content = "立即安装";
                            MessageBox.Show("安装更新失败：" + ex.Message, "DesktopPocket", MessageBoxButton.OK, MessageBoxImage.Warning);
                        }
                    }));
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        InstallNowBtn.IsEnabled = true;
                        InstallNowBtn.Content = "立即安装";
                        MessageBox.Show("下载更新包失败：" + ex.Message, "DesktopPocket", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }));
                }
            });
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void DismissTodayButton_Click(object sender, RoutedEventArgs e)
        {
            PocketStorageService.DismissUpdateToday();
            Close();
        }

        private void SkipVersionButton_Click(object sender, RoutedEventArgs e)
        {
            if (_checkResult != null && _checkResult.Manifest != null)
            {
                PocketStorageService.SkipUpdateVersion(_checkResult.Manifest.Version);
            }
            Close();
        }
    }
}
