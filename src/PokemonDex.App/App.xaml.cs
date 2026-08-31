using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PokemonDex.App.ViewModels;
using PokemonDex.Core;
using PokemonDex.Core.Ai;
using PokemonDex.Core.Data;

namespace PokemonDex.App;

public partial class App : Application
{
    public static IHost? Host { get; private set; }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var dataRoot = Environment.GetEnvironmentVariable("POKEMON_DATA_DIR");
        var connectionString = PokedexPaths.GetConnectionString();

        Host = Microsoft.Extensions.Hosting.Host.CreateDefaultBuilder()
            .ConfigureServices((context, services) =>
            {
                services.AddPokemonDexCore(dataRoot, connectionString);

                services.AddTransient<MainViewModel>();
                services.AddTransient<PokemonListViewModel>();
                services.AddTransient<PokemonDetailViewModel>();
                services.AddTransient<ChatViewModel>();
                services.AddTransient<SettingsViewModel>();
            })
            .Build();

        await Host.StartAsync();

        // 首次启动自动导入：先确保数据库表存在，再检查是否需要导入
        try
        {
            var importer = Host.Services.GetRequiredService<DataImporter>();
            if (!importer.IsDataAvailable())
            {
                MessageBox.Show("未找到数据目录。\n\n请将 pokemon-dataset-zh 的 data 目录放入：\n" +
                                PokedexPaths.GetDataRoot(),
                    "数据缺失", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else
            {
                var progress = new Progress<double>(p =>
                {
                    // 可选：更新主窗口状态
                });
                var imported = await importer.ImportAsync(progress);
                // ImportAsync 内部会 EnsureCreatedSafe + 如果 SHA 相同返回 false
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("数据初始化失败：\n" + ex.Message, "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }

        var mainWindow = new MainWindow
        {
            DataContext = Host.Services.GetRequiredService<MainViewModel>()
        };
        mainWindow.Show();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (Host != null)
            await Host.StopAsync();
        base.OnExit(e);
    }
}
