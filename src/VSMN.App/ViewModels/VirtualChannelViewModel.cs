using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace VSMN.App.ViewModels;

/// <summary>One virtual channel node on the right-hand stage. The node is a
/// drop target; AssignRoute lives on MainViewModel and updates the properties
/// below through ApplyRoute.</summary>
public sealed partial class VirtualChannelViewModel : ViewModelBase
{
    public const double NodeWidth = 140;
    public const double NodeHeight = 62;
    public const double StageWidth = 580;
    public const double StageHeight = 360;
    public const double ListenerX = 290;
    public const double ListenerY = 172;

    private readonly Action<int> _onClear;

    public VirtualChannelViewModel(
        int index,
        string code,
        string name,
        string englishName,
        bool isLfe,
        double stageX,
        double stageY,
        Action<int> onClear)
    {
        Index = index;
        Code = code;
        Name = name;
        EnglishName = englishName;
        IsLfe = isLfe;
        _onClear = onClear;

        // x in [-1, 1] left..right, y in [-1, 1] front..rear.
        StageCenterX = Math.Round(StageCenterX0 + stageX * 195.0, 1);
        StageCenterY = Math.Round(StageCenterY0 + stageY * 118.0, 1);
        StageLeft = StageCenterX - NodeWidth / 2;
        StageTop = StageCenterY - NodeHeight / 2;
    }

    private const double StageCenterX0 = 290;
    private const double StageCenterY0 = 196;

    public int Index { get; }
    public string Code { get; }
    public string Name { get; }
    public string EnglishName { get; }
    public bool IsLfe { get; }

    /// <summary>Center of the node in stage coordinates (used by StageDiagram).</summary>
    public double StageCenterX { get; }
    public double StageCenterY { get; }
    public double StageLeft { get; }
    public double StageTop { get; }

    [ObservableProperty]
    public partial bool HasRoute { get; set; }

    [ObservableProperty]
    public partial string RouteSummary { get; set; } = "拖入左侧声道以连接";

    [ObservableProperty]
    public partial string RouteFull { get; set; } = "将左侧任意实体声道卡片拖到此处";

    [RelayCommand]
    private void Clear() => _onClear(Index);

    public void SetRoute(string summary, string full)
    {
        HasRoute = true;
        RouteSummary = summary;
        RouteFull = full;
    }

    public void ClearRoute()
    {
        HasRoute = false;
        RouteSummary = "拖入左侧声道以连接";
        RouteFull = "将左侧任意实体声道卡片拖到此处";
    }
}
