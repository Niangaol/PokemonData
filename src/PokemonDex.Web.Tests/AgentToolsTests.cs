using System.Text.Json;
using Microsoft.Data.Sqlite;
using PokemonDex.Core.Ai;
using PokemonDex.Core.Data;
using PokemonDex.Web.Controllers;
using PokemonDex.Web.Tests.Helpers;
using Xunit;

namespace PokemonDex.Web.Tests;

/// <summary>
/// Agent 工具单测：直接调用 ChatController.ExecuteTool 的各工具实现。
/// ExecuteTool 内部经 PokedexPaths 读取 POKEMON_DB_PATH/POKEMON_DATA_DIR，
/// 必须先让 factory 宿主启动完成（导入夹具数据），因此注入 factory 并 CreateClient。
/// </summary>
[Collection("api")]
public class AgentToolsTests(CustomWebApplicationFactory factory)
{
    private readonly ChatController _ctrl = Create(factory);

    private static ChatController Create(CustomWebApplicationFactory factory)
    {
        factory.CreateClient(); // 触发宿主启动 + 自动导入夹具数据
        return new ChatController(new NullAssistantProvider());
    }

    private string Run(string name, object args) =>
        _ctrl.ExecuteTool(name, JsonSerializer.SerializeToElement(args));

    // ---- search_pokemon：筛选/排序/属性 ----
    [Fact]
    public void SearchPokemon_ByQuery_FindsPikachu()
    {
        var r = Run("search_pokemon", new { q = "皮卡" });
        Assert.Contains("#25 皮卡丘", r);
        Assert.Contains("合计320", r);
    }

    [Fact]
    public void SearchPokemon_ByTypeFilterSorted()
    {
        var r = Run("search_pokemon", new { type = "草", sort = "stat_total", limit = 10 });
        // 草属性: 妙蛙种子318/妙蛙草405/妙蛙花525/菊草叶318 → 第一行应为妙蛙花
        Assert.Contains("共 4 只符合", r);
        var firstLine = r.Split('\n')[1];
        Assert.Contains("妙蛙花", firstLine);
    }

    [Fact]
    public void SearchPokemon_ByGen_ReturnsChikorita()
    {
        var r = Run("search_pokemon", new { gen = 2 });
        Assert.Contains("#152 菊草叶", r);
    }

    [Fact]
    public void SearchPokemon_SpeedRanking_Descending()
    {
        var r = Run("search_pokemon", new { sort = "speed", limit = 3 });
        var lines = r.Split('\n');
        // 夹具速度前三: 超梦130 > 皮卡丘90 > 小火龙65
        Assert.Contains("超梦", lines[1]);
        Assert.Contains("皮卡丘", lines[2]);
        var speedOf = (string s) => int.Parse(s.Split("速")[^1].Split(' ')[0]);
        Assert.True(speedOf(lines[1]) >= speedOf(lines[2]));
    }

    // ---- get_pokemon：全量资料 ----
    [Fact]
    public void GetPokemon_ReturnsStats_Abilities_TypeChart_Moves()
    {
        var r = Run("get_pokemon", new { no = 25 });
        Assert.Contains("#25 皮卡丘", r);
        Assert.Contains("HP35 攻55 防40 特攻50 特防50 速90 合计320", r);
        Assert.Contains("特性: 茂盛", r);              // 夹具特性（真实数据集里皮卡丘为静电）
        Assert.Contains("地面×2", r);                  // 电属性受击相克（现算）
        Assert.Contains("速度排名", r);
        Assert.Contains("招式表: 升级", r);
        Assert.Contains("撞击", r); // 夹具学习招式
        Assert.Contains("猛撞", r); // 威力代表
    }

    [Fact]
    public void GetPokemon_ByName_Works()
    {
        var r = Run("get_pokemon", new { name = "妙蛙花" });
        Assert.Contains("#3 妙蛙花", r);
    }

    [Fact]
    public void GetPokemon_NotFound_ReturnsMessage()
    {
        Assert.Equal("未找到该宝可梦", Run("get_pokemon", new { no = 9999 }));
    }

