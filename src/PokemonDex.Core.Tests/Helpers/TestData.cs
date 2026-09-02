using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace PokemonDex.Core.Tests.Helpers;

/// <summary>
/// 测试数据构造器：在临时目录生成一个与真实数据集格式一致的最小数据根目录，
/// 以及用于同步测试的 tar.gz fixture。全程无网。
/// </summary>
public static class TestData
{
    public static readonly string[] AllTypes =
    {
        "一般", "格斗", "飞行", "毒", "地面", "岩石", "虫", "幽灵", "钢",
        "火", "水", "草", "电", "超能力", "冰", "龙", "恶", "妖精"
    };

    private sealed record PokemonSpec(
        int No, string Zh, string Ja, string En, string[] Types, int Gen,
        int Hp, int Atk, int Def, int Spa, int Spd, int Spe,
        double HeightM, double WeightKg, string Color, string Category, string CatchRate);

    private static readonly PokemonSpec[] StandardPokemon =
    {
        new(1, "妙蛙种子", "フシギダネ", "Bulbasaur", new[] { "草", "毒" }, 1, 45, 49, 49, 65, 65, 45, 0.7, 6.9, "绿色", "种子宝可梦", "45（5.9%）"),
        new(2, "妙蛙草", "フシギソウ", "Ivysaur", new[] { "草", "毒" }, 1, 60, 62, 63, 80, 80, 60, 1.0, 13.0, "绿色", "种子宝可梦", "45（5.9%）"),
        new(3, "妙蛙花", "フシギバナ", "Venusaur", new[] { "草", "毒" }, 1, 80, 82, 83, 100, 100, 80, 2.0, 100.0, "绿色", "种子宝可梦", "45（5.9%）"),
        new(4, "小火龙", "ヒトカゲ", "Charmander", new[] { "火" }, 1, 39, 52, 43, 60, 50, 65, 0.6, 8.5, "橙色", "蜥蜴宝可梦", "45（5.9%）"),
        new(25, "皮卡丘", "ピカチュウ", "Pikachu", new[] { "电" }, 1, 35, 55, 40, 50, 50, 90, 0.4, 6.0, "黄色", "鼠宝可梦", "190（24.8%）"),
        new(150, "超梦", "ミュウツー", "Mewtwo", new[] { "超能力" }, 1, 106, 110, 90, 154, 90, 130, 2.0, 122.0, "紫色", "基因宝可梦", "3（0.4%）"),
        new(152, "菊草叶", "チコリータ", "Chikorita", new[] { "草" }, 2, 45, 49, 65, 49, 65, 45, 0.9, 6.4, "绿色", "叶子宝可梦", "45（5.9%）"),
    };

