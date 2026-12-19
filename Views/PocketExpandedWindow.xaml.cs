using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DesktopPocket.Models;
using DesktopPocket.Services;

namespace DesktopPocket.Views
{
    public class PocketDragData
    {
        public PocketItem Item { get; set; }
        public PocketGroup SourceGroup { get; set; }
    }

    public partial class PocketExpandedWindow : Window
    {
        public const string DragFormatName = "DesktopPocketItem";

        private readonly PocketCardWindow _ownerCard;
        private readonly PocketGroup _group;
        private bool _isContextMenuOpen;
        private bool _isClosing;
        private bool _isDraggingItem;
        private Point _dragStartPoint;
        private PocketItem _pendingDragItem;

        public PocketExpandedWindow(PocketCardWindow ownerCard)
        {
            InitializeComponent();
            _ownerCard = ownerCard;
            _group = ownerCard.Group;
            TitleBox.Text = _group.Name;
            RefreshItems();
            PositionNearCard();
        }

        private void PositionNearCard()
        {
            Rect workArea = SystemParameters.WorkArea;
            double targetLeft = _ownerCard.Left + _ownerCard.Width + 6;
            if (targetLeft + Width > workArea.Right)
            {
                targetLeft = _ownerCard.Left - Width - 6;
            }
            if (targetLeft < workArea.Left)
            {
                targetLeft = workArea.Left + 10;
            }

            double targetTop = _ownerCard.Top;
            if (targetTop + 420 > workArea.Bottom)
            {
                targetTop = Math.Max(workArea.Top + 10, workArea.Bottom - 440);
            }

            Left = targetLeft;
            Top = targetTop;
        }

        public void RefreshItems()
        {
            ItemsGrid.ItemsSource = null;
            ItemsGrid.ItemsSource = _group.Items;
        }

        private void SafeClose()
        {
            if (_isClosing)
            {
                return;
            }
            _isClosing = true;
            Close();
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            if (!_isContextMenuOpen && !_isDraggingItem)
            {
                SafeClose();
            }
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                SafeClose();
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            SafeClose();
        }

        private void TitleBox_LostFocus(object sender, RoutedEventArgs e)
        {
            CommitTitleChange();
        }

