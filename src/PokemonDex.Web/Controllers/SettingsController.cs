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

    public SettingsController(
        PokedexRepository repo,
        DataImporter importer,
        IUpdateService updateService,
        IAppSettings settings,
        IAssistantProvider assistant)
    {
        _repo = repo;
        _importer = importer;
        _updateService = updateService;
        _settings = settings;
        _assistant = assistant;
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
            ollamaUrl = ollama
        });
    }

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
}
