using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace VSMN.App.ViewModels;

/// <summary>A segmented-control option (layout, sample rate).</summary>
public sealed partial class SelectableOption : ViewModelBase
{
    private readonly Action<SelectableOption> _onSelect;

    public SelectableOption(string key, string label, string tooltip, Action<SelectableOption> onSelect)
    {
        Key = key;
        Label = label;
        Tooltip = tooltip;
        _onSelect = onSelect;
    }

    public string Key { get; }
    public string Label { get; }
    public string Tooltip { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial bool IsEnabled { get; set; } = true;

    [RelayCommand]
    private void Select()
    {
        if (IsEnabled) _onSelect(this);
    }
}
