using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;

namespace PokemonDex.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly IHost _host;
    private readonly ILogger<MainViewModel> _logger;

    [ObservableProperty]
    private ObservableObject? _currentPage;

    [ObservableProperty]
    private string _statusText = "就绪";

    [ObservableProperty]
    private MenuItemViewModel? _selectedMenuItem;

    public ObservableCollection<MenuItemViewModel> MenuItems { get; } = new();

    public ICommand NavigateCommand { get; }

    public MainViewModel(IHost host, ILogger<MainViewModel> logger)
    {
        _host = host;
        _logger = logger;

        var pokedex = new MenuItemViewModel("图鉴", "📖", typeof(PokemonListViewModel));
        var detail = new MenuItemViewModel("详情", "🔍", typeof(PokemonDetailViewModel));
        var chat = new MenuItemViewModel("AI 助手", "🤖", typeof(ChatViewModel));
        var settings = new MenuItemViewModel("设置", "⚙️", typeof(SettingsViewModel));

        MenuItems.Add(pokedex);
        MenuItems.Add(detail);
        MenuItems.Add(chat);
        MenuItems.Add(settings);

        NavigateCommand = new RelayCommand<MenuItemViewModel>(NavigateTo);
        NavigateTo(pokedex);
    }

    public void OpenDetail(PokemonDetailViewModel detailVm)
    {
        var item = MenuItems.FirstOrDefault(m => m.ViewModelType == typeof(PokemonDetailViewModel));
        if (item == null) return;

        CurrentPage = detailVm;
        SelectedMenuItem = item;
        foreach (var m in MenuItems)
            m.IsSelected = ReferenceEquals(m, item);
        StatusText = "宝可梦详情";
    }

    private void NavigateTo(MenuItemViewModel? item)
    {
        if (item == null) return;

        if (_host.Services.GetService(item.ViewModelType) is not ObservableObject vm)
        {
            _logger.LogWarning("无法创建 ViewModel: {Type}", item.ViewModelType.Name);
            return;
        }

        SelectedMenuItem = item;
        foreach (var m in MenuItems)
            m.IsSelected = ReferenceEquals(m, item);

        CurrentPage = vm;
        StatusText = item.ViewModelType.Name switch
        {
            nameof(PokemonListViewModel) => "宝可梦图鉴",
            nameof(ChatViewModel) => "AI 助手",
            nameof(SettingsViewModel) => "设置",
            _ => "就绪"
        };
    }
}

public partial class MenuItemViewModel : ObservableObject
{
    public string Title { get; }
    public string Icon { get; }
    public Type ViewModelType { get; }

    [ObservableProperty]
    private bool _isSelected;

    public MenuItemViewModel(string title, string icon, Type viewModelType)
    {
        Title = title;
        Icon = icon;
        ViewModelType = viewModelType;
    }
}
