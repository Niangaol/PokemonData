using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using PokemonDex.Core.Ai;
using PokemonDex.Core.Data;
using PokemonDex.Core.Models;

namespace PokemonDex.Web.Controllers;

[ApiController]
[Route("api/chat")]
public class ChatController : ControllerBase
{
    private readonly IAssistantProvider _assistant;
    private readonly string _connectionString;
    private readonly PokemonDex.Core.Store.DerivedStore _derived;
    private static Lazy<JsonElement> _chart = new(LoadChart);

    private const string SystemPrompt = """
        你是 PokemonDex 宝可梦数据助手，可查询图鉴全部数据并做对战计算。回答前必须用工具查真实数据，禁止编造数值。
        调用方式：在回复中写 <tool>{"name":"...","args":{...}}</tool>。可以一次写多个工具，每个都会执行并把结果回给你；查完后用简洁中文总结，不再输出 tool 标签。
        可用工具：
        1. search_pokemon {"q":"名字或编号(可省)","type":"水,飞行(可省,逗号多选)","gen":1(可省),"sort":"stat_total|hp|attack|defense|sp_attack|sp_defense|speed|name|no(可省)","desc":true,"limit":8} → 筛选/排名（数值 sort 默认降序）
        2. get_pokemon {"no":25} → 一只宝可梦的全部资料（种族值/特性/相克/形态/招式/进化/图鉴描述）
        3. search_move {"q":"十万伏特"} → 按名字查招式（编号/威力/效果）；q 一次只写一个纯中文名或纯英文名，不要中英混写
        4. get_move {"no":85} → 单个招式详情
        5. search_ability {"q":"威吓"} → 查特性说明
        6. calc_damage {"attackerNo":6,"moveNo":52,"defenderNo":9,"level":50} → 单次伤害(16档随机)；也可用名字 attackerName/moveName/defenderName；可选 weather(sun/rain/sand/hail)、terrain(electric/grassy/psychic/misty)、crit、burned、atkBoost/spaBoost/defBoost/spdBoost(-6..6)、item(choice-band/choice-specs/life-orb/expert-belt/muscle-band/wise-glasses)、ability、nature(adamant/modest/jolly/timid 等英文标识)
        7. calc_coverage {"attackerNo":6,"moveNos":[52,76,157,86],"level":50} 或 {"attackerName":"喷火龙","moveNames":["喷射火焰","空气斩"]} → 打击面分析：对全部宝可梦逐一计算，给出效果拔群/一击/两击统计与最佳/无效目标（最多4个招式）
        8. speed_tiers {"no":25} → 该宝可梦 50 级速度线（满速/极速/0速）与全图鉴排名
        9. type_effect {"atkType":"电","defTypes":["水","飞行"]} → 属性相性倍数
        规则：数值必须来自工具结果；谁更快用 speed_tiers；一群目标用什么招用 calc_coverage；闲聊不需要工具就直接回答。
        重要：工具调用格式只有上面这一种 &lt;tool&gt;{...}&lt;/tool&gt;，禁止使用 &lt;tool_call&gt; 等任何其他格式。
        用户常用俗称缩写（如「Y喷」=喷火龙Mega Y、「X喷」=喷火龙Mega X、「日光术」可能指日光束），
        不确定就先用 search_pokemon / search_move 查证，查无此名再换关键词。
        """;

    public ChatController(IAssistantProvider assistant, PokemonDex.Core.Store.DerivedStore? derived = null)
    {
        _assistant = assistant;
        _connectionString = PokedexPaths.GetConnectionString();
        _derived = derived ?? new PokemonDex.Core.Store.DerivedStore(_connectionString);
    }

