using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AllInOne.Domain.Profiles;

public sealed class Profile : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public List<string> AppIds { get; set; } = [];
    public DateTime Created { get; set; } = DateTime.Now;
    public bool IsBuiltin { get; set; }
    public string Icon { get; set; } = "";

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }
}