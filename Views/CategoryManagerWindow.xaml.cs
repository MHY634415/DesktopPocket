using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DesktopPocket.Services;

namespace DesktopPocket.Views
{
    public class CategoryEntry
    {
        public bool IsChecked { get; set; }
        public string Name { get; set; }
    }

    public partial class CategoryManagerWindow : Window
    {
        private List<CategoryEntry> _entries = new List<CategoryEntry>();

        public CategoryManagerWindow()
        {
            InitializeComponent();
            Icon = App.GetAppWindowIcon();
            ApplyCurrentTheme();
            LoadEntries(PocketStorageService.LoadCustomCategories());
        }

        private void ApplyCurrentTheme()
        {
            string mode = PocketStorageService.LoadThemeMode();
            bool useDark = string.Equals(mode, "Dark", StringComparison.OrdinalIgnoreCase) ||
                           (string.Equals(mode, "System", StringComparison.OrdinalIgnoreCase) && PocketStorageService.IsSystemDarkTheme());

            if (useDark)
            {
                Resources["WindowBgBrush"] = new SolidColorBrush(Color.FromRgb(17, 19, 24));
                Resources["SurfaceBgBrush"] = new SolidColorBrush(Color.FromRgb(27, 31, 39));
                Resources["CardBorderBrush"] = new SolidColorBrush(Color.FromRgb(45, 51, 64));
                Resources["TitleTextBrush"] = new SolidColorBrush(Color.FromRgb(243, 244, 246));
                Resources["SubTextBrush"] = new SolidColorBrush(Color.FromRgb(156, 163, 175));
                Resources["SecondaryBtnBgBrush"] = new SolidColorBrush(Color.FromRgb(38, 44, 54));
                Resources["SecondaryBtnBorderBrush"] = new SolidColorBrush(Color.FromRgb(59, 66, 82));

                CreateBoxBtn.Background = new SolidColorBrush(Color.FromRgb(20, 51, 42));
                CreateBoxBtn.Foreground = new SolidColorBrush(Color.FromRgb(110, 231, 183));
                CreateBoxBtn.BorderBrush = new SolidColorBrush(Color.FromRgb(22, 101, 78));

                DeleteBtn.Background = new SolidColorBrush(Color.FromRgb(69, 26, 26));
                DeleteBtn.Foreground = new SolidColorBrush(Color.FromRgb(254, 202, 202));
                DeleteBtn.BorderBrush = new SolidColorBrush(Color.FromRgb(127, 29, 29));
            }
        }

        private void LoadEntries(List<string> names)
        {
            _entries.Clear();
            foreach (string n in names)
            {
                if (!string.IsNullOrWhiteSpace(n))
                {
                    _entries.Add(new CategoryEntry { IsChecked = false, Name = n });
                }
            }
            RefreshList();
        }

        private void RefreshList()
        {
            CategoriesListBox.ItemsSource = null;
            CategoriesListBox.ItemsSource = _entries;
            UpdateSelectionStats();
        }

        private void SaveEntries()
        {
            List<string> names = new List<string>();
            foreach (CategoryEntry entry in _entries)
            {
                names.Add(entry.Name);
            }
            PocketStorageService.SaveCustomCategories(names);
        }

        private void UpdateSelectionStats()
        {
            int checkedCount = 0;
            foreach (CategoryEntry entry in _entries)
            {
                if (entry.IsChecked)
                {
                    checkedCount++;
                }
            }
            SelectedCountText.Text = string.Format("已选 {0} / {1} 项", checkedCount, _entries.Count);
            SelectAllCheckBox.IsChecked = _entries.Count > 0 && checkedCount == _entries.Count;
        }

        private void AddNewCategory()
        {
            string name = (NewCategoryBox.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(name))
            {
                return;
            }

            foreach (CategoryEntry existing in _entries)
            {
                if (string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show("该分类名称已存在。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
            }

            _entries.Insert(0, new CategoryEntry { IsChecked = true, Name = name });
            SaveEntries();
            NewCategoryBox.Text = string.Empty;
            RefreshList();
        }

        private void AddCategoryButton_Click(object sender, RoutedEventArgs e)
        {
            AddNewCategory();
        }

        private void NewCategoryBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                AddNewCategory();
            }
        }

        private void SelectAllCheckBox_Click(object sender, RoutedEventArgs e)
        {
            bool target = SelectAllCheckBox.IsChecked == true;
            foreach (CategoryEntry entry in _entries)
            {
                entry.IsChecked = target;
            }
            RefreshList();
        }

        private void ItemCheckBox_Click(object sender, RoutedEventArgs e)
        {
            UpdateSelectionStats();
        }

        private List<CategoryEntry> GetCheckedEntries()
        {
            List<CategoryEntry> selected = new List<CategoryEntry>();
            foreach (CategoryEntry entry in _entries)
            {
                if (entry.IsChecked)
                {
                    selected.Add(entry);
                }
            }
            return selected;
        }

        private void DeleteSelectedButton_Click(object sender, RoutedEventArgs e)
        {
            List<CategoryEntry> selected = GetCheckedEntries();
            if (selected.Count == 0)
            {
                MessageBox.Show("请先勾选要删除的名称。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            foreach (CategoryEntry entry in selected)
            {
                _entries.Remove(entry);
            }
            SaveEntries();
            RefreshList();
        }

        private void CreateBoxButton_Click(object sender, RoutedEventArgs e)
        {
            List<CategoryEntry> selected = GetCheckedEntries();
            if (selected.Count == 0)
            {
                MessageBox.Show("请先勾选要生成的收纳盒名称。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            foreach (CategoryEntry entry in selected)
            {
                App.CurrentApp.GetOrCreateGroup(entry.Name);
            }
            App.CurrentApp.SyncCardsAndSave();

            MessageBox.Show(
                string.Format("已在桌面批量生成 {0} 个收纳盒！", selected.Count),
                "DesktopPocket",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private void ResetButton_Click(object sender, RoutedEventArgs e)
        {
            LoadEntries(PocketStorageService.ResetDefaultCategories());
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }
    }
}