    // ---- 历史持久化 ----
    [HttpGet("history")]
    public ActionResult<IReadOnlyList<ChatMessage>> GetHistory()
    {
        var result = new List<ChatMessage>();
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT role, content, thinking FROM chat_messages ORDER BY id";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var msg = new ChatMessage(reader.GetString(0), reader.GetString(1));
            if (!reader.IsDBNull(2)) msg.Thinking = reader.GetString(2);
            result.Add(msg);
        }
        return Ok(result);
    }

    [HttpPost("history")]
    public ActionResult SaveHistory([FromBody] HistoryRequest req)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        using (var clear = conn.CreateCommand()) { clear.Transaction = tx; clear.CommandText = "DELETE FROM chat_messages"; clear.ExecuteNonQuery(); }
        var now = DateTime.UtcNow.ToString("o");
        foreach (var m in req?.Messages ?? new List<ChatMessage>())
        {
            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = "INSERT INTO chat_messages (role, content, thinking, created_at) VALUES (@r,@c,@th,@t)";
            ins.Parameters.AddWithValue("@r", m.Role ?? "user");
            ins.Parameters.AddWithValue("@c", m.Content ?? "");
            ins.Parameters.AddWithValue("@th", (object?)m.Thinking ?? DBNull.Value);
            ins.Parameters.AddWithValue("@t", now);
            ins.ExecuteNonQuery();
        }
        tx.Commit();
        return Ok(new { saved = req?.Messages?.Count ?? 0 });
    }

    [HttpDelete("history")]
    public ActionResult ClearHistory()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM chat_messages";
        cmd.ExecuteNonQuery();
        return Ok();
    }

    [HttpGet("models")]
    public async Task<ActionResult<IReadOnlyList<OllamaModel>>> GetModels() => Ok(await _assistant.GetModelsAsync());

    [HttpGet("status")]
    public async Task<ActionResult> GetStatus() => Ok(new { available = await _assistant.IsAvailableAsync() });

    // ---- Agent 流式端点 ----
    [HttpPost("stream")]
    public async Task Stream([FromBody] ChatRequest req)
    {
        Response.Headers.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";

        var history = req?.Messages ?? new();
        var convo = new List<ChatMessage> { ChatMessage.System(SystemPrompt) };
        foreach (var m in history.TakeLast(12)) convo.Add(m);

        try
        {
            for (var round = 0; round < 6; round++)
            {
                var content = new StringBuilder();
                var thinking = new StringBuilder();
                // 部分推理模型把思考包在 <think>...</think> 里混在正文流里，流式拆分后单独推送
                var thinkFilter = new ThinkStreamFilter();
                await foreach (var chunk in _assistant.ChatStreamAsync(convo, req?.Model))
                {
                    if (!string.IsNullOrEmpty(chunk.Thinking))
                    {
                        thinking.Append(chunk.Thinking);
                        await Sse(new { type = "thinking", text = chunk.Thinking });
                    }
                    if (!string.IsNullOrEmpty(chunk.Content))
                    {
                        foreach (var (isThink, piece) in thinkFilter.Feed(chunk.Content))
                        {
                            if (isThink) { thinking.Append(piece); await Sse(new { type = "thinking", text = piece }); }
                            else { content.Append(piece); await Sse(new { type = "content", text = piece }); }
                        }
                    }
                }
                foreach (var (isThink, piece) in thinkFilter.Flush())
                {
                    if (isThink) { thinking.Append(piece); await Sse(new { type = "thinking", text = piece }); }
                    else { content.Append(piece); await Sse(new { type = "content", text = piece }); }
                }

                var text = content.ToString();
                var calls = ExtractToolCalls(text);
                if (calls.Count == 0)
                {
                    // 最终回答，但剥离可能混入的 tool 标签（兼容两种格式）
                    var cleaned = System.Text.RegularExpressions.Regex.Replace(text, @"<tool>.*?</tool>", "", System.Text.RegularExpressions.RegexOptions.Singleline);
                    cleaned = System.Text.RegularExpressions.Regex.Replace(cleaned, @"<tool_call>.*?</tool_call>", "", System.Text.RegularExpressions.RegexOptions.Singleline).Trim();
                    if (cleaned != text.Trim()) { await Sse(new { type = "clear_content" }); await Sse(new { type = "content", text = cleaned }); }
                    break;
                }

                // 一轮内可包含多个工具调用，逐个执行并把结果回给模型
                convo.Add(new ChatMessage("assistant", text));
                foreach (var (callName, callArgs) in calls)
                {
                    await Sse(new { type = "tool", name = callName, args = callArgs });
                    var result = ExecuteTool(callName, callArgs);
                    convo.Add(new ChatMessage("tool", result));
                }
                // 清掉本轮已推的 content，下轮重新输出最终答案
                await Sse(new { type = "clear_content" });
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            await Sse(new { type = "content", text = "[错误] " + ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace });
        }
        await Sse(new { type = "done" });
    }

    private async Task Sse(object obj)
    {
        await Response.WriteAsync("data: " + JsonSerializer.Serialize(obj) + "\n\n", HttpContext.RequestAborted);
        await Response.Body.FlushAsync(HttpContext.RequestAborted);
    }

    internal sealed record ToolCallEx(string Name, JsonElement Args);

    /// <summary>
    /// 从模型输出提取工具调用，兼容三种写法：
    /// 1. 本项目格式 <tool>{"name":"x","args":{...}}</tool>
    /// 2. Hermes 原生 <tool_call>{"name":"x","arguments":{...}}</tool_call>
    /// 3. XML 参数式 <tool_call><function=x><parameter=k>v</parameter>...</function></tool_call>
    /// 同轮多个调用全部提取；JSON 容错（扁平参数/缺右括号）。
    /// </summary>
    internal static List<ToolCallEx> ExtractToolCalls(string text)
    {
        var result = new List<ToolCallEx>();
        var seen = new HashSet<string>();

        void Add(string name, JsonElement args)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            var key = name + "|" + args.ToString();
            if (seen.Add(key)) result.Add(new ToolCallEx(name, args));
        }

        bool TryFromJson(string raw)
        {
            var el = TryParseFlexibleJson(raw);
            if (el == null || el.Value.ValueKind != JsonValueKind.Object) return false;
            var obj = el.Value;
            string? name = null;
            var args = default(JsonElement);
            var hasArgs = false;
            if (obj.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String)
            {
                name = n.GetString();
                if (obj.TryGetProperty("args", out var a1) && a1.ValueKind == JsonValueKind.Object) { args = a1; hasArgs = true; }
                else if (obj.TryGetProperty("arguments", out var a2) && a2.ValueKind == JsonValueKind.Object) { args = a2; hasArgs = true; }
                else { args = obj; hasArgs = true; } // 扁平格式：name 与参数平级
            }
            else if (obj.TryGetProperty("function", out var fn) && fn.ValueKind == JsonValueKind.Object)
            {
                if (fn.TryGetProperty("name", out var n2) && n2.ValueKind == JsonValueKind.String)
                    name = n2.GetString();
                if (fn.TryGetProperty("arguments", out var a3) && a3.ValueKind == JsonValueKind.Object) { args = a3; hasArgs = true; }
            }
            if (string.IsNullOrWhiteSpace(name)) return false;
            Add(name, hasArgs ? args : JsonSerializer.SerializeToElement(new { }));
            return true;
        }

        foreach (System.Text.RegularExpressions.Match m in
                 System.Text.RegularExpressions.Regex.Matches(text, @"<tool>\s*(.*?)\s*</tool>",
                     System.Text.RegularExpressions.RegexOptions.Singleline))
            TryFromJson(m.Groups[1].Value.Trim());

        foreach (System.Text.RegularExpressions.Match m in
                 System.Text.RegularExpressions.Regex.Matches(text, @"<tool_call>\s*(.*?)\s*</tool_call>",
                     System.Text.RegularExpressions.RegexOptions.Singleline))
        {
            var inner = m.Groups[1].Value.Trim();
            if (TryFromJson(inner)) continue;
            // XML 参数式：<function=名字><parameter=k>v</parameter>...</function>
            var fn = System.Text.RegularExpressions.Regex.Match(inner, @"<function\s*=\s*([\w]+)\s*>");
            if (!fn.Success) continue;
            var name = fn.Groups[1].Value;
            var dict = new Dictionary<string, string>();
            foreach (System.Text.RegularExpressions.Match pm in
                     System.Text.RegularExpressions.Regex.Matches(inner, @"<parameter\s*=\s*([\w]+)\s*>(.*?)</parameter>",
                         System.Text.RegularExpressions.RegexOptions.Singleline))
                dict[pm.Groups[1].Value] = pm.Groups[2].Value.Trim();
            Add(name, JsonSerializer.SerializeToElement(dict));
        }
        return result;
    }

    /// <summary>容错解析模型输出的 JSON：原样 → 补右括号 → 删多余右括号，逐个尝试。</summary>
    private static JsonElement? TryParseFlexibleJson(string raw)
    {
        var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var candidates = new List<string> { raw };
        for (var i = 1; i <= 3; i++) candidates.Add(raw + new string('}', i));
        var trimmed = raw.TrimEnd();
        for (var i = 1; i <= 3 && trimmed.EndsWith("}"); i++)
        {
            trimmed = trimmed[..^1];
            candidates.Add(trimmed);
        }
        foreach (var candidate in candidates)
        {
            try { return JsonSerializer.Deserialize<JsonElement>(candidate, opts); }
            catch (JsonException) { }
        }
        return null;
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        AppDbContext.EnsureCreatedSafe(conn);
        return conn;
    }

    // ------------------------------------------------------------------
    // 工具实现（internal 供 Web.Tests 直接测试）
    // ------------------------------------------------------------------

    internal string ExecuteTool(string? name, JsonElement args)
    {
        try
        {
            switch (name)
            {
                case "search_pokemon": return ToolSearchPokemon(args);
                case "get_pokemon": return ToolGetPokemon(args);
                case "search_move": return ToolSearchMove(args);
                case "get_move": return ToolGetMove(args);
                case "search_ability": return ToolSearchAbility(args);
                case "calc_damage": return ToolCalcDamage(args);
                case "calc_coverage": return ToolCalcCoverage(args);
                case "speed_tiers": return ToolSpeedTiers(args);
                case "type_effect": return ToolTypeEffect(args);
                default: return $"未知工具 {name}";
            }
        }
        catch (Exception ex)
        {
            return "工具错误: " + ex.Message;
        }
    }

    // ---- 参数小助手 ----
    private static string? S(JsonElement args, string prop)
        => args.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int I(JsonElement args, string prop, int def)
        => args.TryGetProperty(prop, out var v) && v.TryGetInt32(out var i) ? i : def;

    private static bool B(JsonElement args, string prop)
        => args.TryGetProperty(prop, out var v) &&
           (v.ValueKind == JsonValueKind.True || (v.ValueKind == JsonValueKind.String && v.GetString() == "true"));

    /// <summary>解析宝可梦编号：支持 no / name。</summary>
    private int ResolvePokemonNo(SqliteConnection conn, JsonElement args)
    {
        if (args.TryGetProperty("no", out var nv) && nv.TryGetInt32(out var no) && no > 0) return no;
        var name = S(args, "name") ?? S(args, "attackerName") ?? S(args, "defenderName") ?? S(args, "q");
        return name == null ? 0 : ResolveByName(conn, name);
    }

    private int ResolveByName(SqliteConnection conn, string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return 0;
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT national_no FROM pokemon WHERE name_zh LIKE @q OR name_en LIKE @q ORDER BY CASE WHEN name_zh=@exact THEN 0 ELSE 1 END, national_no LIMIT 1";
        cmd.Parameters.AddWithValue("@q", $"%{name.Trim()}%");
        cmd.Parameters.AddWithValue("@exact", name.Trim());
        var o = cmd.ExecuteScalar();
        return o == null ? 0 : Convert.ToInt32(o);
    }

    private int ResolveMoveNo(SqliteConnection conn, string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return 0;
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT move_no FROM moves WHERE name_zh LIKE @q OR name_en LIKE @q ORDER BY CASE WHEN name_zh=@exact THEN 0 ELSE 1 END, move_no LIMIT 1";
        cmd.Parameters.AddWithValue("@q", $"%{name.Trim()}%");
        cmd.Parameters.AddWithValue("@exact", name.Trim());
        var o = cmd.ExecuteScalar();
        return o == null ? 0 : Convert.ToInt32(o);
    }

    // ---- 1. search_pokemon ----
    internal string ToolSearchPokemon(JsonElement args)
    {
        var q = S(args, "q");
        var type = S(args, "type");
        var gen = I(args, "gen", 0);
        var sort = S(args, "sort") ?? "";
        var limit = Math.Clamp(I(args, "limit", 8), 1, 20);
        bool noFilter = string.IsNullOrWhiteSpace(q) && string.IsNullOrWhiteSpace(type) && gen <= 0;
        if (!new[] { "stat_total", "hp", "attack", "defense", "sp_attack", "sp_defense", "speed", "name_zh", "name_en", "national_no" }.Contains(sort))
        {
            sort = noFilter ? "stat_total" : "national_no";
        }
        var numericSort = sort != "name_zh" && sort != "name_en" && sort != "national_no";
        var desc = args.TryGetProperty("desc", out var dv)
            ? (dv.ValueKind == JsonValueKind.True || (dv.ValueKind == JsonValueKind.String && dv.GetString() == "true"))
            : numericSort || noFilter;

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        var where = new List<string>();
        if (!string.IsNullOrWhiteSpace(q))
        {
            where.Add("(name_zh LIKE @q OR name_en LIKE @q OR name_ja LIKE @q OR CAST(national_no AS TEXT)=@q)");
            cmd.Parameters.AddWithValue("@q", $"%{q.Trim()}%");
        }
        if (!string.IsNullOrWhiteSpace(type))
        {
            var i = 0;
            foreach (var t in type.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                where.Add($"types LIKE @t{i}");
                cmd.Parameters.AddWithValue($"@t{i}", $"%{t.Trim()}%");
                i++;
            }
        }
        if (gen > 0)
        {
            where.Add("gen=@gen");
            cmd.Parameters.AddWithValue("@gen", gen);
        }
        var whereSql = where.Count > 0 ? "WHERE " + string.Join(" AND ", where) : "";

        cmd.CommandText = $"SELECT COUNT(*) FROM pokemon {whereSql}";
        var total = Convert.ToInt32(cmd.ExecuteScalar());

        cmd.CommandText = $@"SELECT national_no, name_zh, name_en, types, hp, attack, defense, sp_attack, sp_defense, speed, stat_total
                             FROM pokemon {whereSql}
                             ORDER BY {sort} {(desc ? "DESC" : "ASC")}, national_no LIMIT @lim";
        cmd.Parameters.AddWithValue("@lim", limit);
        var rows = new List<string>();
        using (var r = cmd.ExecuteReader())
            while (r.Read())
                rows.Add($"#{r.GetInt32(0)} {r.GetString(1)}({r.GetString(2)}) [{r.GetString(3)}] HP{r.GetInt32(4)} 攻{r.GetInt32(5)} 防{r.GetInt32(6)} 特攻{r.GetInt32(7)} 特防{r.GetInt32(8)} 速{r.GetInt32(9)} 合计{r.GetInt32(10)}");
        if (rows.Count == 0) return "无结果";
        return $"共 {total} 只符合，按 {sort} {(desc ? "降序" : "升序")} 显示前 {rows.Count}:\n" + string.Join("\n", rows);
    }

    // ---- 2. get_pokemon ----
    internal string ToolGetPokemon(JsonElement args)
    {
        using var conn = Open();
        var no = ResolvePokemonNo(conn, args);
        if (no <= 0) return "未找到该宝可梦";
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"SELECT name_zh, name_en, name_ja, types, gen, hp, attack, defense, sp_attack, sp_defense, speed, stat_total,
                                   height_cm, weight_kg, color, category, catch_rate, description, detail_json
                            FROM pokemon WHERE national_no=@no";
        cmd.Parameters.AddWithValue("@no", no);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return "未找到该宝可梦";

        string zh = r.GetString(0), en = r.GetString(1), ja = r.IsDBNull(2) ? "" : r.GetString(2), types = r.GetString(3);
        int gen = r.GetInt32(4);
        int[] st = { r.GetInt32(5), r.GetInt32(6), r.GetInt32(7), r.GetInt32(8), r.GetInt32(9), r.GetInt32(10) };
        var detail = JsonDocument.Parse(r.GetString(18)).RootElement;

        var sb = new StringBuilder();
        sb.Append($"#{no} {zh}({en}/{ja}) [{types}] 第{gen}世代");
        if (!r.IsDBNull(15) && !string.IsNullOrEmpty(r.GetString(15))) sb.Append($" | {r.GetString(15)}");
        if (!r.IsDBNull(14) && !string.IsNullOrEmpty(r.GetString(14))) sb.Append($" 颜色:{r.GetString(14)}");
        sb.AppendLine();

        int speedRank;
        using (var c2 = conn.CreateCommand())
        {
            c2.CommandText = "SELECT COUNT(*)+1 FROM pokemon WHERE speed > @s";
            c2.Parameters.AddWithValue("@s", st[5]);
            speedRank = Convert.ToInt32(c2.ExecuteScalar());
        }
        sb.AppendLine($"种族值: HP{st[0]} 攻{st[1]} 防{st[2]} 特攻{st[3]} 特防{st[4]} 速{st[5]} 合计{r.GetInt32(11)}（速度排名 {speedRank}/1025）");
        if (!r.IsDBNull(12) && r.GetDouble(12) > 0) sb.Append($"身高 {r.GetDouble(12):0.#}cm");
        if (!r.IsDBNull(13) && r.GetDouble(13) > 0) sb.Append($" 体重 {r.GetDouble(13):0.#}kg");
        if (!r.IsDBNull(16) && !string.IsNullOrEmpty(r.GetString(16))) sb.Append($" 捕获率 {r.GetString(16)}");
        sb.AppendLine();

        // 特性（首个形态；支持 Name/NameEn 或 name/name_en 两种命名）
        if (detail.TryGetProperty("Forms", out var forms) && forms.GetArrayLength() > 0 &&
            forms[0].TryGetProperty("Abilities", out var abs) && abs.GetArrayLength() > 0)
        {
            var common = new List<string>();
            var hidden = new List<string>();
            foreach (var a in abs.EnumerateArray())
            {
                var nm = PStr(a, "Name") ?? PStr(a, "name") ?? "";
                var enAb = PStr(a, "NameEn") ?? PStr(a, "name_en") ?? "";
                var label = nm + (enAb == "" ? "" : $"({enAb})");
                var isHidden = (PStr(a, "IsHidden") ?? PStr(a, "is_hidden")) == "true" ||
                               (a.TryGetProperty("IsHidden", out var ih) && ih.ValueKind == JsonValueKind.True) ||
                               (a.TryGetProperty("is_hidden", out var ih2) && ih2.ValueKind == JsonValueKind.True);
                (isHidden ? hidden : common).Add(label);
            }
            var line = "特性: " + Join(common);
            if (hidden.Count > 0) line += " | 隐藏: " + Join(hidden);
            sb.AppendLine(line);
        }

        // 属性相克：用 typechart 对本属性行现算，不依赖 detail_json
        try
        {
            var chart = _chart.Value.GetProperty("chart");
            var zhMap = _chart.Value.GetProperty("zh");
            var defEn = types.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(t => ToEn(zhMap, t.Trim())).ToList();
            var weak = new List<string>();
            var resist = new List<string>();
            var immune = new List<string>();
            foreach (var p in zhMap.EnumerateObject())
            {
                double m = 1.0;
                foreach (var d in defEn)
                    if (chart.TryGetProperty(p.Name, out var row) && row.TryGetProperty(d, out var v)) m *= v.GetDouble();
                var zhn = p.Value.GetString() ?? "";
                if (m >= 2) weak.Add(m >= 4 ? $"{zhn}×4" : $"{zhn}×2");
                else if (m == 0) immune.Add(zhn);
                else if (m <= 0.5) resist.Add(m <= 0.25 ? $"{zhn}×0.25" : $"{zhn}×0.5");
            }
            sb.AppendLine($"受击相克: 弱 [{Join(weak)}] | 抗 [{Join(resist)}] | 免疫 [{Join(immune)}]");
        }
        catch { /* typechart 缺失时跳过 */ }

        // 形态（除首个形态外的种族值差异）
        if (detail.TryGetProperty("Stats", out var sts) && sts.GetArrayLength() > 1 &&
            detail.TryGetProperty("Forms", out var fms))
        {
            var statList = sts.EnumerateArray().ToList();
            var formLines = new List<string>();
            int fi = 0;
            foreach (var fm in fms.EnumerateArray())
            {
                if (fi > 0 && fi < statList.Count)
                {
                    var fn = PStr(fm, "Name") ?? PStr(fm, "name") ?? "";
                    var ft = "";
                    if (fm.TryGetProperty("Types", out var fty) || fm.TryGetProperty("types", out fty))
                        ft = string.Join(",", fty.EnumerateArray().Select(x => x.GetString()));
                    var dd = statList[fi].TryGetProperty("Data", out var dv) ? dv
                        : statList[fi].TryGetProperty("data", out var dv2) ? dv2 : default;
                    formLines.Add($"{fn}[{ft}] HP{JNum(dd, "Hp", "hp")} 攻{JNum(dd, "Attack", "attack")} 防{JNum(dd, "Defense", "defense")} 特攻{JNum(dd, "SpAttack", "sp_attack")} 特防{JNum(dd, "SpDefense", "sp_defense")} 速{JNum(dd, "Speed", "speed")}");
                }
                fi++;
            }
            if (formLines.Count > 0) sb.AppendLine("形态: " + string.Join(" | ", formLines.Take(6)));
        }

        // 招式汇总
        var (moveSummary, moveTop) = SummarizeMoves(detail);
        sb.AppendLine($"招式表: {moveSummary}");
        if (moveTop.Count > 0) sb.AppendLine("威力代表: " + string.Join(", ", moveTop));

        // 进化链（detail_json 常缺，回退读原始数据集）
        var evo = ReadRawField(conn, no, zh, "evolution_chains");
        if (evo != null) sb.AppendLine("进化: " + FormatEvolution(evo.Value));

        var desc = r.IsDBNull(17) ? "" : r.GetString(17);
        if (!string.IsNullOrEmpty(desc)) sb.AppendLine("图鉴: " + (desc.Length > 110 ? desc[..110] + "…" : desc));
        return sb.ToString().TrimEnd();
    }

    private static string? PStr(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int JNum(JsonElement el, params string[] keys)
    {
        if (el.ValueKind != JsonValueKind.Object) return 0;
        foreach (var k in keys)
            if (el.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number) return v.GetInt32();
        return 0;
    }

    private static string Join(List<string> list) => list.Count == 0 ? "无" : string.Join(",", list);

    /// <summary>从原始数据集 JSON 读取 detail_json 缺失的字段（evolution_chains 等）。</summary>
    private JsonElement? ReadRawField(SqliteConnection conn, int no, string zh, string field)
    {
        try
        {
            var root = PokedexPaths.GetDataRoot();
            var pokemonDir = Path.Combine(root, "pokemon");
            var file = Path.Combine(pokemonDir, $"{no:D4}-{zh}.json");
            if (!System.IO.File.Exists(file))
            {
                var any = Directory.GetFiles(pokemonDir, $"{no:D4}-*.json").FirstOrDefault();
                if (any == null) return null;
                file = any;
            }
            using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(file));
            if (doc.RootElement.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() > 0)
                return v.Clone();
        }
        catch { }
        return null;
    }

    private static string FormatEvolution(JsonElement chains)
    {
        var parts = new List<string>();
        foreach (var chain in chains.EnumerateArray())
        {
            var steps = new List<string>();
            foreach (var e in chain.EnumerateArray())
            {
                var nm = PStr(e, "name") ?? PStr(e, "Name") ?? "?";
                var cond = PStr(e, "text") ?? PStr(e, "Text");
                steps.Add(steps.Count == 0 ? nm : $"{nm}({cond})");
            }
            if (steps.Count > 1) parts.Add(string.Join(" → ", steps));
        }
        return parts.Count == 0 ? "无进化" : string.Join("；", parts);
    }

    /// <summary>取招式列表元素：兼容「扁平 MoveEntry 数组」（导入器产物）与「分组 {Form, Data} 数组」（脚本产物）两种形状。</summary>
    private static List<JsonElement> EntriesOf(JsonElement detail, string key)
    {
        var list = new List<JsonElement>();
        if (detail.TryGetProperty(key, out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var e in arr.EnumerateArray())
            {
                if (PStr(e, "Name") != null || PStr(e, "name") != null)
                {
                    list.Add(e);
                    continue;
                }
                if ((e.TryGetProperty("Data", out var d) || e.TryGetProperty("data", out d)) && d.ValueKind == JsonValueKind.Array)
                    foreach (var m in d.EnumerateArray()) list.Add(m);
            }
        return list;
    }

    private static (string summary, List<string> top) SummarizeMoves(JsonElement detail)
    {
        var learn = EntriesOf(detail, "LearnableMoves");
        var machine = EntriesOf(detail, "MachineMoves");
        var egg = EntriesOf(detail, "EggMoves");

        var moves = new List<(string Name, string Type, string Cat, int Power)>();
        foreach (var m in learn.Concat(machine))
        {
            var name = PStr(m, "Name") ?? PStr(m, "name");
            var pw = PStr(m, "Power") ?? PStr(m, "power");
            if (name != null && int.TryParse(pw, out var power) && power > 0)
                moves.Add((name, PStr(m, "Type") ?? PStr(m, "type") ?? "",
                    PStr(m, "Category") ?? PStr(m, "category") ?? "", power));
        }
        var top = moves.Distinct().OrderByDescending(m => m.Power).Take(6)
            .Select(m => $"{m.Name}({m.Type}·{m.Cat}·{m.Power})").ToList();
        return ($"升级{learn.Count} / 招式学习器{machine.Count} / 遗传{egg.Count}", top);
    }

    // ---- 3/4. 招式 ----
    internal string ToolSearchMove(JsonElement args)
    {
        var q = (S(args, "q") ?? "").Trim();
        using var conn = Open();

        List<string> Query(string pattern)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT move_no, name_zh, name_en, type, category, power, accuracy, description
                                FROM moves WHERE (name_zh LIKE @q OR name_en LIKE @q) AND move_no >= 1 ORDER BY move_no LIMIT 6";
            cmd.Parameters.AddWithValue("@q", pattern);
            var rows = new List<string>();
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                {
                    var desc = r.IsDBNull(7) ? "" : r.GetString(7);
                    rows.Add($"No.{r.GetInt32(0)} {r.GetString(1)}({r.GetString(2)}) [{r.GetString(3)}·{r.GetString(4)}] 威力:{(r.IsDBNull(5) ? "-" : r.GetString(5))} 命中:{(r.IsDBNull(6) ? "-" : r.GetString(6))}" +
                             (desc == "" ? "" : " — " + (desc.Length > 50 ? desc[..50] + "…" : desc)));
                }
            return rows;
        }

        // 先整串查；小模型常把中英文混在一起（如「喷射火焰 Fire Blast」），无结果时拆词重试
        var result = Query($"%{q}%");
        if (result.Count == 0 && q.Contains(' '))
            foreach (var token in q.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct())
            {
                result = Query($"%{token}%");
                if (result.Count > 0) break;
            }
        return result.Count > 0 ? string.Join("\n", result) : "无结果（提示：q 请用纯中文名或纯英文名，如「十万伏特」或「thunderbolt」）";
    }

    internal string ToolGetMove(JsonElement args)
    {
        var no = I(args, "no", 0);
        var name = S(args, "name");
        if (no <= 0 && name == null) return "需要 no（招式编号）或 name（招式名）";
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = no > 0
            ? @"SELECT move_no, name_zh, name_en, name_ja, type, category, power, accuracy, pp, description, effect_json, generation
                FROM moves WHERE move_no=@no LIMIT 1"
            : @"SELECT move_no, name_zh, name_en, name_ja, type, category, power, accuracy, pp, description, effect_json, generation
                FROM moves WHERE move_no > 0 AND (name_zh LIKE @name OR name_en LIKE @name) ORDER BY move_no LIMIT 1";
        cmd.Parameters.AddWithValue("@no", no);
        cmd.Parameters.AddWithValue("@name", $"%{name ?? ""}%");
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return "未找到该招式";
        var sb = new StringBuilder();
        sb.Append($"No.{r.GetInt32(0)} {r.GetString(1)}({r.GetString(2)}/{r.GetString(3)}) [{r.GetString(4)}·{r.GetString(5)}]");
        sb.Append($" 威力:{(r.IsDBNull(6) ? "-" : r.GetString(6))} 命中:{(r.IsDBNull(7) ? "-" : r.GetString(7))} PP:{(r.IsDBNull(8) ? "-" : r.GetString(8))} 第{r.GetInt32(11)}世代");
        var desc = r.IsDBNull(9) ? "" : r.GetString(9);
        if (desc != "") sb.Append("\n效果: ").Append(desc);
        if (!r.IsDBNull(10))
        {
            try
            {
                var tags = JsonSerializer.Deserialize<List<string>>(r.GetString(10));
                if (tags is { Count: > 0 }) sb.Append("\n标签: ").Append(string.Join("、", tags));
            }
            catch { }
        }
        return sb.ToString();
    }

    // ---- 5. 特性 ----
    private static Lazy<List<(string Zh, string Ja, string En, string Desc)>>? _abilities;

    internal string ToolSearchAbility(JsonElement args)
    {
        if (_abilities == null)
        {
            string? path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PokemonDex", "data", "ability_list.json");
            if (!System.IO.File.Exists(path))
            {
                try { path = Path.Combine(PokedexPaths.GetDataRoot(), "ability_list.json"); }
                catch { path = null; }
            }
            if (path == null || !System.IO.File.Exists(path)) return "特性数据文件不存在";
            var list = new List<(string Zh, string Ja, string En, string Desc)>();
            var arr = JsonDocument.Parse(System.IO.File.ReadAllText(path)).RootElement;
            foreach (var a in arr.EnumerateArray())
                list.Add((
                    PStr(a, "name_zh") ?? "",
                    PStr(a, "name_ja") ?? "",
                    PStr(a, "name_en") ?? "",
                    PStr(a, "description") ?? ""));
            _abilities = new Lazy<List<(string Zh, string Ja, string En, string Desc)>>(() => list);
        }
        var q = (S(args, "q") ?? "").Trim();
        var hits = _abilities.Value
            .Where(a => q == "" || a.Zh.Contains(q) || a.Ja.Contains(q) || a.En.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Desc.Contains(q))
            .Take(6)
            .Select(a => $"{a.Zh}({a.En}): {a.Desc}");
        var arr2 = hits.ToList();
        return arr2.Count > 0 ? string.Join("\n", arr2) : "无结果";
    }

    // ---- 6. 伤害 ----
    internal string ToolCalcDamage(JsonElement args)
    {
        using var conn = Open();
        var atkNo = 0;
        if (args.TryGetProperty("attackerNo", out var av) && av.TryGetInt32(out var a1)) atkNo = a1;
        else if (args.TryGetProperty("attackerName", out _)) atkNo = ResolveByName(conn, S(args, "attackerName"));
        var defNo = 0;
        if (args.TryGetProperty("defenderNo", out var dvv) && dvv.TryGetInt32(out var d1)) defNo = d1;
        else if (args.TryGetProperty("defenderName", out _)) defNo = ResolveByName(conn, S(args, "defenderName"));
        var moveNo = 0;
        if (args.TryGetProperty("moveNo", out var mv) && mv.TryGetInt32(out var m1)) moveNo = m1;
        else if (args.TryGetProperty("moveName", out _)) moveNo = ResolveMoveNo(conn, S(args, "moveName"));
        if (atkNo == 0 || defNo == 0 || moveNo == 0)
            return "需要攻击方与防御方（编号 no 或名字）以及招式（编号或名字）";

        var level = I(args, "level", 50);
        var req = new BattleController.DamageRequest
        {
            AttackerNo = atkNo,
            DefenderNo = defNo,
            MoveNo = moveNo,
            Level = level,
            DefenderLevel = I(args, "defenderLevel", level),
            Crit = B(args, "crit"),
            AttackerBurned = B(args, "burned"),
            AtkBoost = Math.Clamp(I(args, "atkBoost", 0), -6, 6),
            SpaBoost = Math.Clamp(I(args, "spaBoost", 0), -6, 6),
            DefBoost = Math.Clamp(I(args, "defBoost", 0), -6, 6),
            SpdBoost = Math.Clamp(I(args, "spdBoost", 0), -6, 6),
            Weather = S(args, "weather"),
            Terrain = S(args, "terrain"),
            Item = S(args, "item"),
            Ability = S(args, "ability"),
            Nature = S(args, "nature"),
        };
        var res = BattleController.DamageCore(conn, req);
        if (res == null) return "宝可梦或招式不存在（变化招式不参与伤害计算）";
        var j = (JsonElement)JsonSerializer.SerializeToElement(res);
        var mods = string.Join(",", j.GetProperty("mods").EnumerateArray().Select(x => x.GetString()));
        return $"{j.GetProperty("effectivenessText").GetString()}: {j.GetProperty("attackerName").GetString()} 用 {j.GetProperty("move").GetString()} 打 {j.GetProperty("defenderName").GetString()}" +
               $" 伤害 {j.GetProperty("minDamage").GetInt32()}~{j.GetProperty("maxDamage").GetInt32()}" +
               $"（对方 HP{j.GetProperty("defenderMaxHp").GetDouble():0} 的 {j.GetProperty("hpPercentMin").GetDouble()}%~{j.GetProperty("hpPercentMax").GetDouble()}%）" +
               (mods == "" ? "" : $" 修正[{mods}]") +
               (j.GetProperty("guaranteedKo").GetBoolean() ? " 必定一击倒地" : j.GetProperty("possibleKo").GetBoolean() ? " 有概率一击倒地" : "");
    }

    // ---- 7. 打击面 ----
    internal string ToolCalcCoverage(JsonElement args)
    {
        using var conn = Open();
        var atkNo = args.TryGetProperty("attackerNo", out var an) && an.TryGetInt32(out var a2) && a2 > 0
            ? a2
            : ResolvePokemonNo(conn, args);
        if (atkNo <= 0) return "未找到攻击方";

        var moveNos = new List<int>();
        var unknownNames = new List<string>();
        if (args.TryGetProperty("moveNos", out var mns) && mns.ValueKind == JsonValueKind.Array)
            foreach (var m in mns.EnumerateArray())
                if (m.TryGetInt32(out var mn)) moveNos.Add(mn);
        // 也接受按名字传招式：moveNames 数组或逗号分隔字符串
        var names = new List<string>();
        if (args.TryGetProperty("moveNames", out var mnEls) && mnEls.ValueKind == JsonValueKind.Array)
            foreach (var m in mnEls.EnumerateArray())
                if (m.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(m.GetString())) names.Add(m.GetString()!.Trim());
        if (args.TryGetProperty("moveNames", out var mnStr) && mnStr.ValueKind == JsonValueKind.String)
            names.AddRange((mnStr.GetString() ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()));
        foreach (var nm in names)
        {
            var resolved = ResolveMoveNo(conn, nm);
            if (resolved > 0) moveNos.Add(resolved);
            else unknownNames.Add(nm);
        }
        moveNos = moveNos.Distinct().Take(4).ToList();
        if (moveNos.Count == 0)
            return "需要 moveNos 或 moveNames（最多4个招式）；可先用 get_pokemon 或 search_move 查到编号再调用" +
                   (unknownNames.Count > 0 ? "。以下名字未识别: " + string.Join("、", unknownNames) : "");

        var level = I(args, "level", 50);
        var moves = new List<(int No, string Name)>();
        foreach (var mno in moveNos)
        {
            using var mc = conn.CreateCommand();
            mc.CommandText = "SELECT name_zh, power FROM moves WHERE move_no=@no";
            mc.Parameters.AddWithValue("@no", mno);
            using var mr = mc.ExecuteReader();
            if (mr.Read() && int.TryParse(mr.IsDBNull(1) ? "0" : mr.GetString(1), out var pw) && pw > 0)
                moves.Add((mno, mr.GetString(0)));
        }
        if (moves.Count == 0) return "招式都不存在或为变化招式（威力0），无法计算打击面";

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT national_no, name_zh, types FROM pokemon ORDER BY national_no";
        using var r = cmd.ExecuteReader();
        var targets = new List<(int No, string Name, string Types, string Move, double MinPct, double MaxPct, double Eff, bool Gko, bool Pko)>();
        while (r.Read())
        {
            var defNo = r.GetInt32(0);
            if (defNo == atkNo) continue;
            (string Move, double MinPct, double MaxPct, double Eff, bool Gko, bool Pko)? best = null;
            foreach (var (mno, _) in moves)
            {
                var req = new BattleController.DamageRequest { AttackerNo = atkNo, DefenderNo = defNo, MoveNo = mno, Level = level, DefenderLevel = level };
                var res = BattleController.DamageCore(conn, req);
                if (res == null) continue;
                var j = (JsonElement)JsonSerializer.SerializeToElement(res);
                var maxHp = j.GetProperty("defenderMaxHp").GetDouble();
                if (maxHp <= 0) continue;
                var minP = Math.Round(j.GetProperty("minDamage").GetDouble() / maxHp * 100, 1);
                var maxP = Math.Round(j.GetProperty("maxDamage").GetDouble() / maxHp * 100, 1);
                if (best == null || maxP > best.Value.MaxPct)
                    best = (j.GetProperty("move").GetString() ?? "", minP, maxP,
                        j.GetProperty("effectiveness").GetDouble(),
                        j.GetProperty("guaranteedKo").GetBoolean(), j.GetProperty("possibleKo").GetBoolean());
            }
            if (best != null)
                targets.Add((defNo, r.GetString(1), r.GetString(2), best.Value.Move, best.Value.MinPct, best.Value.MaxPct, best.Value.Eff, best.Value.Gko, best.Value.Pko));
        }
        if (targets.Count == 0) return "没有可计算的目标";

        var x2 = targets.Count(t => t.Eff >= 2);
        var immune = targets.Where(t => t.Eff == 0).ToList();
        var ohko = targets.Count(t => t.Gko);
        var maybe = targets.Count(t => t.Pko && !t.Gko);
        var twoHit = targets.Count(t => t.MaxPct >= 50);
        var sorted = targets.OrderByDescending(t => t.MaxPct).ToList();

        var sb = new StringBuilder();
        sb.AppendLine($"打击面（{level}级、无努力无性格修正；检查 {targets.Count} 只目标；招式: {string.Join("/", moves.Select(m => m.Name))}）:");
        sb.AppendLine($"效果拔群 {x2} 只 | 一击必杀 {ohko} 只 | 可能一击 {maybe} 只 | 两击内可倒 {twoHit} 只 | 完全无效 {immune.Count} 只");
        sb.AppendLine("打得最疼的目标:");
        foreach (var t in sorted.Take(8))
            sb.AppendLine($"  #{t.No} {t.Name}[{t.Types}] 用{t.Move} {t.MinPct}%~{t.MaxPct}%" + (t.Gko ? " 必杀" : t.Pko ? " 可能必杀" : ""));
        if (immune.Count > 0)
            sb.AppendLine("完全无效: " + string.Join("、", immune.Take(8).Select(t => $"{t.Name}#{t.No}")) + (immune.Count > 8 ? " 等" : ""));
        var result = sb.ToString().TrimEnd();

        // 结果持久化：数据更新时统一清空，下次同参查询直接命中
        var cacheKey = PokemonDex.Core.Store.DerivedStore.CoverageKey("ai", atkNo, string.Join(",", moveNos), level);
        try { _derived.SetCoverage(cacheKey, result); } catch { }
        return result;
    }

    // ---- 8. 速度线 ----
    internal string ToolSpeedTiers(JsonElement args)
    {
        using var conn = Open();
        var no = ResolvePokemonNo(conn, args);
        if (no <= 0) return "未找到该宝可梦";
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name_zh, speed FROM pokemon WHERE national_no=@no";
        cmd.Parameters.AddWithValue("@no", no);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return "未找到该宝可梦";
        var zh = r.GetString(0);
        var baseSpeed = r.GetInt32(1);

        int rank;
        using (var c2 = conn.CreateCommand())
        {
            c2.CommandText = "SELECT COUNT(*)+1 FROM pokemon WHERE speed > @s";
            c2.Parameters.AddWithValue("@s", baseSpeed);
            rank = Convert.ToInt32(c2.ExecuteScalar());
        }
        var full = baseSpeed + 68;
        var maxs = (int)Math.Floor((baseSpeed + 68) * 1.1);
        var zero = (int)Math.Floor((baseSpeed + 5) * 0.9);

        var faster = new List<string>();
        using (var c3 = conn.CreateCommand())
        {
            c3.CommandText = "SELECT name_zh, speed FROM pokemon WHERE speed > @s ORDER BY speed ASC LIMIT 3";
            c3.Parameters.AddWithValue("@s", baseSpeed);
            using var r3 = c3.ExecuteReader();
            while (r3.Read()) faster.Add($"{r3.GetString(0)} {r3.GetInt32(1)}");
        }
        return $"{zh} 种族速度 {baseSpeed}（全图鉴第 {rank}/1025）\n50级速度线: 满速 {full} | 极速 {maxs} | 0速 {zero}\n比它快的代表: " +
               (faster.Count > 0 ? string.Join("、", faster) : "无（已是最快）");
    }

    // ---- 9. 相性 ----
    internal string ToolTypeEffect(JsonElement args)
    {
        var atk = S(args, "atkType") ?? "";
        var defs = new List<string>();
        if (args.TryGetProperty("defTypes", out var dt) && dt.ValueKind == JsonValueKind.Array)
            foreach (var x in dt.EnumerateArray()) defs.Add(x.GetString() ?? "");
        if (defs.Count == 0 && S(args, "defType") is { Length: > 0 } d1) defs.Add(d1);
        if (atk == "" || defs.Count == 0) return "需要 atkType 与 defTypes";
        var chart = _chart.Value.GetProperty("chart");
        var zhMap = _chart.Value.GetProperty("zh");
        var en = ToEn(zhMap, atk);
        double m = 1.0;
        foreach (var def in defs)
        {
            var den = ToEn(zhMap, def);
            if (chart.TryGetProperty(en, out var row) && row.TryGetProperty(den, out var v)) m *= v.GetDouble();
        }
        return $"{atk} → [{string.Join(",", defs)}] 倍数: x{m}";
    }

    private static string ToEn(JsonElement zhMap, string typeZh)
    {
        foreach (var p in zhMap.EnumerateObject())
            if (p.Value.GetString() == typeZh) return p.Name;
        return typeZh;
    }

    private static JsonElement LoadChart()
    {
        foreach (var dir in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var path = Path.Combine(dir, "typechart.json");
            if (System.IO.File.Exists(path))
                return JsonDocument.Parse(System.IO.File.ReadAllText(path)).RootElement.Clone();
        }
        throw new FileNotFoundException("typechart.json 未找到");
    }

    /// <summary>
    /// 流式拆分 &lt;think&gt;...&lt;/think&gt;：思考内容路由到 Thinking，其余路由到 Content。
    /// 标签可能被流式切块打断，用短缓冲驻留尾部以识别跨块标签。
    /// </summary>
    internal sealed class ThinkStreamFilter
    {
        private bool _inThink;
        private string _buf = "";
        private const string OpenTag = "<think>";
        private const string CloseTag = "</think>";

        public IEnumerable<(bool Think, string Text)> Feed(string text)
        {
            _buf += text;
            while (true)
            {
                if (!_inThink)
                {
                    var open = _buf.IndexOf(OpenTag, StringComparison.Ordinal);
                    if (open >= 0)
                    {
                        if (open > 0) yield return (false, _buf[..open]);
                        _buf = _buf[(open + OpenTag.Length)..];
                        _inThink = true;
                        continue;
                    }
                    var keep = Math.Min(_buf.Length, OpenTag.Length - 1);
                    if (_buf.Length > keep)
                    {
                        yield return (false, _buf[..^keep]);
                        _buf = _buf[^keep..];
                    }
                    yield break;
                }
                var close = _buf.IndexOf(CloseTag, StringComparison.Ordinal);
                if (close >= 0)
                {
                    if (close > 0) yield return (true, _buf[..close]);
                    _buf = _buf[(close + CloseTag.Length)..];
                    _inThink = false;
                    continue;
                }
                var keep2 = Math.Min(_buf.Length, CloseTag.Length - 1);
                if (_buf.Length > keep2)
                {
                    yield return (true, _buf[..^keep2]);
                    _buf = _buf[^keep2..];
                }
                yield break;
            }
        }

        public IEnumerable<(bool Think, string Text)> Flush()
        {
            if (_buf.Length == 0) yield break;
            yield return (_inThink, _buf);
            _buf = "";
        }
    }

    public class HistoryRequest { public List<ChatMessage>? Messages { get; set; } }
    public class ChatRequest { public string? Model { get; set; } public List<ChatMessage>? Messages { get; set; } }
    public class ToolCall { public string? Name { get; set; } public JsonElement Args { get; set; } }
}
