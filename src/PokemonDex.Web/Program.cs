using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using PokemonDex.Core;
using PokemonDex.Core.Data;

var builder = WebApplication.CreateBuilder(args);
// Testing 环境下由 WebApplicationFactory 接管服务器，不绑定端口
if (!builder.Environment.IsEnvironment("Testing"))
    builder.WebHost.UseUrls("http://localhost:5000");

builder.Services.AddControllers();
builder.Services.AddDirectoryBrowser();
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

// 复用 Core 数据层（SQLite + 导入 + 同步 + Ollama）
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

// pokestats 计算器运行时数据反代（showdown 格式/使用率/语言包）
app.Use(async (ctx, next) =>
{
    var path = ctx.Request.Path.Value ?? "";
    bool proxy = path.StartsWith("/calc/locales") || path.StartsWith("/api/showdown")
        || path.StartsWith("/api/usage") || path.StartsWith("/api/meta")
        || path.StartsWith("/api/formats") || path.StartsWith("/api/gen");
    if (proxy)
    {
        try
        {
            using var hc = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var url = "https://pokestats.top" + path + ctx.Request.QueryString;
            var resp = await hc.GetAsync(url);
            ctx.Response.StatusCode = (int)resp.StatusCode;
            ctx.Response.ContentType = resp.Content.Headers.ContentType?.ToString() ?? "application/json";
            await ctx.Response.WriteAsync(await resp.Content.ReadAsStringAsync());
            return;
        }
        catch { }
    }
    await next();
});

// /calc 缺失的 locales/资源兜底为空 JSON，避免前端白屏
app.Use(async (ctx, next) =>
{
    var resp = ctx.Response;
    if (ctx.Request.Path.StartsWithSegments("/calc") &&
        ctx.Request.Path.Value!.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
        !System.IO.File.Exists(Path.Combine(app.Environment.WebRootPath ?? "wwwroot", ctx.Request.Path.Value!.TrimStart('/').Replace('/', Path.DirectorySeparatorChar))))
    {
        resp.StatusCode = 200;
        resp.ContentType = "application/json";
        await resp.WriteAsync("{}");
        return;
    }
    await next();
});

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
