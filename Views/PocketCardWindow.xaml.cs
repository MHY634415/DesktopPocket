using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DesktopPocket.Models;
using DesktopPocket.Services;

namespace DesktopPocket.Views
{
    public partial class PocketCardWindow : Window
    {
        public static readonly DependencyProperty GridColumnsProperty =
            DependencyProperty.Register("GridColumns", typeof(int), typeof(PocketCardWindow), new PropertyMetadata(3));

        public static readonly DependencyProperty GridRowsProperty =
            DependencyProperty.Register("GridRows", typeof(int), typeof(PocketCardWindow), new PropertyMetadata(3));

        public int GridColumns
        {
            get { return (int)GetValue(GridColumnsProperty); }
            set { SetValue(GridColumnsProperty, value); }
        }

        public int GridRows
        {
            get { return (int)GetValue(GridRowsProperty); }
            set { SetValue(GridRowsProperty, value); }
        }

        private const int WM_DPICHANGED = 0x02E0;
        private HwndSource _hwndSource;

        private readonly PocketGroup _group;
        private Point _mouseDownPos;
        private bool _isMouseDown;
        private bool _isDraggingWindow;

        private string _resizeMode;
        private Point _resizeStartScreenPos;
        private double _resizeStartWidth;
        private double _resizeStartHeight;

        public PocketGroup Group
        {
            get { return _group; }
        }

        public PocketCardWindow(PocketGroup group)
        {
            InitializeComponent();
            _group = group;
            Width = group.Width >= 124 ? group.Width : 160;
            Height = group.Height >= 148 ? group.Height : 188;
            SourceInitialized += Window_SourceInitialized;
            if (_group.HasRelativePos)
            {
                ApplyResponsivePosition();
            }
            else
            {
                Left = group.X;
                Top = group.Y;
                ApplyResponsivePosition();
                UpdateRelativePositionFromCurrent();
            }
            RefreshView();
        }

