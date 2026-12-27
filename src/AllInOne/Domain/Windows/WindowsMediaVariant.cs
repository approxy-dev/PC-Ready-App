using CommunityToolkit.Mvvm.ComponentModel;

namespace AllInOne.Domain.Windows;

public sealed partial class WindowsMediaVariant : ObservableObject
{
    public string Name { get; init; } = "";
    public string MassgravePath { get; init; } = "";
    public string Description { get; init; } = "";
    public string IconGlyph { get; init; } = "\xE770;";
    public string FullUrl => $"https://massgrave.dev{MassgravePath}";
    public string Edition { get; init; } = "Pro";
    public string Arch { get; init; } = "x64";
    public string Language { get; init; } = "en-US";

    [ObservableProperty]
    private string? _directX64Url;

    [ObservableProperty]
    private bool _isResolving;

    public bool IsDirectReady => !string.IsNullOrWhiteSpace(DirectX64Url);

    partial void OnDirectX64UrlChanged(string? value)
    {
        OnPropertyChanged(nameof(IsDirectReady));
    }
}