        private void TitleBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitTitleChange();
                ItemsGrid.Focus();
            }
        }

        private void CommitTitleChange()
        {
            string updated = (TitleBox.Text ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(updated) && updated != _group.Name)
            {
                _group.Name = updated;
                _ownerCard.RefreshView();
                App.CurrentApp.SaveState();
            }
        }

        private void ItemTile_MouseEnter(object sender, MouseEventArgs e)
        {
            Border border = sender as Border;
            if (border != null)
            {
                border.Background = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF));
            }
        }

        private void ItemTile_MouseLeave(object sender, MouseEventArgs e)
        {
            Border border = sender as Border;
            if (border != null)
            {
                border.Background = Brushes.Transparent;
            }
        }

        private void ItemTile_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            Border border = sender as Border;
            _dragStartPoint = e.GetPosition(null);
            _pendingDragItem = border != null ? border.DataContext as PocketItem : null;
        }

        private void ItemTile_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || _pendingDragItem == null || _isDraggingItem)
            {
                return;
            }

            Point current = e.GetPosition(null);
            Vector diff = current - _dragStartPoint;
            if (Math.Abs(diff.X) > 8 || Math.Abs(diff.Y) > 8)
            {
                Border border = sender as Border;
                if (border == null)
                {
                    return;
                }

                PocketItem itemToDrag = _pendingDragItem;
                _pendingDragItem = null;
                _isDraggingItem = true;

                try
                {
                    DataObject data = new DataObject();
                    data.SetData(DragFormatName, new PocketDragData
                    {
                        Item = itemToDrag,
                        SourceGroup = _group
                    });
                    DragDrop.DoDragDrop(border, data, DragDropEffects.Move);
                }
                finally
                {
                    _isDraggingItem = false;
                    RefreshItems();
                }
            }
        }

        private void ItemTile_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2)
            {
                return;
            }

            Border border = sender as Border;
            if (border == null)
            {
                return;
            }

            PocketItem item = border.DataContext as PocketItem;
            if (item == null)
            {
                return;
            }

            _pendingDragItem = null;
            try
            {
                PocketStorageService.LaunchItem(item);
                SafeClose();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    string.Format("无法打开“{0}”：\n{1}", item.DisplayName, ex.Message),
                    "DesktopPocket",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private void ItemTile_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DragFormatName))
            {
                Border border = sender as Border;
                if (border != null)
                {
                    border.BorderBrush = new SolidColorBrush(Color.FromRgb(96, 165, 250));
                }
                e.Effects = DragDropEffects.Move;
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void ItemTile_DragLeave(object sender, DragEventArgs e)
        {
            Border border = sender as Border;
            if (border != null)
            {
                border.BorderBrush = Brushes.Transparent;
            }
        }

        private void ItemTile_Drop(object sender, DragEventArgs e)
        {
            Border border = sender as Border;
            if (border != null)
            {
                border.BorderBrush = Brushes.Transparent;
            }

            if (!e.Data.GetDataPresent(DragFormatName))
            {
                return;
            }

            PocketDragData dragData = e.Data.GetData(DragFormatName) as PocketDragData;
            PocketItem targetItem = border != null ? border.DataContext as PocketItem : null;
            if (dragData == null || dragData.Item == null || targetItem == null)
            {
                return;
            }

            if (dragData.SourceGroup != null && dragData.SourceGroup.Id == _group.Id)
            {
                if (dragData.Item.Id == targetItem.Id)
                {
                    return;
                }

                int targetIndex = _group.Items.IndexOf(targetItem);
                if (targetIndex < 0)
                {
                    return;
                }

                _group.Items.Remove(dragData.Item);
                if (targetIndex > _group.Items.Count)
                {
                    targetIndex = _group.Items.Count;
                }
                _group.Items.Insert(targetIndex, dragData.Item);

                RefreshItems();
                _ownerCard.RefreshView();
                App.CurrentApp.SaveState();
            }
            e.Handled = true;
        }

        private void ItemTile_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            Border border = sender as Border;
            if (border == null)
            {
                return;
            }

            PocketItem item = border.DataContext as PocketItem;
            if (item == null)
            {
                return;
            }

            ContextMenu menu = new ContextMenu();

            MenuItem openItem = new MenuItem { Header = "打开" };
            openItem.Click += delegate
            {
                try
                {
                    PocketStorageService.LaunchItem(item);
                    SafeClose();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "DesktopPocket");
                }
            };
            menu.Items.Add(openItem);

            MenuItem runAsAdminItem = new MenuItem { Header = "以管理员身份运行" };
            runAsAdminItem.Click += delegate
            {
                try
                {
                    PocketStorageService.LaunchItemAsAdmin(item);
                    SafeClose();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("以管理员身份运行失败：" + ex.Message, "DesktopPocket", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            menu.Items.Add(runAsAdminItem);

            MenuItem locateItem = new MenuItem { Header = "打开文件所在的位置" };
            locateItem.Click += delegate
            {
                PocketStorageService.OpenContainingFolder(item);
                SafeClose();
            };
            menu.Items.Add(locateItem);

            MenuItem copyPathItem = new MenuItem { Header = "复制文件地址" };
            copyPathItem.Click += delegate
            {
                string pathText = PocketStorageService.GetCopyablePath(item);
                if (!string.IsNullOrEmpty(pathText))
                {
                    try
                    {
                        Clipboard.SetText(pathText);
                    }
                    catch
                    {
                    }
                }
            };
            menu.Items.Add(copyPathItem);

            menu.Items.Add(new Separator());

            MenuItem renameItem = new MenuItem { Header = "重命名" };
            renameItem.Click += delegate
            {
                _isContextMenuOpen = true;
                try
                {
                    string newName = PocketCardWindow.PromptForName("重命名应用/文件", "请输入新的显示名称：", item.DisplayName);
                    if (!string.IsNullOrWhiteSpace(newName))
                    {
                        item.DisplayName = newName.Trim();
                        RefreshItems();
                        _ownerCard.RefreshView();
                        App.CurrentApp.SaveState();
                    }
                }
                finally
                {
                    _isContextMenuOpen = false;
                }
            };
            menu.Items.Add(renameItem);

            MenuItem propertiesItem = new MenuItem { Header = "属性" };
            propertiesItem.Click += delegate
            {
                PocketStorageService.ShowFileProperties(item);
            };
            menu.Items.Add(propertiesItem);

            MenuItem moveMenu = new MenuItem { Header = "移动到其他收纳盒" };
            List<PocketGroup> allGroups = App.CurrentApp.Groups;
            foreach (PocketGroup g in allGroups)
            {
                if (g.Id == _group.Id)
                {
                    continue;
                }
                PocketGroup targetGroup = g;
                MenuItem targetMenuItem = new MenuItem { Header = targetGroup.Name };
                targetMenuItem.Click += delegate
                {
                    _group.Items.Remove(item);
                    targetGroup.Items.Add(item);
                    RefreshItems();
                    App.CurrentApp.RefreshCardForGroup(_group);
                    App.CurrentApp.RefreshCardForGroup(targetGroup);
                    App.CurrentApp.SaveState();
                };
                moveMenu.Items.Add(targetMenuItem);
            }
            if (moveMenu.Items.Count > 0)
            {
                menu.Items.Add(moveMenu);
            }

            menu.Items.Add(new Separator());

            MenuItem restoreItem = new MenuItem { Header = "移出并还原回桌面" };
            restoreItem.Click += delegate
            {
                try
                {
                    PocketStorageService.SuppressAutoAbsorbUntilUtc = DateTime.UtcNow.AddSeconds(3);
                    bool moved = PocketStorageService.RestoreItemToDesktop(item);
                    if (!moved)
                    {
                        MessageBoxResult removeOnly = MessageBox.Show(
                            "未找到托管的原文件，是否直接从当前收纳盒移除该记录？",
                            "DesktopPocket",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Question);
                        if (removeOnly != MessageBoxResult.Yes)
                        {
                            return;
                        }
                    }

                    _group.Items.Remove(item);
                    RefreshItems();
                    _ownerCard.RefreshView();
                    App.CurrentApp.SaveState();
                }
                catch (Exception ex)
                {
                    MessageBoxResult forceRemove = MessageBox.Show(
                        string.Format("还原失败：{0}\n（可能文件正在运行中。若确定不再保留在收纳盒，可选择“是”仅移除记录）", ex.Message),
                        "DesktopPocket",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);
                    if (forceRemove == MessageBoxResult.Yes)
                    {
                        _group.Items.Remove(item);
                        RefreshItems();
                        _ownerCard.RefreshView();
                        App.CurrentApp.SaveState();
                    }
                }
            };
            menu.Items.Add(restoreItem);

            _isContextMenuOpen = true;
            menu.Closed += delegate
            {
                _isContextMenuOpen = false;
            };
            menu.PlacementTarget = border;
            menu.IsOpen = true;
            e.Handled = true;
        }
    }
}