        private void Window_SourceInitialized(object sender, EventArgs e)
        {
            _hwndSource = HwndSource.FromVisual(this) as HwndSource;
            if (_hwndSource != null)
            {
                _hwndSource.AddHook(WndProc);
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            if (_hwndSource != null)
            {
                _hwndSource.RemoveHook(WndProc);
                _hwndSource = null;
            }
            base.OnClosed(e);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_DPICHANGED)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    ApplyResponsivePosition();
                    App.CurrentApp.SaveState();
                }));
            }
            return IntPtr.Zero;
        }

        public void UpdateRelativePositionFromCurrent()
        {
            Rect work = SystemParameters.WorkArea;
            double availW = Math.Max(1.0, work.Width - Width);
            double availH = Math.Max(1.0, work.Height - Height);
            _group.RelativeX = Math.Max(0.0, Math.Min(1.0, (Left - work.Left) / availW));
            _group.RelativeY = Math.Max(0.0, Math.Min(1.0, (Top - work.Top) / availH));
            _group.HasRelativePos = true;
            _group.X = Left;
            _group.Y = Top;
        }

        public void ApplyResponsivePosition()
        {
            Rect work = SystemParameters.WorkArea;
            double availW = Math.Max(0.0, work.Width - Width);
            double availH = Math.Max(0.0, work.Height - Height);

            double targetX = _group.HasRelativePos ? (work.Left + _group.RelativeX * availW) : _group.X;
            double targetY = _group.HasRelativePos ? (work.Top + _group.RelativeY * availH) : _group.Y;

            double maxLeft = Math.Max(work.Left, work.Right - Width);
            double maxTop = Math.Max(work.Top, work.Bottom - Height);

            Left = Math.Max(work.Left, Math.Min(maxLeft, targetX));
            Top = Math.Max(work.Top, Math.Min(maxTop, targetY));
            _group.X = Left;
            _group.Y = Top;
        }

        public void MoveToPositionAndUpdateRelative(double x, double y)
        {
            Rect work = SystemParameters.WorkArea;
            double maxLeft = Math.Max(work.Left, work.Right - Width);
            double maxTop = Math.Max(work.Top, work.Bottom - Height);

            Left = Math.Max(work.Left, Math.Min(maxLeft, x));
            Top = Math.Max(work.Top, Math.Min(maxTop, y));
            UpdateRelativePositionFromCurrent();
        }

        private void UpdateGridCapacity()
        {
            int cols = Math.Max(2, (int)Math.Floor((Width - 32.0) / 40.0));
            int rows = Math.Max(2, (int)Math.Floor((Height - 66.0) / 40.0));
            GridColumns = cols;
            GridRows = rows;
        }

        public void RefreshView()
        {
            UpdateGridCapacity();
            LockPositionMenuItem.IsChecked = _group.IsLocked;
            GroupTitleText.MaxWidth = Math.Max(120, Width - 24);

            int count = _group.Items != null ? _group.Items.Count : 0;
            GroupTitleText.Text = string.Format("{0} ({1})", _group.Name, count);

            int capacity = GridColumns * GridRows;
            List<PocketItem> preview = new List<PocketItem>();
            if (_group.Items != null)
            {
                int limit = Math.Min(capacity, _group.Items.Count);
                for (int i = 0; i < limit; i++)
                {
                    preview.Add(_group.Items[i]);
                }
            }

            PreviewIconsControl.ItemsSource = preview;
            EmptyHintText.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ResizeGrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_group.IsLocked)
            {
                return;
            }

            if (sender == RightResizeGrip) _resizeMode = "Right";
            else if (sender == BottomResizeGrip) _resizeMode = "Bottom";
            else if (sender == CornerResizeGrip) _resizeMode = "Corner";
            else return;

            _resizeStartScreenPos = PointToScreen(e.GetPosition(this));
            _resizeStartWidth = Width;
            _resizeStartHeight = Height;
            Mouse.Capture((IInputElement)sender);
            e.Handled = true;
        }

        private void Window_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!string.IsNullOrEmpty(_resizeMode))
            {
                return;
            }
            _isMouseDown = true;
            _isDraggingWindow = false;
            _mouseDownPos = e.GetPosition(this);
        }

        private void Window_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!string.IsNullOrEmpty(_resizeMode) && e.LeftButton == MouseButtonState.Pressed)
            {
                Point currentScreen = PointToScreen(e.GetPosition(this));
                double dx = currentScreen.X - _resizeStartScreenPos.X;
                double dy = currentScreen.Y - _resizeStartScreenPos.Y;

                if (_resizeMode == "Right" || _resizeMode == "Corner")
                {
                    Width = Math.Max(MinWidth, Math.Min(MaxWidth, _resizeStartWidth + dx));
                }
                if (_resizeMode == "Bottom" || _resizeMode == "Corner")
                {
                    Height = Math.Max(MinHeight, Math.Min(MaxHeight, _resizeStartHeight + dy));
                }

                int oldCap = GridColumns * GridRows;
                UpdateGridCapacity();
                if (oldCap != GridColumns * GridRows)
                {
                    RefreshView();
                }
                return;
            }

            if (!_isMouseDown || e.LeftButton != MouseButtonState.Pressed || _group.IsLocked)
            {
                return;
            }

            Point current = e.GetPosition(this);
            Vector diff = current - _mouseDownPos;

            if (!_isDraggingWindow && (Math.Abs(diff.X) > 6 || Math.Abs(diff.Y) > 6))
            {
                _isDraggingWindow = true;
                try
                {
                    DragMove();
                }
                catch
                {
                }
                _isMouseDown = false;
                MoveToPositionAndUpdateRelative(Left, Top);
                App.CurrentApp.SaveState();
            }
        }

        private void Window_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!string.IsNullOrEmpty(_resizeMode))
            {
                _resizeMode = null;
                Mouse.Capture(null);
                _group.Width = Width;
                _group.Height = Height;
                MoveToPositionAndUpdateRelative(Left, Top);
                RefreshView();
                App.CurrentApp.SaveState();
                e.Handled = true;
                return;
            }

            if (_isMouseDown && !_isDraggingWindow)
            {
                _isMouseDown = false;
                OpenExpanded();
            }
            _isMouseDown = false;
            _isDraggingWindow = false;
        }

        public void OpenExpanded()
        {
            App.CurrentApp.ShowExpandedForGroup(this);
        }

        private void ApplyPresetSize(double width, double height)
        {
            Width = width;
            Height = height;
            _group.Width = width;
            _group.Height = height;
            MoveToPositionAndUpdateRelative(Left, Top);
            RefreshView();
            App.CurrentApp.SaveState();
        }

        private void MenuSize3x3_Click(object sender, RoutedEventArgs e) { ApplyPresetSize(160, 188); }
        private void MenuSize4x3_Click(object sender, RoutedEventArgs e) { ApplyPresetSize(200, 188); }
        private void MenuSize3x4_Click(object sender, RoutedEventArgs e) { ApplyPresetSize(160, 228); }
        private void MenuSize4x4_Click(object sender, RoutedEventArgs e) { ApplyPresetSize(200, 228); }
        private void MenuSize5x4_Click(object sender, RoutedEventArgs e) { ApplyPresetSize(240, 228); }

        private void Window_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(PocketExpandedWindow.DragFormatName))
            {
                e.Effects = DragDropEffects.Move;
                CardBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(96, 165, 250));
                CardBorder.BorderThickness = new Thickness(2.2);
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void Window_DragLeave(object sender, DragEventArgs e)
        {
            CardBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x48, 0xFF, 0xFF, 0xFF));
            CardBorder.BorderThickness = new Thickness(1.2);
        }

        private void Window_Drop(object sender, DragEventArgs e)
        {
            CardBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x48, 0xFF, 0xFF, 0xFF));
            CardBorder.BorderThickness = new Thickness(1.2);

            if (e.Data.GetDataPresent(PocketExpandedWindow.DragFormatName))
            {
                PocketDragData dragData = e.Data.GetData(PocketExpandedWindow.DragFormatName) as PocketDragData;
                if (dragData != null && dragData.Item != null && dragData.SourceGroup != null && dragData.SourceGroup.Id != _group.Id)
                {
                    dragData.SourceGroup.Items.Remove(dragData.Item);
                    _group.Items.Add(dragData.Item);
                    App.CurrentApp.RefreshCardForGroup(dragData.SourceGroup);
                    RefreshView();
                    App.CurrentApp.SaveState();
                }
                e.Handled = true;
                return;
            }

            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                return;
            }

            string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths == null || paths.Length == 0)
            {
                return;
            }

            foreach (string path in paths)
            {
                try
                {
                    PocketStorageService.AddPathToGroup(path, _group);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        string.Format("收纳失败：{0}\n{1}", path, ex.Message),
                        "DesktopPocket",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }
            }

            RefreshView();
            App.CurrentApp.SaveState();
        }

        private void MenuOpen_Click(object sender, RoutedEventArgs e)
        {
            OpenExpanded();
        }

        private void MenuLockPosition_Click(object sender, RoutedEventArgs e)
        {
            _group.IsLocked = LockPositionMenuItem.IsChecked;
            App.CurrentApp.SaveState();
        }

        private void MenuRename_Click(object sender, RoutedEventArgs e)
        {
            string newName = PromptForName("重命名收纳盒", "请输入新的收纳盒名称：", _group.Name);
            if (!string.IsNullOrWhiteSpace(newName))
            {
                _group.Name = newName.Trim();
                RefreshView();
                App.CurrentApp.SaveState();
            }
        }

        private void MenuManager_Click(object sender, RoutedEventArgs e)
        {
            App.CurrentApp.ShowManagerWindow();
        }

        private void MenuDissolve_Click(object sender, RoutedEventArgs e)
        {
            MessageBoxResult result = MessageBox.Show(
                string.Format("确定要解散“{0}”并将里面的图标/文件还原回桌面吗？", _group.Name),
                "确认还原",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                App.CurrentApp.DissolveGroup(_group);
            }
        }

        public static string PromptForName(string title, string prompt, string defaultValue)
        {
            Window dialog = new Window
            {
                Title = title,
                Width = 340,
                Height = 155,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.ToolWindow
            };

            System.Windows.Controls.StackPanel panel = new System.Windows.Controls.StackPanel
            {
                Margin = new Thickness(14)
            };

            panel.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = prompt,
                Margin = new Thickness(0, 0, 0, 8)
            });

            System.Windows.Controls.TextBox textBox = new System.Windows.Controls.TextBox
            {
                Text = defaultValue ?? string.Empty,
                Margin = new Thickness(0, 0, 0, 12),
                Padding = new Thickness(4)
            };
            textBox.SelectAll();
            panel.Children.Add(textBox);

            System.Windows.Controls.StackPanel btnPanel = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            System.Windows.Controls.Button okBtn = new System.Windows.Controls.Button
            {
                Content = "确定",
                Width = 72,
                IsDefault = true,
                Margin = new Thickness(0, 0, 8, 0)
            };
            okBtn.Click += delegate
            {
                dialog.DialogResult = true;
                dialog.Close();
            };

            System.Windows.Controls.Button cancelBtn = new System.Windows.Controls.Button
            {
                Content = "取消",
                Width = 72,
                IsCancel = true
            };

            btnPanel.Children.Add(okBtn);
            btnPanel.Children.Add(cancelBtn);
            panel.Children.Add(btnPanel);
            dialog.Content = panel;

            textBox.Focus();
            bool? res = dialog.ShowDialog();
            return res == true ? textBox.Text : null;
        }
    }
}