    /// <summary>创建标准 7 只宝可梦的 fixture 数据根目录，返回根路径。</summary>
    public static string CreateDataRoot(string root)
    {
        Directory.CreateDirectory(Path.Combine(root, "pokemon"));
        Directory.CreateDirectory(Path.Combine(root, "pokedex"));
        Directory.CreateDirectory(Path.Combine(root, "images", "home"));
        Directory.CreateDirectory(Path.Combine(root, "images", "official"));

        foreach (var spec in StandardPokemon)
        {
            File.WriteAllText(
                Path.Combine(root, "pokemon", $"{spec.No:D4}-{spec.Zh}.json"),
                BuildPokemonJson(spec),
                Encoding.UTF8);
        }

        // national.json（基准条目：编号→名称/属性/世代）
        var national = StandardPokemon.Select(s => new
        {
            id = $"{s.No:D4}",
            name = s.Zh,
            types = s.Types,
            gen = s.Gen
        }).ToList();
        File.WriteAllText(Path.Combine(root, "pokedex", "national.json"),
            JsonSerializer.Serialize(national), Encoding.UTF8);

        // simple_pokedex.json
        var simple = StandardPokemon.Select(s => new
        {
            index = $"{s.No:D4}",
            name_zh = s.Zh,
            name_jp = s.Ja,
            name_en = s.En
        }).ToList();
        File.WriteAllText(Path.Combine(root, "simple_pokedex.json"),
            JsonSerializer.Serialize(simple), Encoding.UTF8);

        // move_list.json
        var moves = new object[]
        {
            new { id = "1", name_zh = "拍击", name_jp = "はたく", name_en = "Pound", type = "一般", category = "物理", power = "40", accuracy = "100", pp = "35", description = "使用长长的尾巴或手等拍打对手进行攻击。", generation = 1 },
            new { id = "33", name_zh = "撞击", name_jp = "たいあたり", name_en = "Tackle", type = "一般", category = "物理", power = "40", accuracy = "100", pp = "35", description = "用整个身体撞向对手进行攻击。", generation = 1 },
            new { id = "89", name_zh = "猛撞", name_jp = "とっしん", name_en = "Take Down", type = "一般", category = "物理", power = "90", accuracy = "85", pp = "20", description = "以惊人的气势撞向对手。", generation = 1 },
        };
        File.WriteAllText(Path.Combine(root, "move_list.json"),
            JsonSerializer.Serialize(moves), Encoding.UTF8);

        // ability_list.json
        var abilities = new object[]
        {
            new { id = "001", name_zh = "茂盛", name_ja = "しんりょく", name_en = "Overgrow", description = "HP减少的时候，草属性的招式威力会提高。", common_count = 25, hidden_count = 3, generation = 3, caption = "" },
            new { id = "002", name_zh = "猛火", name_ja = "もうか", name_en = "Blaze", description = "HP减少的时候，火属性的招式威力会提高。", common_count = 25, hidden_count = 3, generation = 3, caption = "" },
        };
        File.WriteAllText(Path.Combine(root, "ability_list.json"),
            JsonSerializer.Serialize(abilities), Encoding.UTF8);

        // item_list.json（嵌套结构）
        var items = new object[]
        {
            new
            {
                type = "category",
                name = "道具",
                children = new object[]
                {
                    new
                    {
                        type = "category",
                        name = "回复道具",
                        children = new object[]
                        {
                            new { type = "item", name_zh = "伤药", name_ja = "キズぐすり", name_en = "Potion", description = "回复20HP。", icon = "伤药.png" },
                            new { type = "item", name_zh = "好伤药", name_ja = "いいキズぐすり", name_en = "Super Potion", description = "回复50HP。", icon = "好伤药.png" },
                        }
                    }
                }
            }
        };
        File.WriteAllText(Path.Combine(root, "item_list.json"),
            JsonSerializer.Serialize(items), Encoding.UTF8);

        // 图片 fixture（ImageResolver 测试用）
        foreach (var spec in StandardPokemon)
        {
            var baseName = $"{spec.No:D4}-{spec.Zh}";
            File.WriteAllBytes(Path.Combine(root, "images", "home", $"{baseName}.png"), new byte[] { 1, 2, 3 });
            File.WriteAllBytes(Path.Combine(root, "images", "home", $"{baseName}-shiny.png"), new byte[] { 4, 5, 6 });
            File.WriteAllBytes(Path.Combine(root, "images", "official", $"{baseName}.png"), new byte[] { 7, 8, 9 });
        }

        return root;
    }

    /// <summary>创建指定数量（&gt;500）的最小化宝可梦数据根目录，用于同步成功路径测试。</summary>
    public static string CreateBulkDataRoot(string root, int count)
    {
        Directory.CreateDirectory(Path.Combine(root, "pokemon"));
        Directory.CreateDirectory(Path.Combine(root, "pokedex"));

        var national = new List<object>();
        for (var no = 1; no <= count; no++)
        {
            File.WriteAllText(
                Path.Combine(root, "pokemon", $"{no:D4}-宝可梦{no}.json"),
                BuildMinimalPokemonJson(no),
                Encoding.UTF8);
            national.Add(new { id = $"{no:D4}", name = $"宝可梦{no}", types = new[] { "一般" }, gen = 1 });
        }

        File.WriteAllText(Path.Combine(root, "pokedex", "national.json"),
            JsonSerializer.Serialize(national), Encoding.UTF8);
        return root;
    }

    /// <summary>把数据根目录打包成「pokemon-dataset-zh-main/data/...」布局的 tar.gz，用于同步测试。</summary>
    public static byte[] CreateTarGz(string dataDir)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        {
            using var writer = new System.Formats.Tar.TarWriter(gz, leaveOpen: true);
            foreach (var file in Directory.GetFiles(dataDir, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(dataDir, file).Replace('\\', '/');
                writer.WriteEntry(file, "pokemon-dataset-zh-main/data/" + rel);
            }
        }

        return ms.ToArray();
    }

    // ------------------------------------------------------------------
    // JSON 生成
    // ------------------------------------------------------------------

