using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PCL.Desktop.Assets;
using PCL.Desktop.Localization;
using PCL.Desktop.Services;
using PCL.Kernel.Updates;

namespace PCL.Desktop.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private readonly LocalizationService _strings;

    public MainWindowViewModel(LauncherServices services, Func<Task<bool>> licenseGate)
    {
        _strings = services.Localization;
        Home = new HomeViewModel(services, NavigateTo);
        Launch = new LaunchViewModel(services, licenseGate, Home);
        Install = new InstallViewModel(services, Launch.RefreshList);
        Resources = new ResourcesViewModel(services);
        Tools = new ToolsViewModel(services);
        SettingsPage = new SettingsViewModel(services);
        About = new AboutViewModel(services);

        currentPage = Launch;
        TopItems =
        [
            Item("launch", "nav.launch", Icons.Launch),
            Item("install", "nav.download", Icons.Install),
            Item("settings", "nav.settings", Icons.Settings),
            Item("tools", "nav.tools", Icons.Tools)
        ];
        UpdateNavigation();
        statusText = _strings["shell.status"];

        if (services.Settings.CheckUpdatesOnStartup)
            _ = CheckUpdatesOnStartupAsync(services);
    }

    private async Task CheckUpdatesOnStartupAsync(LauncherServices services)
    {
        try
        {
            var info = await services.UpdateChecker.CheckAsync(UpdateChecker.CurrentVersion);
            if (info.IsAvailable)
            {
                StatusText = string.Format(_strings["shell.updateAvailable"], info.LatestVersion);
                HasUpdateNotice = true;
            }
        }
        catch (Exception)
        {
            // 启动时静默处理网络错误，用户仍可在工具页手动检查。
        }
    }

    public HomeViewModel Home { get; }

    public InstallViewModel Install { get; }

    public ResourcesViewModel Resources { get; }

    public ToolsViewModel Tools { get; }

    public LaunchViewModel Launch { get; }

    public SettingsViewModel SettingsPage { get; }

    public AboutViewModel About { get; }

    public string WindowTitle => _strings["app.title"];

    private string _pageKey = "launch";

    private string? _workspaceKey;

    public IReadOnlyList<NavItem> TopItems { get; }

    [ObservableProperty]
    private IReadOnlyList<NavItem> sectionItems = [];

    [ObservableProperty]
    private ObservableObject currentPage;

    [ObservableProperty]
    private bool showSections;

    [ObservableProperty]
    private string statusText;

    [ObservableProperty]
    private bool hasUpdateNotice;

    [RelayCommand]
    public void NavigateTo(string key)
    {
        var nextPage = key switch
        {
            "launch" => (ObservableObject)Launch,
            "install" or "loaders" => Install,
            "resources" => Resources,
            "settings" or "accounts" or "java" or "appearance" or "download" or "arguments" or "config" => SettingsPage,
            "tools" or "worlds" or "logs" or "mods" or "packs" or "modpacks" or "update" => Tools,
            "about" => About,
            _ => null
        };
        if (nextPage is null || key == _pageKey)
            return;

        var pageChanged = !ReferenceEquals(CurrentPage, nextPage);
        _pageKey = key;
        CurrentPage = nextPage;
        UpdateNavigation();

        if (pageChanged && nextPage == Tools)
            Tools.RefreshCommand.Execute(null);
        if (pageChanged && nextPage == Launch)
            Launch.RefreshList();
    }

    public string SectionKey => _pageKey;

    public ObservableObject? SectionPage => ShowSections ? CurrentPage : null;

    private void UpdateNavigation()
    {
        var group = CurrentPage switch
        {
            InstallViewModel or ResourcesViewModel => "install",
            SettingsViewModel or AboutViewModel => "settings",
            ToolsViewModel => "tools",
            _ => "launch"
        };

        foreach (var item in TopItems)
            item.IsSelected = item.Key == group;

        if (_workspaceKey != group)
        {
            _workspaceKey = group;
            SectionItems = CreateSections(group);
            ShowSections = SectionItems.Count != 0;
        }

        foreach (var item in SectionItems)
            item.IsSelected = item.Key == _pageKey;

        OnPropertyChanged(nameof(SectionPage));
        OnPropertyChanged(nameof(SectionKey));
    }

    private IReadOnlyList<NavItem> CreateSections(string group) =>
        group switch
        {
            "install" =>
            [
                Item("install", "nav.minecraft", Icons.Install),
                Item("loaders", "nav.loaders", Icons.Settings),
                Item("resources", "nav.resources", Icons.Resources)
            ],
            "settings" =>
            [
                Item("settings", "nav.general", Icons.Settings),
                Item("java", "nav.java", Icons.Tools),
                Item("accounts", "settings.accounts.title", Icons.Home),
                Item("download", "settings.download.title", Icons.Install),
                Item("appearance", "nav.appearance", Icons.Settings),
                Item("arguments", "nav.arguments", Icons.Launch),
                Item("config", "nav.config", Icons.Resources),
                Item("about", "nav.about", Icons.About)
            ],
            "tools" =>
            [
                Item("tools", "nav.instances", Icons.Tools),
                Item("worlds", "nav.worlds", Icons.Home),
                Item("logs", "tools.logs.title", Icons.About),
                Item("mods", "tools.mods.title", Icons.Resources),
                Item("packs", "tools.resourcepacks.title", Icons.Resources),
                Item("modpacks", "tools.modpack.title", Icons.Install),
                Item("update", "tools.update.title", Icons.Install)
            ],
            _ => []
        };
    private NavItem Item(string key, string labelKey, Avalonia.Media.Geometry icon) =>
        new(key, _strings[labelKey], icon);
}
