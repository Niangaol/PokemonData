using System.Windows;
using PokemonDex.Core.Ai;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PokemonDex.Core.Models;
using System.Collections.ObjectModel;
using System.Windows.Input;

namespace PokemonDex.App.ViewModels;

public partial class ChatViewModel : ObservableObject
{
    private readonly IAssistantProvider _assistant;
    private readonly ILogger<ChatViewModel> _logger;

    [ObservableProperty]
    private ObservableCollection<ChatMessage> _messages = new();

    [ObservableProperty]
    private string _userInput = "";

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isConfigured;

    [ObservableProperty]
    private string _statusText = "未连接";

    [ObservableProperty]
    private string _selectedModel = "";

    public ObservableCollection<OllamaModel> AvailableModels { get; } = new();

    public ICommand SendCommand { get; }
    public ICommand ClearCommand { get; }
    public ICommand RefreshModelsCommand { get; }

    public ChatViewModel(IHost host, IAssistantProvider assistant, ILogger<ChatViewModel> logger)
    {
        _assistant = assistant;
        _logger = logger;

        SendCommand = new AsyncRelayCommand(SendAsync, CanSend);
        ClearCommand = new RelayCommand(Clear);
        RefreshModelsCommand = new AsyncRelayCommand(RefreshModelsAsync);

        // Refresh CanExecute when fields change
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(UserInput) or nameof(IsLoading))
            {
                if (SendCommand is AsyncRelayCommand cmd)
                    cmd.NotifyCanExecuteChanged();
            }
        };

        _ = InitializeAsync();
    }

    partial void OnUserInputChanged(string value)
    {
        if (SendCommand is AsyncRelayCommand cmd)
            cmd.NotifyCanExecuteChanged();
    }

    partial void OnIsLoadingChanged(bool value)
    {
        if (SendCommand is AsyncRelayCommand cmd)
            cmd.NotifyCanExecuteChanged();
    }

    private async Task InitializeAsync()
    {
        try
        {
            var available = await _assistant.IsAvailableAsync();
            IsConfigured = available;
            StatusText = available ? "已连接" : "Ollama 未运行（可在设置中检查）";
            if (available)
                await RefreshModelsAsync();
            else
                StatusText = "连接失败：请确认 Ollama 服务已启动";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "初始化聊天失败");
            IsConfigured = false;
            StatusText = "连接失败: " + ex.Message;
        }
    }

    private bool CanSend() => !string.IsNullOrWhiteSpace(UserInput) && !IsLoading && IsConfigured && !string.IsNullOrEmpty(SelectedModel);

    private async Task SendAsync()
    {
        if (!CanSend()) return;

        var userMsg = new ChatMessage { Role = "user", Content = UserInput };
        Messages.Add(userMsg);
        var input = UserInput;
        UserInput = "";

        IsLoading = true;
        var assistantMsg = new ChatMessage { Role = "assistant", Content = "" };
        Messages.Add(assistantMsg);

        try
        {
            var history = new List<ChatMessage>(Messages.Where(m => m != assistantMsg && !string.IsNullOrEmpty(m.Content)));
            await foreach (var chunk in _assistant.ChatStreamAsync(history, SelectedModel).ConfigureAwait(false))
            {
                assistantMsg.Content += chunk.Content;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "聊天失败");
            assistantMsg.Content = "[错误] " + ex.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void Clear()
    {
        Messages.Clear();
    }

    private async Task RefreshModelsAsync()
    {
        try
        {
            var models = await _assistant.GetModelsAsync();
            AvailableModels.Clear();
            foreach (var m in models)
                AvailableModels.Add(m);

            if (AvailableModels.Count > 0 && string.IsNullOrEmpty(SelectedModel))
                SelectedModel = AvailableModels[0].Name;

            StatusText = AvailableModels.Count > 0
                ? $"已连接 ({AvailableModels.Count} 个模型)"
                : "已连接但无模型";
            IsConfigured = true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "获取模型列表失败");
            StatusText = "获取模型失败";
            IsConfigured = false;
        }
    }
}
