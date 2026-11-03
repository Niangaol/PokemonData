using Microsoft.Extensions.DependencyInjection;
using PokemonDex.Core.Ai;
using PokemonDex.Core.Data;
using PokemonDex.Core.Reference;
using PokemonDex.Core.Store;
using PokemonDex.Core.Sync;

namespace PokemonDex.Core;

/// <summary>
/// PokemonDex.Core 服务注册（供 App 的 DI 容器消费）。
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// 注册 Core 全部服务：AppDbContext / DataImporter / PokedexRepository / IUserStore /
    /// IAppSettings / ImageResolver / IUpdateService / IAssistantProvider。
    /// </summary>
    /// <param name="dataRoot">数据根目录（缺省按 POKEMON_DATA_DIR / AppContext.BaseDirectory/data 解析）。</param>
    /// <param name="connectionString">SQLite 连接字符串（缺省按 POKEMON_DB_PATH / %LOCALAPPDATA% 解析）。</param>
    public static IServiceCollection AddPokemonDexCore(
        this IServiceCollection services,
        string? dataRoot = null,
        string? connectionString = null)
    {
        var data = dataRoot ?? PokedexPaths.GetDataRoot();
        var conn = connectionString ?? PokedexPaths.GetConnectionString();

        services.AddSingleton(new AppDbContext(conn));
        services.AddSingleton(new DataImporter(data, conn));
        services.AddSingleton(new PokedexRepository(conn));
        services.AddSingleton(new ReferenceCatalog(data, conn));

        var userStore = new SqliteUserStore(conn);
        services.AddSingleton(userStore);
        services.AddSingleton<IUserStore>(userStore);
        services.AddSingleton<IAppSettings>(userStore);

        // 惰性注册：仅在实际需要图片解析时创建（数据无效时由调用方处理）
        services.AddSingleton<ImageResolver>(_ => new ImageResolver(data));
        services.AddSingleton<HttpClient>();
        services.AddSingleton<IUpdateService>(sp =>
            new UpdateService(data, conn, sp.GetRequiredService<HttpClient>()));
        services.AddSingleton(new DerivedStore(conn));
        // AI 提供者：读 app_settings 的云端配置（Key/模型/地址），配置变化即时生效
        services.AddSingleton<IAssistantProvider>(sp =>
            new ConfiguredAssistantProvider(
                sp.GetRequiredService<IAppSettings>(),
                sp.GetRequiredService<HttpClient>()));

        return services;
    }
}
