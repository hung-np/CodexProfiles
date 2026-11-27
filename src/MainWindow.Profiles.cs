using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;

namespace CodexProfiles;

public partial class MainWindow
{
    private ICollectionView? profilesView;

    private void InitializeProfiles()
    {
        profilesView = CollectionViewSource.GetDefaultView(items);
        using (profilesView.DeferRefresh())
        {
            profilesView.Culture = CultureInfo.CurrentCulture;
            profilesView.Filter = MatchProfile;
            profilesView.SortDescriptions.Add(new(nameof(Profile.IsPinned), ListSortDirection.Descending));
            profilesView.SortDescriptions.Add(new(nameof(Profile.Name), ListSortDirection.Ascending));
        }
        Profiles.ItemsSource = profilesView;
        items.CollectionChanged += (_, _) => UpdateProfileEmptyState();
        UpdateProfileEmptyState();
        UpdateProfileSelection();
    }

    private void UpdateProfileEmptyState()
    {
        ProfileCount.Text = items.Count == 1
            ? AppLanguage.T("1 profile")
            : string.Format(AppLanguage.T("{0:N0} profile"), items.Count);
        var empty = items.Count == 0;
        ProfileEmptyTitle.SetResourceReference(TextBlock.TextProperty, empty ? "Loc_Chưa có profile" : "Loc_Không tìm thấy profile");
        ProfileEmptyDetail.SetResourceReference(TextBlock.TextProperty, empty
            ? "Loc_Chọn Thêm profile để bắt đầu."
            : "Loc_Xóa nội dung tìm kiếm để hiện lại danh sách.");
    }

    private void RelocalizeProfiles()
    {
        if (profilesView is null) return;
        profilesView.Culture = CultureInfo.CurrentCulture;
        UpdateProfileEmptyState();
        RefreshProfileView();
    }

    private bool MatchProfile(object item)
    {
        var query = ProfileSearch.Text.Trim();
        return item is Profile profile && (query.Length == 0 ||
            profile.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            profile.ProjectName?.Contains(query, StringComparison.CurrentCultureIgnoreCase) == true);
    }

    private void RefreshProfileView()
    {
        if (profilesView is null) return;
        var selected = Profiles.SelectedItems.Cast<Profile>().ToArray();
        profilesView.Refresh();
        foreach (var profile in selected)
            if (profilesView.Contains(profile) && !Profiles.SelectedItems.Contains(profile))
                Profiles.SelectedItems.Add(profile);
        UpdateProfileSelection();
    }

    private void ChangeProfileSearch(object sender, TextChangedEventArgs e)
    {
        if (profilesView is null) return;
        ClearProfileSearch.Visibility = ProfileSearch.Text.Length == 0 ? Visibility.Hidden : Visibility.Visible;
        RefreshProfileView();
    }

    private void ClearProfileQuery(object sender, RoutedEventArgs e)
    {
        ProfileSearch.Clear();
        ProfileSearch.Focus();
    }

