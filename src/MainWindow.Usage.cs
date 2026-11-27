using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace CodexProfiles;

public partial class MainWindow
{
    private readonly ObservableCollection<UsageCard> usageCards = new();
    private System.ComponentModel.ICollectionView? usageView;
    private CancellationTokenSource? usageCancellation;
    private Task? usageRefresh;

    private void InitializeUsage()
    {
        usageView = CollectionViewSource.GetDefaultView(usageCards);
        using (usageView.DeferRefresh())
        {
            usageView.Filter = MatchUsage;
            usageView.SortDescriptions.Add(new(nameof(UsageCard.RecommendedRemaining), ListSortDirection.Descending));
        }
        UsageCards.ItemsSource = usageView;
        items.CollectionChanged += (_, _) => SyncUsageProfiles();
        refreshTimer.Tick += (_, _) =>
        {
            if (UsageTab.IsSelected && UpdateRecommendations() && usageCancellation is null) RefreshUsageView();
        };
        Closed += (_, _) => usageCancellation?.Cancel();
        SyncUsageProfiles();
    }

    private void SyncUsageProfiles()
    {
        foreach (var card in usageCards.Where(card => !items.Contains(card.Profile)).ToList())
            usageCards.Remove(card);
        foreach (var profile in items.Where(profile => !usageCards.Any(card => card.Profile == profile)))
            usageCards.Add(new UsageCard(profile) { CanRefresh = usageCancellation is null });
        RefreshUsageView();
    }

    private bool MatchUsage(object item)
    {
        if (item is not UsageCard card) return false;
        if (UsageFilter.SelectedIndex == 1 && !card.IsLow) return false;
        if (UsageFilter.SelectedIndex == 2 && !card.NeedsAttention) return false;
        var query = UsageSearch.Text.Trim();
        return query.Length == 0 || card.Profile.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            (card.MaskedEmail?.Contains(query, StringComparison.CurrentCultureIgnoreCase) ?? false);
    }

    private bool UpdateRecommendations()
    {
        var now = DateTimeOffset.UtcNow;
        var changed = false;
        foreach (var card in usageCards)
            changed |= card.UpdateRecommendation(now);
        return changed;
    }

    private void RefreshUsageView()
    {
        if (usageView is null) return;
        usageView.Refresh();
        var shown = usageView.Cast<UsageCard>().Count();
        UsageCount.Text = string.Format(AppLanguage.T("Hiện {0:N0} / {1:N0} profile"), shown, usageCards.Count);
        UsageEmpty.Visibility = shown == 0 ? Visibility.Visible : Visibility.Collapsed;
        UsageEmptyTitle.Text = AppLanguage.T(usageCards.Count == 0 ? "Chưa có profile" : "Không tìm thấy profile");
        UsageEmptyDetail.Text = AppLanguage.T(usageCards.Count == 0
            ? "Thêm profile ở tab Các profile, rồi mở Codex từ profile đó để đăng nhập ChatGPT."
            : "Thử xóa nội dung tìm kiếm hoặc đổi bộ lọc.");
        ClearUsageSearch.Visibility = UsageSearch.Text.Length > 0 ? Visibility.Visible : Visibility.Hidden;
        RefreshAllUsage.IsEnabled = usageCards.Count > 0 && usageCancellation is null;
    }

    private void RelocalizeUsage()
    {
        foreach (var card in usageCards) card.Relocalize();
        RefreshUsageView();
    }

    private void ChangeUsageSearch(object sender, TextChangedEventArgs e) => RefreshUsageView();

    private void ChangeUsageFilter(object sender, SelectionChangedEventArgs e) => RefreshUsageView();

    private void ClearUsageQuery(object sender, RoutedEventArgs e)
    {
        UsageSearch.Clear();
        UsageSearch.Focus();
    }

    private async void ChangeWorkspaceTab(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(sender, e.OriginalSource) || sender is not TabControl tabs ||
            tabs.SelectedItem != UsageTab || usageView is null) return;
        UpdateRecommendations();
        RefreshUsageView();
        var now = DateTimeOffset.UtcNow;
        await RefreshQuotas(usageCards.Where(card => card.ShouldRefresh(now)).ToArray());
    }

    private async void RefreshAllQuotas(object sender, RoutedEventArgs e) => await RefreshQuotas(usageCards.ToArray());

    private async void RefreshOneQuota(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: UsageCard card }) await RefreshQuotas([card]);
    }

    private async void LaunchUsageProfile(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: UsageCard card })
            await LaunchProfiles([card.Profile], UsageLaunchStatus);
    }

    private async Task RefreshQuotas(UsageCard[] targets)
    {
        if (usageCancellation is not null || targets.Length == 0 || !IsEnabled) return;
        using var cancellation = new CancellationTokenSource();
        usageCancellation = cancellation;
        foreach (var card in usageCards) card.CanRefresh = false;
        foreach (var card in targets) card.SetChecking(true);
        RefreshUsageView();
        var task = ReadQuotas(targets, cancellation.Token);
        usageRefresh = task;
        try { await task; }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        finally
        {
            usageRefresh = null;
            usageCancellation = null;
            foreach (var card in targets) card.SetChecking(false);
            foreach (var card in usageCards) card.CanRefresh = true;
            UpdateRecommendations();
            RefreshUsageView();
        }
    }

    private async Task CancelUsageRefresh()
    {
        if (usageRefresh is not { } task) return;
        usageCancellation?.Cancel();
        try { await task; }
        catch (OperationCanceledException) { }
    }

    private async Task ReadQuotas(UsageCard[] targets, CancellationToken token)
    {
        var signedIn = new Queue<UsageCard>();
        foreach (var card in targets)
        {
            try
            {
                if (CodexUsage.HasLocalSignIn(CodexHome(card.Profile))) signedIn.Enqueue(card);
                else card.Apply(new(UsageStatus.SignIn));
            }
            catch (IOException) { card.Apply(new(UsageStatus.Failed)); }
            catch (UnauthorizedAccessException) { card.Apply(new(UsageStatus.Failed)); }
        }
        if (signedIn.Count == 0) return;

        string? cli = null;
        try
        {
            var desktop = await FindApp(allowPicker: false, cancellationToken: token);
            if (desktop is not null)
                cli = Path.Combine(Path.GetDirectoryName(desktop)!, "resources", "codex.exe");
        }
        catch (Exception) { token.ThrowIfCancellationRequested(); }
        token.ThrowIfCancellationRequested();

        if (!File.Exists(cli))
        {
            foreach (var card in signedIn) card.Apply(new(UsageStatus.ClientUnavailable));
            return;
        }

        await Task.WhenAll(ReadQueue(), ReadQueue());

        async Task ReadQueue()
        {
            while (signedIn.TryDequeue(out var card))
            {
                token.ThrowIfCancellationRequested();
                UsageResult result;
                try { result = await CodexUsage.ReadAsync(cli!, CodexHome(card.Profile), token); }
                catch (Exception) { token.ThrowIfCancellationRequested(); result = new(UsageStatus.Failed); }
                token.ThrowIfCancellationRequested();
                card.Apply(result);
            }
        }
    }
}
