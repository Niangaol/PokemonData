using System.Text;
using System.Text.Json;
using PokemonDex.Core.Tests.Helpers;

namespace PokemonDex.Web.Tests.Helpers;

/// <summary>
/// Web 测试专用数据根：在 TestData 标准 7 只之上追加杰尼龟（水）、三地鼠（地面），
/// 并扩展 move_list.json（伤害计算需要多属性/变化/多段招）。
/// 不能直接改 TestData——DataImporterTests 断言标准夹具恰好 3 个招式。
/// </summary>
public static class WebFixture
{
    public const int PokemonCount = 9;

    public static string CreateDataRoot(string root)
    {
        TestData.CreateDataRoot(root);

        WriteMon(root, 7, "杰尼龟", "ゼニガメ", "Squirtle", new[] { "水" }, 1, 44, 48, 65, 50, 64, 43);
        WriteMon(root, 51, "三地鼠", "ダグトリオ", "Dugtrio", new[] { "地面" }, 1, 35, 100, 50, 30, 30, 50);
        // 妙蛙花追加 Mega 形态（含形态自带 Stats），用于形态相关用例
        WriteMon(root, 3, "妙蛙花", "フシギバナ", "Venusaur", new[] { "草", "毒" }, 1, 80, 82, 83, 100, 100, 80,
            ("超级妙蛙花", new[] { "草", "恶" }, 80, 120, 123, 125, 120, 90));

        // 重写 national.json / simple_pokedex.json 覆盖全部 9 只
        var all = new (int No, string Zh, string Ja, string En, string[] Types, int Gen)[]
        {
            (1, "妙蛙种子", "フシギダネ", "Bulbasaur", new[] { "草", "毒" }, 1),
            (2, "妙蛙草", "フシギソウ", "Ivysaur", new[] { "草", "毒" }, 1),
            (3, "妙蛙花", "フシギバナ", "Venusaur", new[] { "草", "毒" }, 1),
            (4, "小火龙", "ヒトカゲ", "Charmander", new[] { "火" }, 1),
            (7, "杰尼龟", "ゼニガメ", "Squirtle", new[] { "水" }, 1),
            (25, "皮卡丘", "ピカチュウ", "Pikachu", new[] { "电" }, 1),
            (51, "三地鼠", "ダグトリオ", "Dugtrio", new[] { "地面" }, 1),
            (150, "超梦", "ミュウツー", "Mewtwo", new[] { "超能力" }, 1),
            (152, "菊草叶", "チコリータ", "Chikorita", new[] { "草" }, 2),
        };
        File.WriteAllText(Path.Combine(root, "pokedex", "national.json"),
            JsonSerializer.Serialize(all.Select(s => new { id = $"{s.No:D4}", name = s.Zh, types = s.Types, gen = s.Gen })), Encoding.UTF8);
        File.WriteAllText(Path.Combine(root, "simple_pokedex.json"),
            JsonSerializer.Serialize(all.Select(s => new { index = $"{s.No:D4}", name_zh = s.Zh, name_jp = s.Ja, name_en = s.En })), Encoding.UTF8);

        // 重写 move_list.json：标准 3 招 + 伤害计算用招式
        var moves = new object[]
        {
            new { id = "1", name_zh = "拍击", name_jp = "はたく", name_en = "Pound", type = "一般", category = "物理", power = "40", accuracy = "100", pp = "35", description = "拍打。", generation = 1 },
            new { id = "31", name_zh = "连击", name_jp = "みだれづき", name_en = "Fury Attack", type = "一般", category = "物理", power = "25", accuracy = "85", pp = "20", description = "连续攻击。", generation = 1 },
            new { id = "33", name_zh = "撞击", name_jp = "たいあたり", name_en = "Tackle", type = "一般", category = "物理", power = "40", accuracy = "100", pp = "35", description = "撞击。", generation = 1 },
            new { id = "53", name_zh = "喷射火焰", name_jp = "かえんほうしゃ", name_en = "Flamethrower", type = "火", category = "特殊", power = "90", accuracy = "100", pp = "15", description = "喷射火焰。", generation = 1 },
            new { id = "57", name_zh = "冲浪", name_jp = "なみのり", name_en = "Surf", type = "水", category = "特殊", power = "90", accuracy = "100", pp = "15", description = "掀起大浪。", generation = 1 },
            new { id = "79", name_zh = "飞叶快刀", name_jp = "はっぱカッター", name_en = "Razor Leaf", type = "草", category = "物理", power = "55", accuracy = "95", pp = "25", description = "飞叶片。", generation = 1 },
            new { id = "85", name_zh = "十万伏特", name_jp = "10まんボルト", name_en = "Thunderbolt", type = "电", category = "特殊", power = "90", accuracy = "100", pp = "15", description = "强力电击。", generation = 1 },
            new { id = "89", name_zh = "猛撞", name_jp = "とっしん", name_en = "Take Down", type = "一般", category = "物理", power = "90", accuracy = "85", pp = "20", description = "猛撞。", generation = 1 },
            new { id = "106", name_zh = "变硬", name_jp = "かたくなる", name_en = "Harden", type = "一般", category = "变化", power = "—", accuracy = "—", pp = "30", description = "变硬身体。", generation = 1 },
            new { id = "200", name_zh = "地震", name_jp = "じしん", name_en = "Earthquake", type = "地面", category = "物理", power = "100", accuracy = "100", pp = "10", description = "地震。", generation = 1 },
            new { id = "411", name_zh = "龙之波动", name_jp = "りゅうのはどう", name_en = "Dragon Pulse", type = "龙", category = "特殊", power = "85", accuracy = "100", pp = "10", description = "龙之波动。", generation = 4 },
        };
        File.WriteAllText(Path.Combine(root, "move_list.json"),
            JsonSerializer.Serialize(moves), Encoding.UTF8);

        return root;
    }

