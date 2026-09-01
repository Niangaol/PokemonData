using PokemonDex.Core.Ai;
using Microsoft.AspNetCore.Mvc;
using PokemonDex.Core.Data;
using PokemonDex.Core.Models;
using PokemonDex.Core.Store;
using PokemonDex.Core.Sync;

namespace PokemonDex.Web.Controllers;

[ApiController]
[Route("api/settings")]
public class SettingsController : ControllerBase
{
    private readonly PokedexRepository _repo;
    private readonly DataImporter _importer;
    private readonly IUpdateService _updateService;
    private readonly IAppSettings _settings;
    private readonly IAssistantProvider _assistant;
    private readonly DerivedStore _derived;

    public SettingsController(
        PokedexRepository repo,
        DataImporter importer,
        IUpdateService updateService,
        IAppSettings settings,
        IAssistantProvider assistant,
        DerivedStore derived)
    {
        _repo = repo;
        _importer = importer;
        _updateService = updateService;
        _settings = settings;
        _assistant = assistant;
        _derived = derived;
    }

    [HttpGet("status")]
    public ActionResult GetStatus()
    {
        var count = _repo.Count();
        var ollama = Environment.GetEnvironmentVariable("OLLAMA_HOST") ?? "http://127.0.0.1:11434";
        return Ok(new
        {
            pokemonCount = count,
            sourceSha = _settings.GetSetting("source_sha"),
            lastUpdated = _settings.GetSetting("last_updated_at"),
            ollamaUrl = ollama,
            aiProvider = _settings.GetSetting("ai_provider") ?? "ollama",
            aiKeyConfigured = !string.IsNullOrEmpty(_settings.GetSetting("ai_api_key")),
            aiModel = _settings.GetSetting("ai_model"),
            coverageCacheCount = _derived.CoverageCount(),
        });
    }

    // ---- AI 提供者配置（ollama / stepfun，云端 Key 存 app_settings） ----

    [HttpGet("ai-config")]
    public ActionResult GetAiConfig()
    {
        var provider = _settings.GetSetting("ai_provider") ?? "ollama";
        return Ok(new
        {
            provider,
            hasKey = !string.IsNullOrEmpty(_settings.GetSetting("ai_api_key")),
            baseUrl = _settings.GetSetting("ai_base_url") ?? "",
            model = _settings.GetSetting("ai_model") ?? "",
        });
    }

    [HttpPost("ai-config")]
    public ActionResult SetAiConfig([FromBody] AiConfigRequest req)
    {
        if (req == null) return BadRequest(new { message = "参数为空" });
        if (req.Provider != null)
        {
            if (req.Provider != "ollama" && req.Provider != "stepfun")
                return BadRequest(new { message = "provider 只支持 ollama / stepfun" });
            _settings.SetSetting("ai_provider", req.Provider);
        }
        if (req.ApiKey != null) _settings.SetSetting("ai_api_key", req.ApiKey.Trim()); // 空串=清除
        if (req.BaseUrl != null) _settings.SetSetting("ai_base_url", req.BaseUrl.Trim());
        if (req.Model != null) _settings.SetSetting("ai_model", req.Model.Trim());
        return Ok(new { saved = true });
    }

    public class AiConfigRequest
    {
        public string? Provider { get; set; }
        public string? ApiKey { get; set; }   // null=保留现有值, ""=清除
        public string? BaseUrl { get; set; }
        public string? Model { get; set; }
    }

    // ---- 数据导入 / 更新 ----

    [HttpPost("import")]
    public async Task<ActionResult> Import()
    {
        try
        {
            var imported = await _importer.ImportAsync();
            return Ok(new { success = true, imported });
        }
        catch (Exception ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
    }

    [HttpPost("update/check")]
    public async Task<ActionResult<UpdateInfo>> CheckUpdate()
    {
        var info = await _updateService.CheckForUpdatesAsync();
        return Ok(info);
    }

    [HttpPost("update/apply")]
    public async Task<ActionResult<UpdateResult>> ApplyUpdate()
    {
        var result = await _updateService.DownloadAndApplyAsync();
        if (result.Success)
            return Ok(result);
        return BadRequest(result);
    }

    /// <summary>
    /// 一键更新全部数据：检查远端 → 下载替换 → 重导 → 重算派生数据（相克矩阵 + 清空打击面缓存）。
    /// skipDownload=true 时跳过远端检查/下载，只做导入与派生重算。
    /// </summary>
    [HttpPost("update-all")]
    public async Task<ActionResult> UpdateAll([FromBody] UpdateAllRequest? req)
    {
        var stages = new List<object>();

        // 1. 远端数据集
        if (req?.SkipDownload == true)
        {
            stages.Add(new { stage = "download", ok = true, message = "已跳过远端下载" });
        }
        else
        {
            var info = await _updateService.CheckForUpdatesAsync();
            if (info.Error != null)
            {
                stages.Add(new { stage = "download", ok = false, message = "检查更新失败: " + info.Error });
            }
            else if (!info.HasUpdate)
            {
                stages.Add(new { stage = "download", ok = true, message = "数据集已是最新，跳过下载" });
            }
            else
            {
                var result = await _updateService.DownloadAndApplyAsync();
                if (result.Success)
                {
                    stages.Add(new { stage = "download", ok = true, message = "数据集下载并替换完成" });
                }
                else
                {
                    stages.Add(new { stage = "download", ok = false, message = "数据集更新失败: " + result.Error });
                    return Ok(new { ok = false, stages });
                }
            }
        }

        // 2. 导入（幂等：SHA 未变则跳过）
        try
        {
            var imported = await _importer.ImportAsync();
            stages.Add(new { stage = "import", ok = true, message = imported ? "数据导入完成" : "数据无变化，跳过导入" });
        }
        catch (Exception ex)
        {
            stages.Add(new { stage = "import", ok = false, message = "导入失败: " + ex.Message });
            return Ok(new { ok = false, stages });
        }

        // 3. 派生数据重算：受击相克矩阵 + 清空打击面缓存（下次查询按新数据重算）
        stages.Add(new { stage = "derive", ok = true, message = await RecomputeDerivedAsync() });

        return Ok(new { ok = true, stages });
    }

    /// <summary>只重算派生数据（相克矩阵 + 清空打击面缓存），不动数据集。</summary>
    [HttpPost("derive")]
    public async Task<ActionResult> Derive()
    {
        var message = await RecomputeDerivedAsync();
        return Ok(new { ok = !message.Contains("失败"), message });
    }

    private async Task<string> RecomputeDerivedAsync()
    {
        try
        {
            var chartPath = ResolveTypeChartPath();
            if (chartPath == null)
                return "typechart.json 未找到，相克矩阵跳过；打击面缓存已清空 " + _derived.ClearCoverage() + " 条";

            var json = await System.IO.File.ReadAllTextAsync(chartPath);
            var rows = await Task.Run(() => _derived.FillTypeEffectiveness(json));
            return $"相克矩阵 {rows} 行；打击面缓存已清空 {_derived.ClearCoverage()} 条";
        }
        catch (Exception ex)
        {
            return "派生重算失败: " + ex.Message;
        }
    }

    private static string? ResolveTypeChartPath()
    {
        foreach (var dir in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var p = Path.Combine(dir, "typechart.json");
            if (System.IO.File.Exists(p)) return p;
        }
        return null;
    }

    public class UpdateAllRequest
    {
        public bool SkipDownload { get; set; }
    }
}
