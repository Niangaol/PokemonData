using System.Text.Json;
using Microsoft.Data.Sqlite;
using PokemonDex.Core.Data;
using PokemonDex.Web.Controllers;
using PokemonDex.Web.Tests.Helpers;
using Xunit;

namespace PokemonDex.Web.Tests;

/// <summary>夹具：导入一次扩展数据根（9 只 + 11 招式），供伤害计算查询。</summary>
public sealed class DamageDbFixture : IDisposable
{
    public WebTestEnvironment Env { get; } = new();
    public string ConnectionString => Env.ConnectionString;

    public DamageDbFixture()
    {
        new DataImporter(Env.DataRoot, Env.ConnectionString).ImportAsync().GetAwaiter().GetResult();
    }

    public void Dispose() => Env.Dispose();
}

/// <summary>
/// 伤害计算单元测试：直接静态调用 BattleController.DamageCore。
/// 等级 50、无修正时的期望值均按代码公式手工推算（公式：base2=2L/5+2，
/// dmg=floor(floor(floor(base2*P*A/D)/50)+2)，再乘 mod 与随机 85%~100%）。
/// </summary>
public class DamageCalcTests : IClassFixture<DamageDbFixture>
{
    private readonly DamageDbFixture _fx;

    public DamageCalcTests(DamageDbFixture fx) => _fx = fx;

    private JsonElement Calc(Action<BattleController.DamageRequest>? cfg = null)
    {
        var req = new BattleController.DamageRequest
        {
            AttackerNo = 4, DefenderNo = 25, MoveNo = 33 // 默认：小火龙 撞击 → 皮卡丘
        };
        cfg?.Invoke(req);
        using var conn = new SqliteConnection(_fx.ConnectionString);
        conn.Open();
        var res = BattleController.DamageCore(conn, req);
        Assert.NotNull(res);
        return JsonSerializer.SerializeToElement(res!);
    }

    private static double Num(JsonElement el, string name) => el.GetProperty(name).GetDouble();

    // 基线（SP 模型：IV31 + 槽位 SP×2）：小火龙(52物攻) 撞击40 → 皮卡丘(40防御, HP35)：
    // Att=72 Dfd=60 dHP=110，core=23 → 随机 85%~100% → [19..23]
    [Fact]
    public void BasicPhysical_RandomRange_MaxHp_And16Rolls()
    {
        var d = Calc();
        Assert.Equal(19, Num(d, "minDamage"));
        Assert.Equal(23, Num(d, "maxDamage"));
        Assert.Equal(110, Num(d, "defenderMaxHp"));
        Assert.Equal(16, d.GetProperty("damages").GetArrayLength());
        Assert.Equal(19, d.GetProperty("damages")[0].GetInt32());
        Assert.Equal(23, d.GetProperty("damages")[15].GetInt32());
        Assert.Equal(1, Num(d, "effectiveness"));
        Assert.Equal(1, Num(d, "stab"));
    }

    // 电打水 2 倍 + 皮卡丘本系 1.5：Att=55 core=33 ×3 → [84..99]
    [Fact]
    public void TypeAdvantage_DoubleAgainstWater()
    {
        var d = Calc(r => { r.AttackerNo = 25; r.MoveNo = 85; r.DefenderNo = 7; });
        Assert.Equal(2, Num(d, "effectiveness"));
        Assert.Equal(1.5, Num(d, "stab"));
        Assert.Equal(89, Num(d, "minDamage"));
        Assert.Equal(105, Num(d, "maxDamage"));
        Assert.Equal(119, Num(d, "defenderMaxHp"));
    }

    // 电打地面免疫：伤害全 0，不可能击倒
    [Fact]
    public void Immunity_ZeroDamage()
    {
        var d = Calc(r => { r.AttackerNo = 25; r.MoveNo = 85; r.DefenderNo = 51; });
        Assert.Equal(0, Num(d, "effectiveness"));
        Assert.Equal(0, Num(d, "minDamage"));
        Assert.Equal(0, Num(d, "maxDamage"));
        Assert.Equal("无效", d.GetProperty("effectivenessText").GetString());
        Assert.False(d.GetProperty("possibleKo").GetBoolean());
    }

    // 电打草 0.5（皮卡丘本系 1.5 → mod 0.75）：core=22 → [14..16]
    [Fact]
    public void Resistance_HalfDamage()
    {
        var d = Calc(r => { r.AttackerNo = 25; r.MoveNo = 85; r.DefenderNo = 3; });
        Assert.Equal(0.5, Num(d, "effectiveness"));
        Assert.Equal(15, Num(d, "minDamage"));
        Assert.Equal(18, Num(d, "maxDamage"));
        Assert.Equal("被抵抗", d.GetProperty("effectivenessText").GetString());
    }

