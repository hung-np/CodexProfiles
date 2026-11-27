using System.ComponentModel;
using System.Text.Json.Serialization;

namespace CodexProfiles;

public sealed class Profile(string id, string name, bool isPinned = false, string? projectName = null, string? projectFolder = null)
    : INotifyPropertyChanged
{
    private string state = "Đang kiểm tra…";

    public string Id { get; } = id;
    public string Name { get; private set; } = name;
    public bool IsPinned { get; private set; } = isPinned;
    public string? ProjectName { get; private set; } = projectName;
    public string? ProjectFolder { get; private set; } = projectFolder;

    [JsonIgnore] public string? ProjectDisplay => ProjectName ?? ProjectFolder;
    [JsonIgnore] public bool HasProject => !string.IsNullOrWhiteSpace(ProjectDisplay);
    [JsonIgnore] public string State
    {
        get => AppLanguage.T(state);
        set
        {
            state = value;
            Relocalize();
            PropertyChanged?.Invoke(this, new(nameof(StatusKind)));
        }
    }

    [JsonIgnore] public string StatusKind =>
        state.Contains("Đã dừng") ? "Stopped" : state.Contains("Đang dừng") ? "Stopping" :
        state.Contains("Đang chạy") ? "Running" : state.Contains("kiểm tra…") ? "Checking" : "Unknown";

    internal void ApplyDetails(Profile updated)
    {
        Name = updated.Name;
        IsPinned = updated.IsPinned;
        ProjectName = updated.ProjectName;
        ProjectFolder = updated.ProjectFolder;
        PropertyChanged?.Invoke(this, new(string.Empty));
    }

    public void Relocalize() => PropertyChanged?.Invoke(this, new(nameof(State)));
    public event PropertyChangedEventHandler? PropertyChanged;
}
