using PokemonDex.Core.Sync;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PokemonDex.Core.Data;
using PokemonDex.Core.Models;
using System.Windows;

namespace PokemonDex.App.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly IUpdateService _updateService;
    private readonly ILogger<SettingsViewModel> _logger;
    private readonly PokedexRepository _repo;
    private readonly DataImporter _importer;

    [ObservableProperty]
    private string _statusText = "就绪";

    [ObservableProperty]
    private bool _isCheckingUpdate;

    [ObservableProperty]
    private string _currentVersion = "";

    [ObservableProperty]
    private string _latestVersion = "";

    [ObservableProperty]
    private string _dataStatus = "";

    [ObservableProperty]
    private string _ollamaStatus = "";

    public ICommand CheckUpdateCommand { get; }
    public ICommand ImportDataCommand { get; }
    public ICommand OpenDataFolderCommand { get; }

    public SettingsViewModel(IHost host, IUpdateService updateService, PokedexRepository repo,
        DataImporter importer, ILogger<SettingsViewModel> logger)
    {
        _updateService = updateService;
        _repo = repo;
        _importer = importer;
        _logger = logger;

        CheckUpdateCommand = new AsyncRelayCommand(CheckUpdateAsync);
        ImportDataCommand = new AsyncRelayCommand(ImportDataAsync);
        OpenDataFolderCommand = new RelayCommand(OpenDataFolder);

        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        try
        {
            var assembly = typeof(App).Assembly;
            CurrentVersion = assembly.GetName().Version?.ToString() ?? "1.0.0";
            await CheckDataStatusAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "初始化设置失败");
        }
    }

    private async Task CheckDataStatusAsync()
    {
        try
        {
            var count = await Task.Run(() => _repo.Count());
            DataStatus = $"已导入 {count} 只宝可梦";

            var ollamaUrl = Environment.GetEnvironmentVariable("OLLAMA_HOST") ?? "http://localhost:11434";
            OllamaStatus = $"Ollama: {ollamaUrl}";
        }
        catch (Exception ex)
        {
            DataStatus = "数据未导入或有异常";
            _logger.LogError(ex, "检查数据状态失败");
        }
    }

    private async Task CheckUpdateAsync()
    {
        try
        {
            IsCheckingUpdate = true;
            StatusText = "检查更新中...";

            var info = await _updateService.CheckForUpdatesAsync();
            if (info != null && info.HasUpdate)
            {
                LatestVersion = info.RemoteDate?.ToString("yyyy-MM-dd") ?? "";
                StatusText = $"发现新更新 ({info.RemoteDate?.ToString("yyyy-MM-dd")})";
            }
            else if (info?.Error != null)
            {
                LatestVersion = info.Error;
                StatusText = "检查失败: " + info.Error;
            }
            else
            {
                LatestVersion = CurrentVersion;
                StatusText = "已是最新版本";
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "检查更新失败");
            StatusText = "检查更新失败: " + ex.Message;
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }

    private async Task ImportDataAsync()
    {
        try
        {
            StatusText = "导入数据中...";
            var progress = new Progress<double>(p =>
            {
                StatusText = $"导入进度: {p:P0}";
            });
            var imported = await _importer.ImportAsync(progress);
            StatusText = imported ? "数据导入完成" : "数据已是最新";
            await CheckDataStatusAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "导入数据失败");
            StatusText = "导入失败: " + ex.Message;
        }
    }

    private void OpenDataFolder()
    {
        try
        {
            var path = PokedexPaths.GetDataRoot();
            if (System.IO.Directory.Exists(path))
                System.Diagnostics.Process.Start("explorer.exe", path);
            else
                System.Diagnostics.Process.Start("explorer.exe", PokedexPaths.GetDatabasePath());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "打开文件夹失败");
        }
    }
}