    private bool NameInUse(string name, Profile? except = null) =>
        items.Any(profile => profile != except && string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase));

    private void AddProfile(object sender, RoutedEventArgs e)
    {
        var dialog = CreateProfileDialog("Profile mới");
        var panel = new StackPanel { Margin = new(24) };
        var name = new TextBox { MaxLength = 80, Style = (Style)FindResource("Input") };
        var error = CreateProfileError();
        AddProfileField(panel, name, "Tên profile mới");
        panel.Children.Add(error);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = AppLanguage.T("Hủy"), IsCancel = true, Style = (Style)FindResource("SoftButton") };
        var add = new Button { Content = AppLanguage.T("+ Thêm profile"), Style = (Style)FindResource("PrimaryButton"), Margin = new(0) };
        actions.Children.Add(cancel);
        actions.Children.Add(add);
        panel.Children.Add(actions);
        dialog.Content = panel;

        Profile? created = null;
        add.Click += (_, _) =>
        {
            var newName = name.Text.Trim();
            if (newName.Length == 0 || NameInUse(newName))
            {
                error.Text = AppLanguage.T(newName.Length == 0 ? "Nhập tên profile." : "Tên profile đã tồn tại.");
                name.Focus();
                return;
            }

            var profile = new Profile(Guid.NewGuid().ToString("N"), newName);
            items.Add(profile);
            try
            {
                PrepareProfile(profile);
                Save();
            }
            catch (Exception ex)
            {
                items.Remove(profile);
                error.Text = AppLanguage.T("Không lưu được profile: ") + ex.Message;
                return;
            }
            created = profile;
            dialog.DialogResult = true;
        };

        dialog.Loaded += (_, _) => name.Focus();
        if (dialog.ShowDialog() != true || created is null) return;
        if (!MatchProfile(created)) ProfileSearch.Clear();
        Profiles.SelectedItems.Clear();
        Profiles.SelectedItem = created;
        Status.Text = AppLanguage.T("Đã tạo profile mới. Chọn Mở profile đã chọn để đăng nhập Codex.");
        RestoreProfileFocus(created);
    }

    private Window CreateProfileDialog(string title) => new()
    {
        Owner = this,
        Title = AppLanguage.T(title),
        Width = 560,
        SizeToContent = SizeToContent.Height,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        ResizeMode = ResizeMode.NoResize,
        Background = (System.Windows.Media.Brush)FindResource("Surface"),
        Foreground = (System.Windows.Media.Brush)FindResource("Ink")
    };

    private TextBlock CreateProfileError()
    {
        var error = new TextBlock
        {
            Foreground = (System.Windows.Media.Brush)FindResource("Danger"),
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 20,
            Margin = new(0, 8, 0, 0)
        };
        AutomationProperties.SetLiveSetting(error, AutomationLiveSetting.Assertive);
        return error;
    }

    private void SaveProfileDetails(Profile profile, Profile updated)
    {
        Save(items.Select(item => item == profile ? updated : item));
        profile.ApplyDetails(updated);
        RefreshProfileView();
        RefreshUsageView();
    }

    private void TogglePin(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: Profile profile }) return;
        try
        {
            SaveProfileDetails(profile, new(profile.Id, profile.Name, !profile.IsPinned, profile.ProjectName, profile.ProjectFolder));
            Status.Text = string.Format(AppLanguage.T(profile.IsPinned ? "Đã ghim {0}." : "Đã bỏ ghim {0}."), profile.Name);
            RestoreProfileFocus(profile);
        }
        catch (Exception ex) { Status.Text = AppLanguage.T("Không lưu được profile: ") + ex.Message; }
    }

    private void RestoreProfileFocus(Profile profile)
    {
        if (!Profiles.Items.Contains(profile))
        {
            ProfileSearch.Focus();
            return;
        }
        Profiles.ScrollIntoView(profile);
        Profiles.UpdateLayout();
        if (Profiles.ItemContainerGenerator.ContainerFromItem(profile) is ListBoxItem row)
            row.Focus();
    }

    private void EditProfile(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: Profile profile }) return;
        var dialog = CreateProfileDialog("Chỉnh sửa profile");
        var panel = new StackPanel { Margin = new(24) };
        var name = new TextBox { Text = profile.Name, MaxLength = 80, Style = (Style)FindResource("Input") };
        var project = new TextBox { Text = profile.ProjectName ?? "", MaxLength = 80, Style = (Style)FindResource("Input") };
        var folder = new TextBox { Text = profile.ProjectFolder ?? "", Style = (Style)FindResource("Input") };
        var browse = new Button { Content = AppLanguage.T("Chọn thư mục…"), Style = (Style)FindResource("SoftButton"), Margin = new(8, 0, 0, 0) };
        var error = CreateProfileError();

        AddProfileField(panel, name, "Tên profile");
        AddProfileField(panel, project, "Tên dự án (không bắt buộc)");
        var folderRow = new DockPanel();
        DockPanel.SetDock(browse, Dock.Right);
        folderRow.Children.Add(browse);
        folderRow.Children.Add(folder);
        AddProfileField(panel, folder, "Thư mục dự án (không bắt buộc)", folderRow);
        panel.Children.Add(error);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = AppLanguage.T("Hủy"), IsCancel = true, Style = (Style)FindResource("SoftButton") };
        var save = new Button { Content = AppLanguage.T("Lưu thay đổi"), IsDefault = true, Style = (Style)FindResource("PrimaryButton"), Margin = new(0) };
        actions.Children.Add(cancel);
        actions.Children.Add(save);
        panel.Children.Add(actions);
        dialog.Content = panel;

        browse.Click += (_, _) =>
        {
            var picker = new OpenFolderDialog { Title = AppLanguage.T("Chọn thư mục dự án") };
            if (Directory.Exists(folder.Text)) picker.InitialDirectory = folder.Text;
            if (picker.ShowDialog(dialog) != true) return;
            folder.Text = picker.FolderName;
            folder.Focus();
            error.Text = "";
        };
        save.Click += (_, _) =>
        {
            var updatedName = name.Text.Trim();
            if (updatedName.Length == 0 || NameInUse(updatedName, profile))
            {
                error.Text = AppLanguage.T(updatedName.Length == 0 ? "Nhập tên profile." : "Tên profile đã tồn tại.");
                name.Focus();
                name.SelectAll();
                return;
            }
            var projectFolder = folder.Text.Trim();
            if (projectFolder.Length > 0 && projectFolder != profile.ProjectFolder &&
                (!Path.IsPathFullyQualified(projectFolder) || !Directory.Exists(projectFolder)))
            {
                error.Text = AppLanguage.T("Chọn một thư mục có sẵn hoặc để trống.");
                folder.Focus();
                folder.SelectAll();
                return;
            }
            var projectName = project.Text.Trim();
            try
            {
                SaveProfileDetails(profile, new(profile.Id, updatedName, profile.IsPinned,
                    projectName.Length == 0 ? null : projectName, projectFolder.Length == 0 ? null : projectFolder));
                Status.Text = string.Format(AppLanguage.T("Đã lưu thay đổi cho {0}."), profile.Name);
                dialog.DialogResult = true;
            }
            catch (Exception ex) { error.Text = AppLanguage.T("Không lưu được profile: ") + ex.Message; }
        };
        dialog.Loaded += (_, _) => { name.Focus(); name.SelectAll(); };
        if (dialog.ShowDialog() == true) RestoreProfileFocus(profile);
    }

    private static void AddProfileField(Panel panel, Control field, string label, UIElement? row = null)
    {
        var caption = new Label { Target = field, Content = AppLanguage.T(label), Padding = new(0, 6, 0, 4) };
        AutomationProperties.SetLabeledBy(field, caption);
        panel.Children.Add(caption);
        panel.Children.Add(row ?? field);
    }

    private void UpdateProfileSelection()
    {
        if (ProfileSelectionSummary is null) return;

        var count = Profiles.SelectedItems.Count;
        var single = count == 1 ? Profiles.SelectedItem as Profile : null;
        var summary = count switch
        {
            0 => AppLanguage.T("Chưa chọn profile"),
            1 => AppLanguage.T("Đã chọn 1 profile"),
            _ => string.Format(AppLanguage.T("Đã chọn {0:N0} profile"), count)
        };
        ProfileSelectionSummary.Text = summary;
        ProfileSelectionTitle.Text = summary;
        ProfileSelectionHint.Text = AppLanguage.T(count == 0
            ? "Chọn một profile để xem chi tiết."
            : "Có thể mở hoặc dừng các profile đã chọn.");
        ProfileSelectionPlaceholder.Visibility = single is null ? Visibility.Visible : Visibility.Collapsed;
        ProfileDetails.Content = single;
        ProfileDetails.Visibility = single is null ? Visibility.Collapsed : Visibility.Visible;
        OpenProjectButton.IsEnabled = !string.IsNullOrWhiteSpace(single?.ProjectFolder);
        LaunchSelectedButton.IsEnabled = count > 0;
        StopSelectedButton.IsEnabled = count > 0;
        DeleteSelectedButton.IsEnabled = count > 0;
    }

    private void ChangeProfileSelection(object sender, SelectionChangedEventArgs e) => UpdateProfileSelection();

    private void OpenProjectFolder(object sender, RoutedEventArgs e)
    {
        if (Profiles.SelectedItems.Count != 1 || Profiles.SelectedItem is not Profile profile ||
            string.IsNullOrWhiteSpace(profile.ProjectFolder)) return;
        var folder = profile.ProjectFolder;
        if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
        {
            Status.Text = AppLanguage.T("Không tìm thấy thư mục dự án. Mở Chỉnh sửa để cập nhật đường dẫn.");
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
            Status.Text = string.Format(AppLanguage.T("Đã mở thư mục dự án của {0}."), profile.Name);
        }
        catch (Exception ex) { Status.Text = AppLanguage.T("Không mở được thư mục dự án: ") + ex.Message; }
    }
}
