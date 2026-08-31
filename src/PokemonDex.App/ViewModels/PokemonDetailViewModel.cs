using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PokemonDex.Core.Data;
using PokemonDex.Core.Models;
using PokemonDex.Core.Store;
using System.Windows.Input;

namespace PokemonDex.App.ViewModels;

public partial class PokemonDetailViewModel : ObservableObject
{
    private readonly PokedexRepository _repo;
    private readonly IUserStore _userStore;
    private readonly ILogger<PokemonDetailViewModel> _logger;

    [ObservableProperty]
    private PokemonDetail? _detail;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusText = "就绪";

    public ICommand ToggleFavoriteCommand { get; }
    public ICommand CopyNameCommand { get; }

    public PokemonDetailViewModel(IHost host, PokedexRepository repo, IUserStore userStore, ILogger<PokemonDetailViewModel> logger)
    {
        _repo = repo;
        _userStore = userStore;
        _logger = logger;

        ToggleFavoriteCommand = new AsyncRelayCommand(ToggleFavoriteAsync);
        CopyNameCommand = new RelayCommand(CopyName);
    }

    public void Load(PokemonDetail detail)
    {
        Detail = detail;
    }

    public async Task LoadAsync(int nationalNo)
    {
        try
        {
            IsLoading = true;
            StatusText = "加载详情中...";

            var detail = await Task.Run(() => _repo.GetDetail(nationalNo));
            if (detail != null)
            {
                Detail = detail;
                StatusText = "";
            }
            else
            {
                StatusText = "未找到该宝可梦";
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "加载详情失败: {No}", nationalNo);
            StatusText = "加载失败: " + ex.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task ToggleFavoriteAsync()
    {
        if (Detail?.Summary == null) return;

        try
        {
            await Task.Run(() => _userStore.ToggleFavorite(Detail.Summary.NationalNo));
            Detail.Summary.IsFavorite = !Detail.Summary.IsFavorite;
            OnPropertyChanged(nameof(Detail));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "切换收藏失败");
            StatusText = "收藏操作失败";
        }
    }

    private void CopyName()
    {
        if (Detail?.Summary == null) return;
        try
        {
            Clipboard.SetText(Detail.Summary.NameZh);
        }
        catch { }
    }
}
