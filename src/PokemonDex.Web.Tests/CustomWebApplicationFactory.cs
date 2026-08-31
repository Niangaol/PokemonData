using Microsoft.AspNetCore.Hosting;
using PokemonDex.Web.Tests.Helpers;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace PokemonDex.Web.Tests;

/// <summary>
/// 进程内起完整 Web API：把 POKEMON_DATA_DIR / POKEMON_DB_PATH 指向临时夹具
/// （Program.cs 在启动时读取这两个变量，因此必须在 CreateClient 之前设置）。
/// 测试程序集禁用并行，避免环境变量互相覆盖。
/// </summary>
public sealed class CustomWebApplicationFactory : Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>
{
    private readonly WebTestEnvironment _env = new();

    public string DataRoot => _env.DataRoot;
    public string DbPath => _env.DbPath;

    public CustomWebApplicationFactory()
    {
        Environment.SetEnvironmentVariable("POKEMON_DATA_DIR", _env.DataRoot);
        Environment.SetEnvironmentVariable("POKEMON_DB_PATH", _env.DbPath);
    }

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Environment.SetEnvironmentVariable("POKEMON_DATA_DIR", null);
        Environment.SetEnvironmentVariable("POKEMON_DB_PATH", null);
        _env.Dispose();
    }
}

/// <summary>API 集成测试集合：整个程序集共享一个 factory（导入只跑一次）。</summary>
[CollectionDefinition("api", DisableParallelization = true)]
public sealed class ApiCollection : ICollectionFixture<CustomWebApplicationFactory>;