    /// <summary>写出与真实数据集同构的单只宝可梦 JSON（结构与 TestData.BuildMinimalPokemonJson 一致）。
    /// megaForm 可选：附加一个特殊形态（raw forms 与 raw stats 各加一条，导入后 root Stats 为平铺 StatBlock 形状）。</summary>
    private static void WriteMon(string root, int no, string zh, string ja, string en, string[] types, int gen,
        int hp, int atk, int def, int spa, int spd, int spe,
        (string Name, string[] Types, int hp, int atk, int def, int spa, int spd, int spe)? megaForm = null)
    {
        var forms = (object)new[]
        {
            new { name = zh, types, height = "1.0m", weight = "10.0kg", image = $"{no:D4}-{zh}.png" }
        };
        var stats = (object)new[]
        {
            new { form = "一般", data = new
            {
                hp = $"{hp}", attack = $"{atk}", defense = $"{def}",
                sp_attack = $"{spa}", sp_defense = $"{spd}", speed = $"{spe}"
            } }
        };
        if (megaForm != null)
        {
            var (fn, ft, mhp, matk, mdef, mspa, mspd, mspe) = megaForm.Value;
            forms = new object[]
            {
                new { name = zh, types, height = "1.0m", weight = "10.0kg", image = $"{no:D4}-{zh}.png" },
                new { name = fn, types = ft, height = "1.2m", weight = "100.0kg", image = $"{no:D4}-{zh}.png" },
            };
            stats = new object[]
            {
                new { form = "一般", data = new
                {
                    hp = $"{hp}", attack = $"{atk}", defense = $"{def}",
                    sp_attack = $"{spa}", sp_defense = $"{spd}", speed = $"{spe}"
                } },
                new { form = fn, data = new
                {
                    hp = $"{mhp}", attack = $"{matk}", defense = $"{mdef}",
                    sp_attack = $"{mspa}", sp_defense = $"{mspd}", speed = $"{mspe}"
                } },
            };
        }

        var json = new
        {
            name_zh = zh,
            name_ja = ja,
            name_en = en,
            pokedex_id = $"{no:D4}",
            description = $"{zh}（{en}）是{gen}世代登场的宝可梦。",
            profile = $"{zh}的简介。",
            forms,
            stats,
            type_effectiveness = Array.Empty<object>(),
            pokedex_entries = new[]
            {
                new { name = "第一世代", versions = new[] { new { name = "红", group = "红/绿", text = $"{zh}的图鉴描述。" } } }
            },
            evolution_chains = Array.Empty<object>(),
            learnable_moves = new[]
            {
                new { form = "一般", data = new object[]
                {
                    new { level = "1", name = "撞击", type = "一般", category = "物理", power = "40", accuracy = "100", pp = "35" },
                } }
            },
            machine_moves = Array.Empty<object>(),
            egg_moves = Array.Empty<object>(),
            home_images = new[] { new { name = zh, image = $"{no:D4}-{zh}.png", shiny = $"{no:D4}-{zh}-shiny.png" } },
        };
        File.WriteAllText(Path.Combine(root, "pokemon", $"{no:D4}-{zh}.json"),
            JsonSerializer.Serialize(json), Encoding.UTF8);

        // 补两张小图，供 /api/pokemon/{no}/image 与前端 <img> 使用
        File.WriteAllBytes(Path.Combine(root, "images", "official", $"{no:D4}-{zh}.png"), new byte[] { 7, 8, 9 });
        File.WriteAllBytes(Path.Combine(root, "images", "home", $"{no:D4}-{zh}.png"), new byte[] { 1, 2, 3 });
    }
}

/// <summary>Web 测试环境：扩展数据根（9 只 + 11 招式）+ 临时 SQLite。</summary>
public sealed class WebTestEnvironment : IDisposable
{
    public string Root { get; }
    public string DataRoot { get; }
    public string DbPath { get; }
    public string ConnectionString { get; }

    public WebTestEnvironment()
    {
        Root = Path.Combine(Path.GetTempPath(), "pokemondex-webtests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        DataRoot = Path.Combine(Root, "data");
        Directory.CreateDirectory(DataRoot);
        WebFixture.CreateDataRoot(DataRoot);
        DbPath = Path.Combine(Root, "test.db");
        ConnectionString = PokemonDex.Core.Data.PokedexPaths.GetConnectionString(DbPath);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Root))
                Directory.Delete(Root, true);
        }
        catch
        {
            // 忽略清理失败
        }
    }
}
