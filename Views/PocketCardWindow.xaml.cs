using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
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
        private const uint MONITOR_DEFAULTTONEAREST = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        private HwndSource _hwndSource;

        private readonly PocketGroup _group;
        private Point _mouseDownPos;
        private bool _isMouseDown;
        private bool _isDraggingWindow;

        private const double CardMinWidth = 124;
        private const double CardMinHeight = 148;
        private const double StripThickness = 12;
        private const double StripLength = 84;

        private string _resizeMode;
        private Point _resizeStartScreenPos;
        private double _resizeStartWidth;
        private double _resizeStartHeight;

        private bool _isHiddenToEdge;
        private bool _isContextMenuOpen;
        private bool _isExpandedOpen;
        private double _anchorX;
        private double _anchorY;
        private readonly DispatcherTimer _autoHideTimer;
        private readonly DispatcherTimer _hoverExpandTimer;

        public PocketGroup Group
        {
            get { return _group; }
        }

        public PocketCardWindow(PocketGroup group)
        {
            InitializeComponent();
            _group = group;
            if (string.IsNullOrEmpty(_group.DockEdge))
            {
                _group.DockEdge = "Right";
            }

            _autoHideTimer = new DispatcherTimer();
            _autoHideTimer.Interval = TimeSpan.FromMilliseconds(800);
            _autoHideTimer.Tick += AutoHideTimer_Tick;

            _hoverExpandTimer = new DispatcherTimer();
            _hoverExpandTimer.Interval = TimeSpan.FromMilliseconds(150);
            _hoverExpandTimer.Tick += HoverExpandTimer_Tick;

            Width = GetNormalWidth();
            Height = GetNormalHeight();
            _anchorX = group.X;
            _anchorY = group.Y;
            SourceInitialized += Window_SourceInitialized;

            Rect initWork = GetCurrentWorkAreaInDips();
            if (_group.HasRelativePos)
            {
                SyncAnchorFromRelative(initWork);
            }
            else
            {
                Left = group.X;
                Top = group.Y;
                double maxL = Math.Max(initWork.Left, initWork.Right - Width);
                double maxT = Math.Max(initWork.Top, initWork.Bottom - Height);
                Left = Clamp(Left, initWork.Left, maxL);
                Top = Clamp(Top, initWork.Top, maxT);
                _anchorX = Left;
                _anchorY = Top;
                UpdateRelativePositionFromCurrent();
            }

            Topmost = false;
            if (_group.AutoHide)
            {
                CollapseToEdge();
            }
            else
            {
                ApplyResponsivePosition();
            }

            RefreshView();
        }

        private Rect GetCurrentWorkAreaInDips()
        {
            try
            {
                PresentationSource source = PresentationSource.FromVisual(this);
                if (source != null && source.CompositionTarget != null)
                {
                    IntPtr hwnd = new WindowInteropHelper(this).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                        if (monitor != IntPtr.Zero)
                        {
                            MONITORINFO mi = new MONITORINFO();
                            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                            if (GetMonitorInfo(monitor, ref mi))
                            {
                                Matrix m = source.CompositionTarget.TransformFromDevice;
                                Point tl = m.Transform(new Point(mi.rcWork.Left, mi.rcWork.Top));
                                Point br = m.Transform(new Point(mi.rcWork.Right, mi.rcWork.Bottom));
                                double w = Math.Max(100, br.X - tl.X);
                                double h = Math.Max(100, br.Y - tl.Y);
                                return new Rect(tl.X, tl.Y, w, h);
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            return SystemParameters.WorkArea;
        }

        private void SyncAnchorFromRelative(Rect work)
        {
            if (!_group.HasRelativePos)
            {
                return;
            }
            double normalW = GetNormalWidth();
            double normalH = GetNormalHeight();
            double availW = Math.Max(0.0, work.Width - normalW);
            double availH = Math.Max(0.0, work.Height - normalH);
            _anchorX = work.Left + Clamp(_group.RelativeX, 0.0, 1.0) * availW;
            _anchorY = work.Top + Clamp(_group.RelativeY, 0.0, 1.0) * availH;
        }

        private double GetNormalWidth()
        {
            return _group.Width >= CardMinWidth ? _group.Width : 160;
        }

        private double GetNormalHeight()
        {
            return _group.Height >= CardMinHeight ? _group.Height : 188;
        }

        private string NormalizedDockEdge()
        {
            if (string.Equals(_group.DockEdge, "Left", StringComparison.OrdinalIgnoreCase)) return "Left";
            if (string.Equals(_group.DockEdge, "Top", StringComparison.OrdinalIgnoreCase)) return "Top";
            return "Right";
        }

        private void AutoHideTimer_Tick(object sender, EventArgs e)
        {
            _autoHideTimer.Stop();
            if (_group.AutoHide &&
                !_isHiddenToEdge &&
                !IsMouseOver &&
                !_isContextMenuOpen &&
                !_isExpandedOpen &&
                !_isDraggingWindow &&
                string.IsNullOrEmpty(_resizeMode))
            {
                CollapseToEdge();
            }
        }

        public void CollapseToEdge()
        {
            if (!_group.AutoHide)
            {
                return;
            }

            _autoHideTimer.Stop();
            _hoverExpandTimer.Stop();
            _isHiddenToEdge = true;
            Topmost = false;
            CardRoot.Visibility = Visibility.Collapsed;
            PeekStrip.Visibility = Visibility.Visible;

            int count = _group.Items != null ? _group.Items.Count : 0;
            PeekStrip.ToolTip = string.Format("{0} ({1}) - 移入显示", _group.Name, count);

            Rect work = GetCurrentWorkAreaInDips();
            SyncAnchorFromRelative(work);
            string edge = NormalizedDockEdge();
            if (edge == "Left")
            {
                Width = StripThickness;
                Height = StripLength;
                Left = work.Left;
                Top = Clamp(_anchorY, work.Top + 8, Math.Max(work.Top + 8, work.Bottom - StripLength - 8));
                PeekIndicator.Width = 3;
                PeekIndicator.Height = 36;
            }
            else if (edge == "Top")
            {
                Width = StripLength;
                Height = StripThickness;
                Top = work.Top;
                Left = Clamp(_anchorX, work.Left + 8, Math.Max(work.Left + 8, work.Right - StripLength - 8));
                PeekIndicator.Width = 36;
                PeekIndicator.Height = 3;
            }
            else
            {
                Width = StripThickness;
                Height = StripLength;
                Left = work.Right - StripThickness;
                Top = Clamp(_anchorY, work.Top + 8, Math.Max(work.Top + 8, work.Bottom - StripLength - 8));
                PeekIndicator.Width = 3;
                PeekIndicator.Height = 36;
            }
        }

        public void ExpandFromEdge()
        {
            _autoHideTimer.Stop();
            bool wasHidden = _isHiddenToEdge;
            _isHiddenToEdge = false;
            PeekStrip.Visibility = Visibility.Collapsed;
            CardRoot.Visibility = Visibility.Visible;

            double normalW = GetNormalWidth();
            double normalH = GetNormalHeight();
            Width = normalW;
            Height = normalH;

            if (_group.AutoHide)
            {
                Topmost = false;
                Rect work = GetCurrentWorkAreaInDips();
                SyncAnchorFromRelative(work);
                string edge = NormalizedDockEdge();
                if (edge == "Left")
                {
                    Left = work.Left;
                    Top = Clamp(_anchorY, work.Top, Math.Max(work.Top, work.Bottom - normalH));
                }
                else if (edge == "Top")
                {
                    Top = work.Top;
                    Left = Clamp(_anchorX, work.Left, Math.Max(work.Left, work.Right - normalW));
                }
                else
                {
                    Left = work.Right - normalW;
                    Top = Clamp(_anchorY, work.Top, Math.Max(work.Top, work.Bottom - normalH));
                }
            }

            if (wasHidden)
            {
                DoubleAnimation fadeIn = new DoubleAnimation(0.25, 1.0, TimeSpan.FromMilliseconds(130));
                CardRoot.BeginAnimation(OpacityProperty, fadeIn);
            }
            else
            {
                CardRoot.BeginAnimation(OpacityProperty, null);
                CardRoot.Opacity = 1.0;
            }
        }

        private static double Clamp(double value, double min, double max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        public void NotifyExpandedWindowState(bool isOpen)
        {
            _isExpandedOpen = isOpen;
            if (isOpen)
            {
                _autoHideTimer.Stop();
            }
            else if (_group.AutoHide && !IsMouseOver && !_isContextMenuOpen)
            {
                _autoHideTimer.Stop();
                _autoHideTimer.Start();
            }
        }

        private void HoverExpandTimer_Tick(object sender, EventArgs e)
        {
            _hoverExpandTimer.Stop();
            if (_group.AutoHide && _isHiddenToEdge && IsMouseOver)
            {
                ExpandFromEdge();
            }
        }

        private void Window_MouseEnter(object sender, MouseEventArgs e)
        {
            _autoHideTimer.Stop();
            if (_group.AutoHide && _isHiddenToEdge)
            {
                _hoverExpandTimer.Stop();
                _hoverExpandTimer.Start();
            }
        }

        private void Window_MouseLeave(object sender, MouseEventArgs e)
        {
            _hoverExpandTimer.Stop();
            if (_group.AutoHide &&
                !_isHiddenToEdge &&
                !_isContextMenuOpen &&
                !_isExpandedOpen &&
                !_isDraggingWindow &&
                string.IsNullOrEmpty(_resizeMode))
            {
                _autoHideTimer.Stop();
                _autoHideTimer.Start();
            }
        }

        private void Window_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            _isContextMenuOpen = true;
            _autoHideTimer.Stop();
        }

        private void Window_ContextMenuClosing(object sender, ContextMenuEventArgs e)
        {
            _isContextMenuOpen = false;
            if (_group.AutoHide && !IsMouseOver && !_isExpandedOpen)
            {
                _autoHideTimer.Stop();
                _autoHideTimer.Start();
            }
        }

        private void Window_SourceInitialized(object sender, EventArgs e)
        {
            _hwndSource = HwndSource.FromVisual(this) as HwndSource;
            if (_hwndSource != null)
            {
                _hwndSource.AddHook(WndProc);
            }
            ApplyResponsivePosition();
        }

        protected override void OnClosed(EventArgs e)
        {
            _autoHideTimer.Stop();
            _hoverExpandTimer.Stop();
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
            Rect work = GetCurrentWorkAreaInDips();
            double normalW = _isHiddenToEdge ? GetNormalWidth() : Width;
            double normalH = _isHiddenToEdge ? GetNormalHeight() : Height;
            double availW = Math.Max(1.0, work.Width - normalW);
            double availH = Math.Max(1.0, work.Height - normalH);
            _group.RelativeX = Math.Max(0.0, Math.Min(1.0, (Left - work.Left) / availW));
            _group.RelativeY = Math.Max(0.0, Math.Min(1.0, (Top - work.Top) / availH));
            _group.HasRelativePos = true;
            _group.X = Left;
            _group.Y = Top;
        }

        public void ApplyResponsivePosition()
        {
            Rect work = GetCurrentWorkAreaInDips();
            if (_group.AutoHide)
            {
                SyncAnchorFromRelative(work);
                if (_isHiddenToEdge)
                {
                    CollapseToEdge();
                }
                else
                {
                    ExpandFromEdge();
                }
                return;
            }

            double availW = Math.Max(0.0, work.Width - Width);
            double availH = Math.Max(0.0, work.Height - Height);

            double targetX = _group.HasRelativePos ? (work.Left + _group.RelativeX * availW) : _group.X;
            double targetY = _group.HasRelativePos ? (work.Top + _group.RelativeY * availH) : _group.Y;

            double maxLeft = Math.Max(work.Left, work.Right - Width);
            double maxTop = Math.Max(work.Top, work.Bottom - Height);

            Left = Math.Max(work.Left, Math.Min(maxLeft, targetX));
            Top = Math.Max(work.Top, Math.Min(maxTop, targetY));
            _anchorX = Left;
            _anchorY = Top;
            _group.X = Left;
            _group.Y = Top;
        }

        public void MoveToPositionAndUpdateRelative(double x, double y)
        {
            Rect work = GetCurrentWorkAreaInDips();
            double maxLeft = Math.Max(work.Left, work.Right - Width);
            double maxTop = Math.Max(work.Top, work.Bottom - Height);

            Left = Math.Max(work.Left, Math.Min(maxLeft, x));
            Top = Math.Max(work.Top, Math.Min(maxTop, y));
            _anchorX = Left;
            _anchorY = Top;
            UpdateRelativePositionFromCurrent();
        }

        private void UpdateGridCapacity()
        {
            double w = _isHiddenToEdge ? GetNormalWidth() : Width;
            double h = _isHiddenToEdge ? GetNormalHeight() : Height;
            int cols = Math.Max(2, (int)Math.Floor((w - 32.0) / 40.0));
            int rows = Math.Max(2, (int)Math.Floor((h - 66.0) / 40.0));
            GridColumns = cols;
            GridRows = rows;
        }

        public void RefreshView()
        {
            UpdateGridCapacity();
            LockPositionMenuItem.IsChecked = _group.IsLocked;
            AutoHideMenuItem.IsChecked = _group.AutoHide;
            string edge = NormalizedDockEdge();
            DockRightMenuItem.IsChecked = edge == "Right";
            DockLeftMenuItem.IsChecked = edge == "Left";
            DockTopMenuItem.IsChecked = edge == "Top";

            double normalW = GetNormalWidth();
            GroupTitleText.MaxWidth = Math.Max(120, normalW - 24);

            int count = _group.Items != null ? _group.Items.Count : 0;
            GroupTitleText.Text = string.Format("{0} ({1})", _group.Name, count);
            PeekStrip.ToolTip = string.Format("{0} ({1}) - 移入显示", _group.Name, count);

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
                    Width = Math.Max(CardMinWidth, Math.Min(MaxWidth, _resizeStartWidth + dx));
                }
                if (_resizeMode == "Bottom" || _resizeMode == "Corner")
                {
                    Height = Math.Max(CardMinHeight, Math.Min(MaxHeight, _resizeStartHeight + dy));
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
                if (_group.AutoHide)
                {
                    ExpandFromEdge();
                }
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
                if (_isHiddenToEdge)
                {
                    ExpandFromEdge();
                }
                else
                {
                    OpenExpanded();
                }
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
            _autoHideTimer.Stop();
            if (_group.AutoHide && _isHiddenToEdge)
            {
                ExpandFromEdge();
            }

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
            if (_group.AutoHide && !IsMouseOver && !_isExpandedOpen)
            {
                _autoHideTimer.Stop();
                _autoHideTimer.Start();
            }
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

        private void MenuAutoHide_Click(object sender, RoutedEventArgs e)
        {
            bool enable = AutoHideMenuItem.IsChecked;
            _group.AutoHide = enable;
            if (enable)
            {
                Rect work = GetCurrentWorkAreaInDips();
                if (Left - work.Left <= 40)
                {
                    _group.DockEdge = "Left";
                }
                else if (Top - work.Top <= 40)
                {
                    _group.DockEdge = "Top";
                }
                else if (string.IsNullOrEmpty(_group.DockEdge))
                {
                    _group.DockEdge = "Right";
                }
                _anchorX = Left;
                _anchorY = Top;
                Topmost = false;
                RefreshView();
                App.CurrentApp.SaveState();
                CollapseToEdge();
            }
            else
            {
                Topmost = false;
                ExpandFromEdge();
                MoveToPositionAndUpdateRelative(Left, Top);
                RefreshView();
                App.CurrentApp.SaveState();
            }
        }

        private void MenuDockEdge_Click(object sender, RoutedEventArgs e)
        {
            MenuItem mi = sender as MenuItem;
            string edge = mi != null ? (mi.Tag as string) : "Right";
            if (string.IsNullOrEmpty(edge))
            {
                edge = "Right";
            }
            _group.DockEdge = edge;
            _group.AutoHide = true;
            Topmost = false;
            _anchorX = Left;
            _anchorY = Top;
            RefreshView();
            App.CurrentApp.SaveState();
            CollapseToEdge();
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