    // ---- 招式 ----
    [Fact]
    public void SearchMove_ReturnsDescription()
    {
        var r = Run("search_move", new { q = "十万伏特" });
        Assert.Contains("No.85 十万伏特", r);
        Assert.Contains("电·特殊", r);
    }

    [Fact]
    public void GetMove_ReturnsFullDetails()
    {
        var r = Run("get_move", new { no = 85 });
        Assert.Contains("十万伏特", r);
        Assert.Contains("威力:90", r);
        Assert.Contains("效果:", r);
    }

    // ---- 特性 ----
    [Fact]
    public void SearchAbility_FindsOvergrow()
    {
        var r = Run("search_ability", new { q = "茂盛" });
        Assert.Contains("茂盛", r);
        Assert.Contains("Overgrow", r);
    }

    // ---- 伤害 ----
    [Fact]
    public void CalcDamage_ByNos_MatchesBaseline()
    {
        // 与 DamageCalcTests 同一基线：小火龙 撞击 → 皮卡丘 = [19..23]
        var r = Run("calc_damage", new { attackerNo = 4, defenderNo = 25, moveNo = 33 });
        Assert.Contains("伤害 19~23", r);
        Assert.Contains("正常", r);
    }

    [Fact]
    public void CalcDamage_ByNames_WithWeather()
    {
        var r = Run("calc_damage", new
        {
            attackerName = "杰尼龟",
            moveName = "喷射火焰",
            defenderName = "妙蛙花",
            weather = "sun"
        });
        // eff 2 × 天气 1.5 → [63..75]
        Assert.Contains("效果绝佳", r);
        Assert.Contains("63~75", r);
        Assert.Contains("天气x1.5", r);
    }

    [Fact]
    public void CalcDamage_Immunity()
    {
        var r = Run("calc_damage", new { attackerName = "皮卡丘", moveName = "十万伏特", defenderName = "三地鼠" });
        Assert.Contains("无效", r);
        Assert.Contains("0~0", r);
    }

    [Fact]
    public void CalcDamage_MissingArgs_ReturnsHint()
    {
        var r = Run("calc_damage", new { attackerNo = 4 });
        Assert.Contains("需要", r);
    }

    // ---- 打击面 ----
    [Fact]
    public void CalcCoverage_SumsAllTargets()
    {
        // 皮卡丘 十万伏特：对 8 只目标，杰尼龟(水)被克制
        var r = Run("calc_coverage", new { attackerNo = 25, moveNos = new[] { 85 } });
        Assert.Contains("检查 8 只目标", r);
        Assert.Contains("效果拔群 1 只", r);          // 杰尼龟
        Assert.Contains("杰尼龟", r);                  // 最佳目标
    }

    [Fact]
    public void CalcCoverage_RequiresMoves()
    {
        var r = Run("calc_coverage", new { attackerNo = 25 });
        Assert.Contains("moveNos", r);
    }

    // ---- 速度线 ----
    [Fact]
    public void SpeedTiers_ChampionsData_AndFormulaFallback()
    {
        // 皮卡丘在 championslab 名单内 → 走官方速度线（base 90：无SP 110 / 满SP 142 / +性格 156）
        var r = Run("speed_tiers", new { no = 25 });
        Assert.Contains("冠军双打速度线", r);
        Assert.Contains("种族速度 90", r);
        Assert.Contains("满SP 142", r);
        Assert.Contains("+性格满SP 156", r);
        Assert.Contains("无SP 110", r);

        // 超梦不在 champions 名单 → 落到公式估算，仍给全图鉴排名
        var r2 = Run("speed_tiers", new { no = 150 });
        Assert.Contains("全图鉴第 1/1025", r2);
    }

    // ---- 相性 ----
    [Fact]
    public void TypeEffect_Multiplier()
    {
        var r = Run("type_effect", new { atkType = "电", defTypes = new[] { "水", "飞行" } });
        Assert.Contains("x4", r);                              // 2 × 2（飞行弱电）
    }

    [Fact]
    public void UnknownTool_ReturnsName()
    {
        Assert.Contains("未知工具", Run("nope", new { }));
    }
}