    private static string BuildPokemonJson(PokemonSpec s)
    {
        var isGrass = s.Types.Contains("草");
        var effectiveness = AllTypes.Select(t =>
        {
            double dmg = s.Types.Contains(t) ? 0.5 : 1.0;
            if (isGrass && t == "火") dmg = 2.0;
            if (isGrass && t == "飞行") dmg = 2.0;
            if (s.Types.Contains("火") && t == "水") dmg = 2.0;
            return new { type = t, damage = dmg.ToString("0.#") };
        }).ToArray();

        object[] chain;
        if (s.No == 1)
        {
            chain = new object[]
            {
                new object[]
                {
                    new { name = "妙蛙种子", stage = "未进化", text = (string?)null, image = "001Bulbasaur_Dream.png", from = (string?)null, form_name = (string?)null },
                    new { name = "妙蛙草", stage = "1阶进化", text = "等级16以上", image = "002Ivysaur_Dream.png", from = "妙蛙种子", form_name = (string?)null },
                    new { name = "妙蛙花", stage = "2阶进化", text = "等级32以上", image = "003Venusaur_Dream.png", from = "妙蛙草", form_name = (string?)null },
                }
            };
        }
        else
        {
            chain = new object[]
            {
                new object[]
                {
                    new { name = s.Zh, stage = "未进化", text = (string?)null, image = $"{s.No:D3}{s.En}_Dream.png", from = (string?)null, form_name = (string?)null }
                }
            };
        }

        var root = new
        {
            name_zh = s.Zh,
            name_ja = s.Ja,
            name_en = s.En,
            pokedex_id = $"{s.No:D4}",
            description = $"{s.Zh}（日文：{s.Ja}，英文：{s.En}）是{s.Gen}世代登场的宝可梦。",
            profile = $"{s.Zh}的详细描述。\n第二段描述。",
            forms = new[]
            {
                new
                {
                    name = s.Zh,
                    types = s.Types,
                    category = s.Category,
                    abilities = new[]
                    {
                        new { name = "茂盛", is_hidden = false },
                        new { name = "隐藏特性", is_hidden = true },
                    },
                    height = $"{s.HeightM:0.#}m",
                    weight = $"{s.WeightKg:0.#}kg",
                    color = s.Color,
                    catch_rate = s.CatchRate,
                    egg_groups = new[] { "怪兽", "植物" },
                    gender_ratio = new { male = 87.5, female = 12.5 },
                    shape = "Body08.png",
                    footprint = $"F{s.No:D3}.png",
                    image = $"{s.No:D4}-{s.Zh}.png",
                }
            },
            stats = new[]
            {
                new
                {
                    form = "一般",
                    data = new { hp = $"{s.Hp}", attack = $"{s.Atk}", defense = $"{s.Def}", sp_attack = $"{s.Spa}", sp_defense = $"{s.Spd}", speed = $"{s.Spe}" }
                }
            },
            type_effectiveness = new[]
            {
                new { form = "", types = s.Types, data = effectiveness }
            },
            pokedex_entries = new[]
            {
                new
                {
                    name = "第一世代",
                    versions = new[]
                    {
                        new { name = "红", group = "红/绿", text = $"{s.Zh}在第一世代的图鉴描述。" }
                    }
                }
            },
            evolution_chains = chain,
            mega_evolution = Array.Empty<object>(),
            gigantamax_evolution = Array.Empty<object>(),
            learnable_moves = new[]
            {
                new
                {
                    form = "一般",
                    data = new object[]
                    {
                        new { level = "1", name = "撞击", type = "一般", category = "物理", power = "40", accuracy = "100", pp = "35" },
                        new { level = "5", name = "叫声", type = "一般", category = "变化", power = "—", accuracy = "100", pp = "40" },
                        new { level = "7", name = "藤鞭", type = "草", category = "物理", power = "45", accuracy = "100", pp = "25" },
                        new { level = "20", name = "飞叶快刀", type = "草", category = "物理", power = "55", accuracy = "95", pp = "25" },
                    }
                }
            },
            machine_moves = new[]
            {
                new
                {
                    form = "一般",
                    data = new[]
                    {
                        new { machine = "招式学习器００１", name = "猛撞", type = "一般", category = "物理", power = "90", accuracy = "85", pp = "20" }
                    }
                }
            },
            egg_moves = new[]
            {
                new
                {
                    form = "一般",
                    data = new[]
                    {
                        new { parents = new[] { new { id = "007", name = "杰尼龟" } }, name = "咬住", type = "恶", category = "物理", power = "60", accuracy = "100", pp = "25" }
                    }
                }
            },
            home_images = new[]
            {
                new { name = s.Zh, image = $"{s.No:D4}-{s.Zh}.png", shiny = $"{s.No:D4}-{s.Zh}-shiny.png" }
            }
        };

        return JsonSerializer.Serialize(root);
    }

    private static string BuildMinimalPokemonJson(int no)
    {
        var root = new
        {
            name_zh = $"宝可梦{no}",
            name_ja = $"ポケモン{no}",
            name_en = $"Mon{no}",
            pokedex_id = $"{no:D4}",
            description = $"第 {no} 只宝可梦。",
            profile = "简介。",
            forms = new[]
            {
                new { name = $"宝可梦{no}", types = new[] { "一般" }, height = "1.0m", weight = "10.0kg", image = $"{no:D4}-宝可梦{no}.png" }
            },
            stats = new[]
            {
                new { form = "一般", data = new { hp = "50", attack = "50", defense = "50", sp_attack = "50", sp_defense = "50", speed = "50" } }
            },
            type_effectiveness = Array.Empty<object>(),
            pokedex_entries = Array.Empty<object>(),
            evolution_chains = Array.Empty<object>(),
            learnable_moves = Array.Empty<object>(),
            machine_moves = Array.Empty<object>(),
            egg_moves = Array.Empty<object>(),
            home_images = Array.Empty<object>(),
        };
        return JsonSerializer.Serialize(root);
    }
}
