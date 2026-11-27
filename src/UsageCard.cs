using System.ComponentModel;
using System.Globalization;

namespace CodexProfiles;

internal sealed class UsageCard(Profile profile) : INotifyPropertyChanged
{
    private static readonly TimeSpan AutoRefreshInterval = TimeSpan.FromMinutes(2);
    private UsageResult result = new(UsageStatus.NotChecked);
    private UsageStatus status = UsageStatus.NotChecked;
    private DateTimeOffset? lastChecked;
    private DateTimeOffset? updated;
    private bool checking;
    private bool canRefresh = true;

    public Profile Profile { get; } = profile;
    public string? MaskedEmail => result.Email;
    public bool IsLow => result.Windows.Any(window => window.Remaining <= UsageResult.LowQuotaThreshold);
    public double? RecommendedRemaining { get; private set; }
    public bool IsRecommended => RecommendedRemaining.HasValue;
    public bool NeedsAttention => status is UsageStatus.SignIn or UsageStatus.Unsupported or
        UsageStatus.ClientUnavailable or UsageStatus.Unavailable or UsageStatus.TimedOut or UsageStatus.Failed;
    public string StatusTone => checking ? "Checking" : status switch
    {
        UsageStatus.Ready => "Ready",
        UsageStatus.ClientUnavailable or UsageStatus.Unavailable or UsageStatus.TimedOut or UsageStatus.Failed => "Error",
        _ => "Neutral",
    };
    public bool HasCredits => result.ResetCredits is not null;
    public string Credits => string.Format(AppLanguage.T("Lượt đặt lại còn {0:N0}"), result.ResetCredits);
    public bool HasWindows => result.Primary is not null || result.Secondary is not null;
    public QuotaReadout[] Windows
    {
        get
        {
            var windows = result.Windows.OrderBy(window => window.Minutes ?? int.MaxValue).ToArray();
            return windows.Select((window, index) => new QuotaReadout(window, windows.Length == 1
                ? "Hạn mức" : index == 0 ? "Hạn mức chính" : "Hạn mức phụ")).ToArray();
        }
    }
    public string Account
    {
        get
        {
            if (MaskedEmail is null && result.Plan is null)
                return AppLanguage.T(status == UsageStatus.Ready ? "Tài khoản ChatGPT" : "Chưa xác nhận tài khoản");
            var plan = result.Plan is { } value ? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(value.Replace('_', ' ')) : null;
            return string.Join("  ·  ", new[] { MaskedEmail, plan }.Where(value => value is not null));
        }
    }

    public string Status => AppLanguage.T(checking ? "Đang đọc hạn mức…" : status switch
    {
        UsageStatus.Ready => "Đã cập nhật",
        UsageStatus.SignIn => "Mở Codex và đăng nhập ChatGPT.",
        UsageStatus.Unsupported => "Hạn mức này cần tài khoản ChatGPT",
        UsageStatus.ClientUnavailable when updated is not null => "Hiển thị dữ liệu cũ. Hạn mức hiện không khả dụng.",
        UsageStatus.ClientUnavailable => "Kiểm tra hoặc cập nhật Codex Desktop để đọc hạn mức.",
        UsageStatus.Unavailable when updated is not null => "Hiển thị dữ liệu cũ. Hạn mức hiện không khả dụng.",
        UsageStatus.Unavailable => "Hạn mức chưa khả dụng cho profile này.",
        UsageStatus.TimedOut when updated is not null => "Hiển thị dữ liệu cũ. Lần làm mới đã quá thời gian.",
        UsageStatus.TimedOut => "Codex chưa phản hồi. Hãy thử làm mới lại.",
        UsageStatus.Failed when updated is not null => "Hiển thị dữ liệu cũ. Hãy thử làm mới lại.",
        UsageStatus.Failed => "Không đọc được hạn mức. Kiểm tra kết nối rồi thử lại.",
        _ => "Chưa kiểm tra hạn mức",
    });

    public string Updated => updated is { } time
        ? string.Format(AppLanguage.T("Cập nhật {0}"), time.ToLocalTime().ToString("g"))
        : AppLanguage.T("Chưa có lần cập nhật");

    public bool ShouldRefresh(DateTimeOffset now) =>
        lastChecked is not { } last || status == UsageStatus.SignIn || now - last >= AutoRefreshInterval ||
        result.Windows.Any(window => window.ResetsAt is { } reset && reset > last && reset <= now);

    public bool UpdateRecommendation(DateTimeOffset now)
    {
        var remaining = result.RecommendationScore(status, updated, now);
        if (RecommendedRemaining == remaining) return false;
        RecommendedRemaining = remaining;
        PropertyChanged?.Invoke(this, new(nameof(IsRecommended)));
        return true;
    }

    public bool CanRefresh
    {
        get => canRefresh;
        set
        {
            if (canRefresh == value) return;
            canRefresh = value;
            PropertyChanged?.Invoke(this, new(nameof(CanRefresh)));
        }
    }

    public void SetChecking(bool value)
    {
        if (checking == value) return;
        checking = value;
        PropertyChanged?.Invoke(this, new(nameof(Status)));
        PropertyChanged?.Invoke(this, new(nameof(StatusTone)));
    }

    public void Apply(UsageResult value)
    {
        status = value.Status;
        checking = false;
        lastChecked = DateTimeOffset.UtcNow;
        if (status == UsageStatus.Ready)
        {
            result = value;
            updated = lastChecked;
        }
        else if (status is UsageStatus.SignIn or UsageStatus.Unsupported || value.Email is not null || value.Plan is not null)
        {
            result = value;
            updated = null;
        }
        UpdateRecommendation(lastChecked.Value);
        Relocalize();
    }

    public void Relocalize() => PropertyChanged?.Invoke(this, new(string.Empty));
    public event PropertyChangedEventHandler? PropertyChanged;
}

internal sealed class QuotaReadout(QuotaWindow quota, string fallbackLabel)
{
    public double Remaining => quota.Remaining;
    public string Tone => Remaining == 0 ? "Empty" : Remaining <= UsageResult.LowQuotaThreshold ? "Low" : Remaining <= 50 ? "Moderate" : "Available";
    public string Percent => $"{Remaining:0.#}%";
    public string Reset => quota.ResetsAt is { } time
        ? string.Format(AppLanguage.T("Đặt lại {0}"), time.ToLocalTime().ToString("g"))
        : AppLanguage.T("Chưa có giờ đặt lại");

    public string Label => quota.Minutes switch
    {
        300 => AppLanguage.T("5 giờ"),
        10080 => AppLanguage.T("Hàng tuần"),
        int minutes when minutes % 1440 == 0 => string.Format(AppLanguage.T("{0:N0} ngày"), minutes / 1440),
        int minutes when minutes % 60 == 0 => string.Format(AppLanguage.T("{0:N0} giờ"), minutes / 60),
        int minutes => string.Format(AppLanguage.T("{0:N0} phút"), minutes),
        _ => AppLanguage.T(fallbackLabel),
    };

    public string AccessibleName => $"{Label}, {string.Format(AppLanguage.T("Còn {0:0.#}%"), Remaining)}, {Reset}";
}
