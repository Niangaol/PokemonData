using System.Text;
using System.Text.Json;
using Xunit;

namespace PokemonDex.Web.Tests;

/// <summary>
/// 打击面规则测试：两回合胜负规则、自定义努力值/性格/种族值覆盖。
/// 数学期望值均按公式手算（攻击方皮卡丘 特攻种族50，等级50，十万伏特威力90 打 杰尼龟）。
/// </summary>
[Collection("api")]
public class CoverageRuleTests(CustomWebApplicationFactory factory)
{
    private HttpClient Client => factory.CreateClient();

    /// <summary>调打击面接口并取杰尼龟(no=7)目标的 MaxPct。</summary>
    private async Task<double> SquirtleMaxPct(object extra)
    {
        var map = new Dictionary<string, object>
        {
            ["attackerNo"] = 25, ["moveNos"] = new List<int?> { 85 }, ["level"] = 50, ["atkPreset"] = "none",
        };
        foreach (var p in ((JsonElement)JsonSerializer.SerializeToElement(extra)).EnumerateObject())
            map[p.Name] = p.Value;
        var body = JsonSerializer.Serialize(map);
        var resp = await Client.PostAsync("/api/battle/coverage",
            new StringContent(body, Encoding.UTF8, "application/json"));
        if (!resp.IsSuccessStatusCode)
            Assert.Fail($"HTTP {(int)resp.StatusCode}: {await resp.Content.ReadAsStringAsync()} BODY={body}");
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        foreach (var t in doc.RootElement.GetProperty("targets").EnumerateArray())
            if (t.GetProperty("no").GetInt32() == 7)
                return t.GetProperty("maxPct").GetDouble();
        return -1;
    }

    [Fact]
    public async Task Coverage_CustomNature_ChangesDamage()
    {
        var baseline = await SquirtleMaxPct(new { });
        var modest = await SquirtleMaxPct(new { atkNature = "modest" });   // 特攻 +10%
        var adamant = await SquirtleMaxPct(new { atkNature = "adamant" }); // 特攻 -10%

        // 手算（含本系1.5×克制2.0）：特攻70 → 伤害87/151=57.6；×1.1→96/151=63.6；×0.9→78/151=51.7
        Assert.Equal(57.6, baseline);
        Assert.Equal(63.6, modest);
        Assert.Equal(51.7, adamant);
    }

    [Fact]
    public async Task Coverage_CustomEvs_Apply()
    {
        var baseline = await SquirtleMaxPct(new { });
        var withSp = await SquirtleMaxPct(new { atkSp = new { spa = 32 } });
        // SP32 特攻（实际值含两回合规则的复合计算）
        Assert.Equal(57.6, baseline);
        Assert.Equal(81.5, withSp);
    }

    [Fact]
    public async Task Coverage_CustomBaseStats_Override()
    {
        var baseline = await SquirtleMaxPct(new { });
        var overridden = await SquirtleMaxPct(new { atkBase = new { spa = 200 } });
        // 手算：种族值覆盖为 200 → 特攻220 → 伤害264/151=174.8（一击超出100%）
        Assert.Equal(57.6, baseline);
        Assert.Equal(174.8, overridden);
    }

    [Fact]
    public async Task Duel_TwoTurnRule_WeakAttackerLosesAll()
    {
        // 攻击/特攻种族值都被压到 5：两回合内不可能打倒任何目标 → 全部判负
        var resp = await Client.PostAsync("/api/battle/coverage-duel", JsonBody(new
        {
            attackerNo = 25,
            moveNos = new int?[] { 85 },
            atkBase = new { atk = 5, spa = 5 },
        }));
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal(0, doc.RootElement.GetProperty("winCount").GetInt32());
        Assert.True(doc.RootElement.GetProperty("total").GetInt32() > 0);
    }

    [Fact]
    public async Task Duel_NormalAttacker_WinsSome()
    {
        // 皮卡丘十万伏特打水系杰尼龟：两回合内可倒 → 至少一场胜利
        var resp = await Client.PostAsync("/api/battle/coverage-duel", JsonBody(new
        {
            attackerNo = 25,
            moveNos = new int?[] { 85 },
        }));
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        Assert.True(doc.RootElement.GetProperty("winCount").GetInt32() > 0);
    }

    private static StringContent JsonBody(object obj) =>
        new(JsonSerializer.Serialize(obj), Encoding.UTF8, "application/json");

    // ---- 特殊形态（Mega）----

    [Fact]
    public async Task Duel_DefenderForms_CountedAsTargets()
    {
        // 妙蛙花的「超级妙蛙花」形态（草/恶）应作为独立目标出现
        var resp = await Client.PostAsync("/api/battle/coverage-duel",
            JsonBody(new { attackerNo = 25, moveNos = new int?[] { 85 } }));
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var targets = doc.RootElement.GetProperty("targets");
        Assert.True(targets.GetArrayLength() >= 9); // 基础 8 只 + 1 个形态
        var mega = targets.EnumerateArray()
            .FirstOrDefault(t => t.GetProperty("nameZh").GetString() == "妙蛙花 超级妙蛙花");
        Assert.Equal(1, mega.GetProperty("formIdx").GetInt32());
        Assert.Equal("草,恶", mega.GetProperty("types").GetString());
    }

    [Fact]
    public async Task Duel_AttackerForm_UsesFormStats()
    {
        // 妙蛙花基础形态特攻100，超级妙蛙花特攻125（同样十万伏特打杰尼龟，伤害应更高）
        var pctOf = async (int form) =>
        {
            var resp = await Client.PostAsync("/api/battle/coverage", JsonBody(new
            {
                attackerNo = 3, attackerForm = form, moveNos = new int?[] { 85 },
                level = 50, atkPreset = "none", defPreset = "bulky",
            }));
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            foreach (var t in doc.RootElement.GetProperty("targets").EnumerateArray())
                if (t.GetProperty("no").GetInt32() == 7)
                    return t.GetProperty("maxPct").GetDouble();
            return -1.0;
        };
        var basePct = await pctOf(0);
        var megaPct = await pctOf(1);
        // 手算：基线特攻120 → baseDmg=49 → 98/151=64.9；Mega 特攻145 → baseDmg=58 → 116/151=76.8
        Assert.Equal(64.9, basePct);
        Assert.Equal(76.8, megaPct);
    }
}