    // 本系 × 克制：妙蛙花(82→102物攻) 飞叶快刀55 → 杰尼龟(65→70防御)：core=37 ×3.0 → [94..111]
    [Fact]
    public void Stab_MultipliesDamage_And_AccuracyPassthrough()
    {
        var d = Calc(r => { r.AttackerNo = 3; r.MoveNo = 79; r.DefenderNo = 7; });
        Assert.Equal(1.5, Num(d, "stab"));
        Assert.Equal(94, Num(d, "minDamage"));
        Assert.Equal(111, Num(d, "maxDamage"));
        Assert.Contains("本系x1.5", d.GetProperty("mods").EnumerateArray().Select(m => m.GetString()!));
        Assert.Equal(95, d.GetProperty("accuracy").GetInt32());
    }

    [Theory]
    [InlineData("adamant", 21, 25)]   // 物攻 +10%：Att=79 → core 25
    [InlineData("modest", 17, 20)]    // 物攻 -10%：Att=64 → core 20
    public void Nature_ModifiesPhysicalDamage(string nature, int min, int max)
    {
        var d = Calc(r => r.Nature = nature);
        Assert.Equal(min, Num(d, "minDamage"));
        Assert.Equal(max, Num(d, "maxDamage"));
    }

    // 命玉 ×1.3：core 23 → [25..29]
    [Fact]
    public void Item_LifeOrb_BoostsDamage()
    {
        var d = Calc(r => r.Item = "life-orb");
        Assert.Equal(25, Num(d, "minDamage"));
        Assert.Equal(29, Num(d, "maxDamage"));
    }

    // 灼伤物理减半：core 23 → [9..11]
    [Fact]
    public void Burn_HalvesPhysicalDamage()
    {
        var d = Calc(r => r.AttackerBurned = true);
        Assert.Equal(9, Num(d, "minDamage"));
        Assert.Equal(11, Num(d, "maxDamage"));
    }

    // 暴击 ×1.5：23×1.5=34.5 → [29..34]
    [Fact]
    public void Crit_Multiplies15()
    {
        var d = Calc(r => r.Crit = true);
        Assert.Equal(29, Num(d, "minDamage"));
        Assert.Equal(34, Num(d, "maxDamage"));
        Assert.Contains("会心x1.5", d.GetProperty("mods").EnumerateArray().Select(m => m.GetString()!));
    }

    // 攻 +2 级 → 伤害 ×2；防御 +2 级（对方防御被压低）→ 伤害 ×2：core 46 → [39..46]
    [Theory]
    [InlineData(2, 0)]
    [InlineData(0, 2)]
    public void StatBoosts_DoubleDamage(int atkBoost, int defBoost)
    {
        var d = Calc(r => { r.AtkBoost = atkBoost; r.DefBoost = defBoost; });
        Assert.Equal(37, Num(d, "minDamage"));
        Assert.Equal(44, Num(d, "maxDamage"));
    }

    // 特攻 +2 级：十万伏特 → 杰尼龟：Att=110 core=65 ×(2克制×1.5本系)=3 → [165..195]
    [Fact]
    public void SpaBoost_AmplifiesSpecialDamage()
    {
        var d = Calc(r => { r.AttackerNo = 25; r.MoveNo = 85; r.DefenderNo = 7; r.SpaBoost = 2; });
        Assert.Equal(173, Num(d, "minDamage"));
        Assert.Equal(204, Num(d, "maxDamage"));
    }

    // 晴天火招 ×1.5 / 雨天火招 ×0.5：杰尼龟 喷射火焰 → 妙蛙花（eff 2，无本系）
    // core=22：晴 mod3 → [56..66]；雨 mod1 → [18..22]
    [Theory]
    [InlineData("sun", 63, 75)]
    [InlineData("rain", 21, 25)]
    public void Weather_ModifiesFireDamage(string weather, int min, int max)
    {
        var d = Calc(r => { r.AttackerNo = 7; r.MoveNo = 53; r.DefenderNo = 3; r.Weather = weather; });
        Assert.Equal(min, Num(d, "minDamage"));
        Assert.Equal(max, Num(d, "maxDamage"));
    }

    // 薄雾场地龙招减半：超梦(特攻154→159) 龙之波动85 → 皮卡丘(特防50→55)：
    // core=110：无场地 [93..110]；薄雾 [46..55]
    [Theory]
    [InlineData("", 79, 94)]
    [InlineData("misty", 39, 47)]
    public void Terrain_Misty_HalvesDragonDamage(string terrain, int min, int max)
    {
        var d = Calc(r =>
        {
            r.AttackerNo = 150;
            r.MoveNo = 411;
            r.Terrain = terrain.Length == 0 ? null : terrain;
        });
        Assert.Equal(min, Num(d, "minDamage"));
        Assert.Equal(max, Num(d, "maxDamage"));
    }

