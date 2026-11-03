using Microsoft.AspNetCore.Mvc;
using PokemonDex.Core.Reference;
using PokemonDex.Web.Combat;

namespace PokemonDex.Web.Controllers;

[ApiController]
[Route("api/reference")]
public class ReferenceController : ControllerBase
{
    private readonly ReferenceCatalog _reference;

    public ReferenceController(ReferenceCatalog reference) => _reference = reference;

    [HttpGet("moves")]
    public IActionResult Moves(
        [FromQuery] string? q,
        [FromQuery] string? type,
        [FromQuery] string? category,
        [FromQuery] int? generation,
        [FromQuery] int? powerMin,
        [FromQuery] int? powerMax,
        [FromQuery] bool hasDetail = false,
        [FromQuery] bool damagingOnly = false,
        [FromQuery] string? flag = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 60,
        [FromQuery] string sort = "no")
    {
        var result = _reference.Moves.Search(new MoveQuery
        {
            Q = q,
            Type = type,
            Category = category,
            Generation = generation,
            PowerMin = powerMin,
            PowerMax = powerMax,
            HasDetail = hasDetail,
            DamagingOnly = damagingOnly,
            Flag = flag,
            Page = page,
            PageSize = pageSize,
            Sort = sort
        });
        return Ok(new
        {
            result.Total,
            result.Page,
            result.PageSize,
            result.Available,
            result.Note,
            result.Facets,
            items = result.Items.Select(ToMoveSummary)
        });
    }

    [HttpGet("moves/{no:int}")]
    public IActionResult Move(int no)
    {
        var move = _reference.Moves.Get(no);
        if (move == null) return NotFound(new { message = "未找到该招式" });
        return Ok(new
        {
            move.No,
            move.NameZh,
            move.NameEn,
            move.NameJa,
            move.Type,
            move.Category,
            move.Power,
            move.Accuracy,
            move.Pp,
            move.PpMax,
            move.PowerText,
            move.AccuracyText,
            move.PpText,
            move.Generation,
            move.IsZ,
            move.IsDamaging,
            move.HasDetail,
            move.ShortEffect,
            move.Range,
            move.Intro,
            move.AdditionalEffect,
            move.Details,
            move.MoveChanges,
            move.EffectFlags,
            move.Aliases,
            holderCount = move.Holders.Total,
            move.Holders,
            note = move.HasDetail ? null : "该招式暂无完整资料，仅显示基础数据。"
        });
    }

    [HttpGet("abilities")]
    public IActionResult Abilities(
        [FromQuery] string? q,
        [FromQuery] int? generation,
        [FromQuery] bool hasDetail = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 60,
        [FromQuery] string sort = "id")
    {
        var result = _reference.Abilities.Search(new AbilityQuery
        {
            Q = q,
            Generation = generation,
            HasDetail = hasDetail,
            Page = page,
            PageSize = pageSize,
            Sort = sort
        });
        return Ok(new
        {
            result.Total,
            result.Page,
            result.PageSize,
            result.Available,
            result.Note,
            result.Facets,
            items = result.Items.Select(a => new
            {
                a.Id,
                a.NameZh,
                a.NameEn,
                a.NameJa,
                a.Description,
                a.CommonCount,
                a.HiddenCount,
                a.Generation,
                a.HasDetail,
                pokemonCount = a.Pokemon.Count,
                shortEffect = a.Introduction ?? a.Description
            })
        });
    }

    [HttpGet("abilities/{id}")]
    public IActionResult Ability(string id)
    {
        var ability = _reference.Abilities.Get(id);
        if (ability == null) return NotFound(new { message = "未找到该特性" });
        return Ok(new
        {
            ability.Id,
            ability.NameZh,
            ability.NameEn,
            ability.NameJa,
            ability.Description,
            ability.CommonCount,
            ability.HiddenCount,
            ability.Generation,
            ability.Caption,
            ability.HasDetail,
            ability.BasicInfo,
            ability.Introduction,
            ability.Effect,
            ability.Pokemon,
            note = ability.HasDetail ? null : "该特性暂无完整机制资料，仅显示短描述。"
        });
    }

    [HttpGet("items")]
    public IActionResult Items(
        [FromQuery] string? q,
        [FromQuery] string? category,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 60,
        [FromQuery] string sort = "name")
    {
        var result = _reference.Items.Search(new ItemQuery
        {
            Q = q,
            Category = category,
            Page = page,
            PageSize = pageSize,
            Sort = sort
        });
        return Ok(new
        {
            result.Total,
            result.Page,
            result.PageSize,
            result.Available,
            result.Note,
            result.Facets,
            items = result.Items.Select(ToItem)
        });
    }

    [HttpGet("items/{key}")]
    public IActionResult Item(string key)
    {
        var item = _reference.Items.Get(key);
        if (item == null) return NotFound(new { message = "未找到该道具" });
        return Ok(ToItem(item));
    }

    [HttpGet("combat-options")]
    public IActionResult CombatOptions()
    {
        return Ok(new
        {
            engineVersion = DamageEngine.Version,
            abilities = ModifierRegistry.Abilities,
            items = ModifierRegistry.Items,
            natures = ModifierRegistry.Natures,
            weathers = ModifierRegistry.Weathers,
            terrains = ModifierRegistry.Terrains
        });
    }

    private static object ToMoveSummary(MoveReference move) => new
    {
        move.No,
        move.NameZh,
        move.NameEn,
        move.NameJa,
        move.Type,
        move.Category,
        move.Power,
        move.Accuracy,
        move.Pp,
        move.PpMax,
        move.PowerText,
        move.AccuracyText,
        move.PpText,
        move.Generation,
        move.IsZ,
        move.IsDamaging,
        move.HasDetail,
        shortEffect = move.ShortEffect,
        move.Range,
        move.EffectFlags
    };

    private static object ToItem(ItemReference item) => new
    {
        item.Key,
        item.NameZh,
        item.NameEn,
        item.NameJa,
        item.Category,
        item.CategoryPath,
        item.Descriptions,
        item.Description,
        item.Icon,
        item.IconUrl
    };
}
