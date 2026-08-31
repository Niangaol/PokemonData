using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PokemonDex.Core.Data;
using PokemonDex.Core.Models;
using System.Collections.ObjectModel;
using System.Windows.Input;

namespace PokemonDex.App.ViewModels;

public partial class PokemonListViewModel : ObservableObject
{
    private readonly PokedexRepository _repo;
    private readonly ILogger<PokemonListViewModel> _logger;
    private readonly IHost _host;

    [ObservableProperty]
    private string _searchQuery = "";

    [ObservableProperty]
    private ObservableCollection<PokedexEntry> _pokemon = new();

    [ObservableProperty]
    private PokedexEntry? _selectedPokemon;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusText = "就绪";

    [ObservableProperty]
    private int _totalCount;

    [ObservableProperty]
    private string _sortField = "图鉴编号";

    [ObservableProperty]
    private bool _sortAscending = true;

    [ObservableProperty]
    private string _filterType = "全部";

    public ObservableCollection<string> SortFields { get; } = new()
    {
        "图鉴编号", "中文名", "日文名", "英文名", "HP", "攻击", "防御", "特攻", "特防", "速度", "总数"
    };

    public ObservableCollection<string> FilterTypes { get; } = new()
    {
        "全部"
    };

    public ICommand SearchCommand { get; }
    public ICommand SortCommand { get; }
    public ICommand SelectCommand { get; }

    public PokemonListViewModel(IHost host, PokedexRepository repo, ILogger<PokemonListViewModel> logger)
    {
        _host = host;
        _repo = repo;
        _logger = logger;

        SearchCommand = new RelayCommand(ExecuteSearch);
        SortCommand = new RelayCommand<string>(ExecuteSort);
        SelectCommand = new RelayCommand<PokedexEntry>(ExecuteSelect);

        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            IsLoading = true;
            StatusText = "加载中...";

            var result = await Task.Run(() => _repo.Query(new PokedexQuery { PageSize = 2000 }));
            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                TotalCount = result.Total;
                Pokemon.Clear();
                foreach (var p in result.Items)
                    Pokemon.Add(p);
                BuildTypeFilters(result.Items);
                StatusText = $"共 {TotalCount} 只宝可梦";
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "加载宝可梦列表失败");
            StatusText = "加载失败: " + ex.Message;
        }
        finally
        {
            await Application.Current.Dispatcher.InvokeAsync(() => IsLoading = false);
        }
    }

    private void BuildTypeFilters(IReadOnlyList<PokedexEntry> items)
    {
        var types = new HashSet<string>();
        foreach (var p in items)
        {
            foreach (var t in p.Types)
                types.Add(t);
        }
        FilterTypes.Clear();
        FilterTypes.Add("全部");
        foreach (var t in types.OrderBy(x => x))
            FilterTypes.Add(t);
    }

    private void ExecuteSearch()
    {
        _ = SearchAsync();
    }

    private async Task SearchAsync()
    {
        try
        {
            IsLoading = true;
            StatusText = "搜索中...";

            var query = BuildQuery();
            var result = await Task.Run(() => _repo.Query(query));
            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                TotalCount = result.Total;
                Pokemon.Clear();
                foreach (var p in result.Items)
                    Pokemon.Add(p);
                BuildTypeFilters(result.Items);
            });

            StatusText = $"找到 {TotalCount} 只";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "搜索失败");
            StatusText = "搜索失败: " + ex.Message;
        }
        finally
        {
            await Application.Current.Dispatcher.InvokeAsync(() => IsLoading = false);
        }
    }

    partial void OnFilterTypeChanged(string value)
    {
        if (!string.IsNullOrEmpty(value) && value != "全部")
            ExecuteSearch();
        else if (!string.IsNullOrEmpty(value))
            ExecuteSearch(); // Selecting "全部" also refreshes
    }

    private PokedexQuery BuildQuery()
    {
        var query = new PokedexQuery
        {
            Text = SearchQuery?.Trim(),
            SortBy = SortField switch
            {
                "图鉴编号" => "no",
                "中文名" => "name_zh",
                "日文名" => "name_ja",
                "英文名" => "name_en",
                "HP" => "hp",
                "攻击" => "attack",
                "防御" => "defense",
                "特攻" => "sp_attack",
                "特防" => "sp_defense",
                "速度" => "speed",
                "总数" => "stat_total",
                _ => "no"
            },
            Descending = !SortAscending,
            PageSize = 2000
        };

        if (!string.IsNullOrEmpty(FilterType) && FilterType != "全部")
            query.Types = new[] { FilterType };

        return query;
    }

    private void ExecuteSort(string? field)
    {
        if (string.IsNullOrEmpty(field)) return;

        if (SortField == field)
            SortAscending = !SortAscending;
        else
        {
            SortField = field;
            SortAscending = true;
        }

        ExecuteSearch();
    }

    private void ExecuteSelect(PokedexEntry? pokemon)
    {
        if (pokemon == null) return;

        var detailVm = _host.Services.GetService(typeof(PokemonDetailViewModel)) as PokemonDetailViewModel;
        if (detailVm == null) return;

        _ = Task.Run(async () =>
        {
            try
            {
                var detail = _repo.GetDetail(pokemon.NationalNo);
                if (detail != null)
                {
                    await Application.Current.Dispatcher.InvokeAsync(() =>
                    {
                        detailVm.Load(detail);
                        // Trigger navigation to detail view via MainViewModel
                        if (Application.Current.MainWindow?.DataContext is MainViewModel main)
                        {
                            main.OpenDetail(detailVm);
                        }
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "加载详情失败");
            }
        });
    }
}
