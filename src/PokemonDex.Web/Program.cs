using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using PokemonDex.Core;
using PokemonDex.Core.Data;
using PokemonDex.Web.Combat;

var builder = WebApplication.CreateBuilder(args);
// Testing 环境下由 WebApplicationFactory 接管服务器，不绑定端口。
// 显式绑定 IPv4 回环，避免 localhost 解析到 ::1 导致前端连不上。
if (!builder.Environment.IsEnvironment("Testing"))
    builder.WebHost.UseUrls("http://127.0.0.1:5000");

builder.Services.AddControllers();
builder.Services.AddScoped<CombatDataService>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.WithOrigins(
                "http://localhost:5173",
                "http://127.0.0.1:5173"
            )
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

// 复用 Core 数据层（SQLite + 导入 + 同步 + 云端 AI）
var dataRoot = Environment.GetEnvironmentVariable("POKEMON_DATA_DIR");
var connString = PokedexPaths.GetConnectionString();
builder.Services.AddPokemonDexCore(dataRoot, connString);

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();
app.UseCors("AllowFrontend");

// 启动自动导入（首次初始化）
var importer = app.Services.GetRequiredService<DataImporter>();
string imagesDir = Path.Combine(importer.DataRoot, "images");
if (Directory.Exists(imagesDir))
{
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(imagesDir),
        RequestPath = "/assets/images",
        ServeUnknownFileTypes = true
    });
}

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapControllers();

if (PokedexPaths.IsValidDataRoot(importer.DataRoot))
{
    try
    {
        await importer.ImportAsync();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[PokemonDex] 数据导入失败: {ex.Message}");
    }
}
else
{
    Console.WriteLine($"[PokemonDex] 数据目录无效: {importer.DataRoot}，请设置 POKEMON_DATA_DIR");
}

app.Run();

// 供 WebApplicationFactory<Program>（集成测试）引用
public partial class Program { }
