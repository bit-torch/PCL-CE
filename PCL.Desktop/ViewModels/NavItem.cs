using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace PCL.Desktop.ViewModels;

public sealed partial class NavItem(string key, string label, Geometry icon) : ObservableObject
{
    public string Key { get; } = key;
    public string Label { get; } = label;
    public Geometry Icon { get; } = icon;

    [ObservableProperty]
    private bool isSelected;
}
