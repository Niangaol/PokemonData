using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using PokemonDex.Core.Models;

namespace PokemonDex.Core.Data;

public partial class DataImporter
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private static readonly Regex LeadingNumberRegex = NumberRegex();
    private static readonly Regex DecimalRegex = DecimalNumberRegex();

    private readonly string _dataRoot;
    private readonly string _connectionString;

    public DataImporter(string? dataRoot = null, string? connectionString = null)
    {
        _dataRoot = dataRoot ?? PokedexPaths.GetDataRoot();
        _connectionString = connectionString ?? PokedexPaths.GetConnectionString();
    }

    public string DataRoot => _dataRoot;
    public string ConnectionString => _connectionString;

    [GeneratedRegex(@"^\d+")]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"-?\d+(\.\d+)?")]
    private static partial Regex DecimalNumberRegex();

    public bool IsDataAvailable() => PokedexPaths.IsValidDataRoot(_dataRoot);

    public void EnsureDataAvailable()
    {
        if (!IsDataAvailable())
            throw new DataDirectoryNotFoundException(
                $"数据目录无效：{_dataRoot}（需要包含 pokemon/ 目录与 pokedex/national.json）");
    }

    public string ComputeSourceSha()
    {
        var files = new List<string>();
        var pokemonDir = Path.Combine(_dataRoot, "pokemon");
        if (Directory.Exists(pokemonDir))
            files.AddRange(Directory.GetFiles(pokemonDir, "*.json"));
        foreach (var rel in new[]
                 {
                     "pokedex/national.json", "simple_pokedex.json",
                     "move_list.json", "ability_list.json", "item_list.json"
                 })
        {
            var p = Path.Combine(_dataRoot, rel);
            if (File.Exists(p))
                files.Add(p);
        }

        var ordered = files.OrderBy(f => f, StringComparer.Ordinal).ToArray();
        using var sha = SHA256.Create();
        foreach (var f in ordered)
        {
            var bytes = File.ReadAllBytes(f);
            sha.TransformBlock(bytes, 0, bytes.Length, null, 0);
        }

        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(sha.Hash!).ToLowerInvariant();
    }

    internal static int ParseInt(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return 0;
        var m = LeadingNumberRegex.Match(s);
        return m.Success && int.TryParse(m.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    internal static double ParseDouble(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return 0;
        var m = DecimalRegex.Match(s);
        return m.Success && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    internal static double ParseHeightCm(string? s)
    {
        var v = ParseDouble(s);
        if (v == 0) return 0;
        if (s != null && s.Contains('m') && !s.Contains("cm"))
            return v * 100;
        return v;
    }

    internal static double ParseWeightKg(string? s) => ParseDouble(s);

    internal static int? ParseCatchRateValue(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var m = LeadingNumberRegex.Match(s);
        return m.Success && int.TryParse(m.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    private static string JoinTypes(IEnumerable<string> types) => string.Join(",", types);

    public async Task<bool> ImportAsync(IProgress<double>? progress = null, CancellationToken ct = default)
    {
        EnsureDataAvailable();
        var sha = ComputeSourceSha();

        using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        AppDbContext.EnsureCreatedSafe(conn);

        string? existing = null;
        using (var probe = conn.CreateCommand())
        {
            probe.CommandText = "SELECT value FROM app_settings WHERE key = 'source_sha'";
            existing = await probe.ExecuteScalarAsync(ct) as string;
        }
        if (existing == sha)
        {
            progress?.Report(1.0);
            return false;
        }

        var national = LoadNational();
        var simple = LoadSimple();
        var moveList = LoadMoveList();
        var abilityList = LoadAbilityList();
        var itemTree = LoadItemTree();

        var pokemonFiles = Directory.GetFiles(Path.Combine(_dataRoot, "pokemon"), "*.json")
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToArray();

        var totalSteps = Math.Max(1, pokemonFiles.Length + 3.0);
        var done = 0;

        using var tx = conn.BeginTransaction();

        await ExecAsync(conn, tx, "DELETE FROM pokemon");
        await ExecAsync(conn, tx, "DELETE FROM pokemon_forms");
        await ExecAsync(conn, tx, "DELETE FROM type_effectiveness");
        await ExecAsync(conn, tx, "DELETE FROM moves");
        await ExecAsync(conn, tx, "DELETE FROM abilities");
        await ExecAsync(conn, tx, "DELETE FROM items");

        foreach (var file in pokemonFiles)
        {
            ct.ThrowIfCancellationRequested();
            await using var fs = File.OpenRead(file);
            var raw = await JsonSerializer.DeserializeAsync<RawPokemon>(fs, JsonOpts, ct);
            if (raw == null) continue;

            national.TryGetValue(raw.PokedexId, out var nat);
            simple.TryGetValue(raw.PokedexId, out var simp);

            var detail = BuildDetail(raw, nat, simp);
            await InsertPokemonAsync(conn, tx, detail, ct);
            done++;
            progress?.Report(Math.Min(0.9, done / totalSteps));
        }

        await InsertMovesAsync(conn, tx, moveList, ct);
        await InsertAbilitiesAsync(conn, tx, abilityList, ct);
        await InsertItemsAsync(conn, tx, itemTree, ct);

        await SetSettingAsync(conn, tx, "source_sha", sha);
        await SetSettingAsync(conn, tx, "last_updated_at", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
        await SetSettingAsync(conn, tx, "pokemon_count", pokemonFiles.Length.ToString(CultureInfo.InvariantCulture));

        tx.Commit();
        progress?.Report(1.0);
        return true;
    }

    private Dictionary<string, RawNationalEntry> LoadNational()
    {
        var path = Path.Combine(_dataRoot, "pokedex", "national.json");
        if (!File.Exists(path)) return new();
        var list = JsonSerializer.Deserialize<List<RawNationalEntry>>(File.ReadAllText(path), JsonOpts) ?? new();
        return list.Where(x => !string.IsNullOrEmpty(x.Id))
                   .GroupBy(x => x.Id)
                   .ToDictionary(g => g.Key, g => g.First());
    }

    private Dictionary<string, RawSimpleEntry> LoadSimple()
    {
        var path = Path.Combine(_dataRoot, "simple_pokedex.json");
        if (!File.Exists(path)) return new();
        var list = JsonSerializer.Deserialize<List<RawSimpleEntry>>(File.ReadAllText(path), JsonOpts) ?? new();
        return list.Where(x => !string.IsNullOrEmpty(x.Index))
                   .GroupBy(x => x.Index)
                   .ToDictionary(g => g.Key, g => g.First());
    }

    private List<RawMoveEntry> LoadMoveList()
    {
        var path = Path.Combine(_dataRoot, "move_list.json");
        if (!File.Exists(path)) return new();
        return JsonSerializer.Deserialize<List<RawMoveEntry>>(File.ReadAllText(path), JsonOpts) ?? new();
    }

    private List<RawAbilityEntry> LoadAbilityList()
    {
        var path = Path.Combine(_dataRoot, "ability_list.json");
        if (!File.Exists(path)) return new();
        return JsonSerializer.Deserialize<List<RawAbilityEntry>>(File.ReadAllText(path), JsonOpts) ?? new();
    }

    private List<RawItemNode> LoadItemTree()
    {
        var path = Path.Combine(_dataRoot, "item_list.json");
        if (!File.Exists(path)) return new();
        return JsonSerializer.Deserialize<List<RawItemNode>>(File.ReadAllText(path), JsonOpts) ?? new();
    }

    internal PokemonDetail BuildDetail(RawPokemon raw, RawNationalEntry? nat, RawSimpleEntry? simp)
    {
        var forms = (raw.Forms ?? new()).Select(f => new PokemonForm
        {
            Name = f.Name ?? "",
            Types = (f.Types ?? new()).ToArray(),
            Abilities = (f.Abilities ?? new())
                .Select(a => new Ability { Name = a.Name ?? "", IsHidden = a.IsHidden })
                .ToList(),
            Height = f.Height,
            Weight = f.Weight,
            Category = f.Category,
            Color = f.Color,
            CatchRate = f.CatchRate,
            EggGroups = f.EggGroups ?? new(),
            GenderRatio = f.GenderRatio == null
                ? null
                : $"{f.GenderRatio.Male?.ToString(CultureInfo.InvariantCulture)}%♂ / {f.GenderRatio.Female?.ToString(CultureInfo.InvariantCulture)}%♀",
            Shape = f.Shape,
            Footprint = f.Footprint,
            Image = f.Image
        }).ToList();

        var stats = (raw.Stats ?? new()).Select(s => new StatBlock
        {
            Form = s.Form ?? "",
            Hp = ParseInt(s.Data?.Hp),
            Atk = ParseInt(s.Data?.Attack),
            Def = ParseInt(s.Data?.Defense),
            Spa = ParseInt(s.Data?.SpAttack),
            Spd = ParseInt(s.Data?.SpDefense),
            Spe = ParseInt(s.Data?.Speed)
        }).ToList();

        var effectiveness = (raw.TypeEffectiveness ?? new()).Select(t => new TypeEffectivenessBlock
        {
            Form = t.Form ?? "",
            Data = (t.Data ?? new())
                .Where(x => !string.IsNullOrEmpty(x.Type))
                .Select(x => new TypeEffectiveness { Type = x.Type!, Damage = ParseDouble(x.Damage) })
                .ToArray()
        }).ToList();

        var dexEntries = (raw.PokedexEntries ?? new()).Select(e => new GenerationDexEntry
        {
            Generation = e.Name ?? "",
            VersionText = (e.Versions ?? new())
                .Select(v => string.IsNullOrEmpty(v.Name) ? (v.Text ?? "") : $"{v.Name}：{v.Text}")
                .ToArray()
        }).ToList();

        var chains = (raw.EvolutionChains ?? new())
            .Select(c => (c ?? new()).Select(s => new EvolutionStage
            {
                Name = s.Name ?? "",
                Stage = s.Stage,
                Text = s.Text,
                Image = s.Image,
                From = s.From,
                FormName = s.FormName
            }).ToArray())
            .ToList();

        var learnable = FlattenMoveGroups(raw.LearnableMoves);
        var machine = FlattenMoveGroups(raw.MachineMoves);
        var egg = (raw.EggMoves ?? new())
            .SelectMany(g => (g.Data ?? new()).Select(m => new MoveEntry
            {
                Form = g.Form ?? "",
                Name = m.Name ?? "",
                Type = m.Type ?? "",
                Category = m.Category ?? "",
                Power = m.Power,
                Accuracy = m.Accuracy,
                Pp = m.Pp,
                Parents = (m.Parents ?? new()).Select(x => x.Name ?? "").Where(n => n.Length > 0).ToList()
            }))
            .ToList();

        var home = (raw.HomeImages ?? new())
            .Select(h => new HomeImage
            {
                Name = h.Name ?? "",
                Image = h.Image ?? "",
                Shiny = h.Shiny ?? ""
            })
            .ToList();

        var form0 = forms.Count > 0 ? forms[0] : null;
        var stat0 = stats.Count > 0 ? stats[0] : null;
        var types = nat?.Types is { Count: > 0 }
            ? nat.Types.ToArray()
            : (form0?.Types is { Length: > 0 } t0 ? t0 : Array.Empty<string>());

        var summary = new PokedexEntry
        {
            NationalNo = ParseInt(raw.PokedexId),
            NameZh = raw.NameZh ?? simp?.NameZh ?? "",
            NameJa = raw.NameJa ?? simp?.NameJp ?? "",
            NameEn = raw.NameEn ?? simp?.NameEn ?? "",
            Types = types,
            Gen = nat?.Gen ?? 0,
            Hp = stat0?.Hp ?? 0,
            Attack = stat0?.Atk ?? 0,
            Defense = stat0?.Def ?? 0,
            SpAttack = stat0?.Spa ?? 0,
            SpDefense = stat0?.Spd ?? 0,
            Speed = stat0?.Spe ?? 0,
            StatTotal = stat0?.Total ?? 0,
            HeightCm = ParseHeightCm(form0?.Height),
            WeightKg = ParseWeightKg(form0?.Weight),
            Color = form0?.Color,
            Category = form0?.Category,
            CatchRate = form0?.CatchRate,
            Image = form0?.Image ?? "",
            IsFavorite = false
        };

        return new PokemonDetail
        {
            Summary = summary,
            Forms = forms,
            Stats = stats,
            TypeEffectiveness = effectiveness,
            EvolutionChains = chains,
            PokedexEntries = dexEntries,
            LearnableMoves = learnable,
            MachineMoves = machine,
            EggMoves = egg,
            HomeImages = home,
            Description = raw.Description ?? "",
            Profile = raw.Profile ?? ""
        };
    }

    private static List<MoveEntry> FlattenMoveGroups(List<RawMoveGroup>? groups)
    {
        var result = new List<MoveEntry>();
        foreach (var g in groups ?? new())
        foreach (var m in g.Data ?? new())
        {
            result.Add(new MoveEntry
            {
                Form = g.Form ?? "",
                Level = m.Level,
                Machine = m.Machine,
                Name = m.Name ?? "",
                Type = m.Type ?? "",
                Category = m.Category ?? "",
                Power = m.Power,
                Accuracy = m.Accuracy,
                Pp = m.Pp
            });
        }
        return result;
    }

    private static async Task InsertPokemonAsync(SqliteConnection conn, SqliteTransaction tx,
        PokemonDetail detail, CancellationToken ct)
    {
        var s = detail.Summary;
        var catchRateValue = ParseCatchRateValue(s.CatchRate);

        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText =
            """
            INSERT INTO pokemon (national_no, name_zh, name_ja, name_en, types, gen,
                hp, attack, defense, sp_attack, sp_defense, speed, stat_total,
                height_cm, weight_kg, color, category, catch_rate, catch_rate_value, image,
                description, profile, detail_json)
            VALUES (@no, @zh, @ja, @en, @types, @gen,
                @hp, @atk, @def, @spa, @spd, @spe, @total,
                @height, @weight, @color, @category, @catch, @catchval, @image,
                @desc, @profile, @detail)
            """;
        cmd.Parameters.AddWithValue("@no", s.NationalNo);
        cmd.Parameters.AddWithValue("@zh", s.NameZh);
        cmd.Parameters.AddWithValue("@ja", s.NameJa ?? "");
        cmd.Parameters.AddWithValue("@en", s.NameEn ?? "");
        cmd.Parameters.AddWithValue("@types", JoinTypes(s.Types));
        cmd.Parameters.AddWithValue("@gen", s.Gen);
        cmd.Parameters.AddWithValue("@hp", s.Hp);
        cmd.Parameters.AddWithValue("@atk", s.Attack);
        cmd.Parameters.AddWithValue("@def", s.Defense);
        cmd.Parameters.AddWithValue("@spa", s.SpAttack);
        cmd.Parameters.AddWithValue("@spd", s.SpDefense);
        cmd.Parameters.AddWithValue("@spe", s.Speed);
        cmd.Parameters.AddWithValue("@total", s.StatTotal);
        cmd.Parameters.AddWithValue("@height", s.HeightCm);
        cmd.Parameters.AddWithValue("@weight", s.WeightKg);
        cmd.Parameters.AddWithValue("@color", (object?)s.Color ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@category", (object?)s.Category ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@catch", (object?)s.CatchRate ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@catchval", (object?)catchRateValue ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@image", s.Image ?? "");
        cmd.Parameters.AddWithValue("@desc", (object?)detail.Description ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@profile", (object?)detail.Profile ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@detail", JsonSerializer.Serialize(detail, JsonOpts));
        await cmd.ExecuteNonQueryAsync(ct);

        for (var i = 0; i < detail.Forms.Count; i++)
        {
            var f = detail.Forms[i];
            using var fc = conn.CreateCommand();
            fc.Transaction = tx;
            fc.CommandText =
                """
                INSERT INTO pokemon_forms (national_no, form_index, name, types, abilities, height, weight,
                    category, color, catch_rate, egg_groups, gender_ratio, shape, footprint, image)
                VALUES (@no, @idx, @name, @types, @abilities, @height, @weight,
                    @category, @color, @catch, @eggs, @gender, @shape, @footprint, @image)
                """;
            fc.Parameters.AddWithValue("@no", s.NationalNo);
            fc.Parameters.AddWithValue("@idx", i);
            fc.Parameters.AddWithValue("@name", f.Name);
            fc.Parameters.AddWithValue("@types", JoinTypes(f.Types));
            fc.Parameters.AddWithValue("@abilities", JsonSerializer.Serialize(f.Abilities, JsonOpts));
            fc.Parameters.AddWithValue("@height", f.Height ?? "");
            fc.Parameters.AddWithValue("@weight", f.Weight ?? "");
            fc.Parameters.AddWithValue("@category", (object?)f.Category ?? DBNull.Value);
            fc.Parameters.AddWithValue("@color", (object?)f.Color ?? DBNull.Value);
            fc.Parameters.AddWithValue("@catch", (object?)f.CatchRate ?? DBNull.Value);
            fc.Parameters.AddWithValue("@eggs", JsonSerializer.Serialize(f.EggGroups, JsonOpts));
            fc.Parameters.AddWithValue("@gender", (object?)f.GenderRatio ?? DBNull.Value);
            fc.Parameters.AddWithValue("@shape", (object?)f.Shape ?? DBNull.Value);
            fc.Parameters.AddWithValue("@footprint", (object?)f.Footprint ?? DBNull.Value);
            fc.Parameters.AddWithValue("@image", f.Image ?? "");
            await fc.ExecuteNonQueryAsync(ct);
        }

        for (var i = 0; i < detail.TypeEffectiveness.Count; i++)
        {
            var block = detail.TypeEffectiveness[i];
            for (var j = 0; j < block.Data.Length; j++)
            {
                var te = block.Data[j];
                using var tc = conn.CreateCommand();
                tc.Transaction = tx;
                tc.CommandText =
                    """
                    INSERT INTO type_effectiveness (national_no, form, attacking_type, damage)
                    VALUES (@no, @form, @atype, @dmg)
                    """;
                tc.Parameters.AddWithValue("@no", s.NationalNo);
                tc.Parameters.AddWithValue("@form", block.Form ?? "");
                tc.Parameters.AddWithValue("@atype", te.Type);
                tc.Parameters.AddWithValue("@dmg", te.Damage);
                await tc.ExecuteNonQueryAsync(ct);
            }
        }
    }

    private static async Task InsertMovesAsync(SqliteConnection conn, SqliteTransaction tx,
        List<RawMoveEntry> moves, CancellationToken ct)
    {
        foreach (var m in moves)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText =
                """
                INSERT INTO moves (move_no, name_zh, name_ja, name_en, type, category, power, accuracy, pp, description, generation)
                VALUES (@id, @zh, @ja, @en, @type, @cat, @power, @acc, @pp, @desc, @gen)
                """;
            cmd.Parameters.AddWithValue("@id", m.Id);
            cmd.Parameters.AddWithValue("@zh", m.NameZh);
            cmd.Parameters.AddWithValue("@ja", m.NameJp ?? "");
            cmd.Parameters.AddWithValue("@en", m.NameEn ?? "");
            cmd.Parameters.AddWithValue("@type", (object?)m.Type ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@cat", (object?)m.Category ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@power", (object?)m.Power ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@acc", (object?)m.Accuracy ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@pp", (object?)m.Pp ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@desc", (object?)m.Description ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@gen", (object?)m.Generation ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    private static async Task InsertAbilitiesAsync(SqliteConnection conn, SqliteTransaction tx,
        List<RawAbilityEntry> abilities, CancellationToken ct)
    {
        foreach (var a in abilities.DistinctBy(x => x.Id))
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText =
                """
                INSERT OR REPLACE INTO abilities (ability_no, name_zh, name_ja, name_en, description, common_count, hidden_count, generation, caption)
                VALUES (@id, @zh, @ja, @en, @desc, @common, @hidden, @gen, @caption)
                """;
            cmd.Parameters.AddWithValue("@id", a.Id);
            cmd.Parameters.AddWithValue("@zh", a.NameZh);
            cmd.Parameters.AddWithValue("@ja", a.NameJa ?? "");
            cmd.Parameters.AddWithValue("@en", a.NameEn ?? "");
            cmd.Parameters.AddWithValue("@desc", (object?)a.Description ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@common", a.CommonCount);
            cmd.Parameters.AddWithValue("@hidden", a.HiddenCount);
            cmd.Parameters.AddWithValue("@gen", (object?)a.Generation ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@caption", (object?)a.Caption ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    private static async Task InsertItemsAsync(SqliteConnection conn, SqliteTransaction tx,
        List<RawItemNode> items, CancellationToken ct)
    {
        foreach (var n in items)
        {
            await InsertItemNodeAsync(conn, tx, n, null, ct);
        }
    }

    private static async Task InsertItemNodeAsync(SqliteConnection conn, SqliteTransaction tx,
        RawItemNode node, string? parentCategory, CancellationToken ct)
    {
        if (node.Type == "item")
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText =
                """
                INSERT INTO items (category, name_zh, name_ja, name_en, description, icon)
                VALUES (@cat, @zh, @ja, @en, @desc, @icon)
                """;
            cmd.Parameters.AddWithValue("@cat", (object?)parentCategory ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@zh", (object?)node.NameZh ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@ja", (object?)node.NameJa ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@en", (object?)node.NameEn ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@desc", (object?)(node.Description?.ToJsonString() ?? "") ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@icon", (object?)(node.Icon?.ToJsonString() ?? "") ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        if (node.Children is { Count: > 0 })
        {
            var cat = node.Type == "category" ? node.Name : parentCategory;
            foreach (var child in node.Children)
            {
                await InsertItemNodeAsync(conn, tx, child, cat, ct);
            }
        }
    }

    private static async Task ExecAsync(SqliteConnection conn, SqliteTransaction tx, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task SetSettingAsync(SqliteConnection conn, SqliteTransaction tx, string key, string value)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT OR REPLACE INTO app_settings (key, value) VALUES (@k, @v)";
        cmd.Parameters.AddWithValue("@k", key);
        cmd.Parameters.AddWithValue("@v", value);
        await cmd.ExecuteNonQueryAsync();
    }
}