    // 猛火特性只在 HP≤1/3 生效：小火龙 喷射火焰 → 妙蛙花：
    // core 28 ×(1.5本系×2克制×1.5猛火)=4.5 → [107..126]
    [Fact]
    public void Ability_Blaze_BoostsFireMove_OnlyAtLowHp()
    {
        var d = Calc(r => { r.MoveNo = 53; r.DefenderNo = 3; r.Ability = "blaze"; r.AttackerHpPercent = 30; });
        Assert.Equal(107, Num(d, "minDamage"));
        Assert.Equal(126, Num(d, "maxDamage"));
        Assert.Contains("进攻特性x1.5", d.GetProperty("mods").EnumerateArray().Select(m => m.GetString()!));

        var fullHp = Calc(r => { r.MoveNo = 53; r.DefenderNo = 3; r.Ability = "blaze"; });
        Assert.Equal(71, Num(fullHp, "minDamage"));
        Assert.Equal(84, Num(fullHp, "maxDamage"));
    }

    // 毅力：抵消灼伤减半并提供 1.5 倍物理加成 → [29..34]
    [Fact]
    public void Ability_Guts_OffsetBurn()
    {
        var d = Calc(r => { r.AttackerBurned = true; r.Ability = "guts"; });
        Assert.Equal(29, Num(d, "minDamage"));
        Assert.Equal(34, Num(d, "maxDamage"));
    }

    // 2–5 段「连击」按每段区间累计：单段 8~10 × 2~5 段 → [16..50]；
    // 期望次数 3.1 只用于期望序列，不再把单次区间整体放大。
    [Fact]
    public void MultiHit_SumsPerHitRange()
    {
        var d = Calc(r => { r.AttackerNo = 25; r.MoveNo = 31; r.DefenderNo = 3; });
        Assert.Equal(16, Num(d, "minDamage"));
        Assert.Equal(50, Num(d, "maxDamage"));
        Assert.Equal(3.1, d.GetProperty("hits").GetProperty("expected").GetDouble());
        Assert.Contains("连续攻击x3.1", d.GetProperty("mods").EnumerateArray().Select(m => m.GetString()!));
    }

    // SP：攻击 32（Champions 单项上限；槽位贡献 64）→ Att=104 → core 32 → [27..32]
    [Fact]
    public void AtkSp_32_BoostsDamage()
    {
        var d = Calc(r => r.AtkSp = new Dictionary<string, int> { ["atk"] = 32 });
        Assert.Equal(27, Num(d, "minDamage"));
        Assert.Equal(32, Num(d, "maxDamage"));
        Assert.Equal(104, Num(d, "atkUsed"));
    }

    // 防守方 HP32/防御32 → HP=142、防御=92 → [12..15]
    [Fact]
    public void DefSp_ChangeBulk()
    {
        var d = Calc(r => r.DefSp = new Dictionary<string, int> { ["hp"] = 32, ["def"] = 32 });
        Assert.Equal(142, Num(d, "defenderMaxHp"));
        Assert.Equal(12, Num(d, "minDamage"));
        Assert.Equal(15, Num(d, "maxDamage"));
    }

    // 变化招（威力 —）不参与伤害列表；不存在的招式返回 null
    [Fact]
    public void StatusOrUnknownMove_ReturnsNull()
    {
        using var conn = new SqliteConnection(_fx.ConnectionString);
        conn.Open();
        Assert.Null(BattleController.DamageCore(conn, new BattleController.DamageRequest
        {
            AttackerNo = 3, DefenderNo = 25, MoveNo = 106 // 变硬
        }));
        Assert.Null(BattleController.DamageCore(conn, new BattleController.DamageRequest
        {
            AttackerNo = 3, DefenderNo = 25, MoveNo = 9999
        }));
    }

    // 属性表工具函数：中文→英文映射与双防组合倍率
    [Fact]
    public void ToEn_And_Effectiveness_ChartMath()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "typechart.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var chart = doc.RootElement.Clone();

        Assert.Equal("fire", BattleController.ToEn(chart, "火"));
        Assert.Equal("unknown-x", BattleController.ToEn(chart, "unknown-x")); // 未知名原样返回

        // 一般 打 岩石+钢 = 0.5×0.5 = 0.25；电 打 地面 = 0
        Assert.Equal(0.25, BattleController.Effectiveness(chart, "normal", new[] { "rock", "steel" }));
        Assert.Equal(0, BattleController.Effectiveness(chart, "electric", new[] { "ground" }));
        Assert.Equal(1, BattleController.Effectiveness(chart, "normal", new[] { "no-such-type" })); // 未知防型按 1 计
    }
}
