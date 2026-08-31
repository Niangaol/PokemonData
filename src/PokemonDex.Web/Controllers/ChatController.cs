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
    private static Lazy<JsonElement> _chart = new(() =>
        JsonDocument.Parse(System.IO.File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(), "typechart.json"))).RootElement.Clone());

    private const string SystemPrompt = """
        你是 PokemonDex 宝可梦快速查询助手。回答前必须用工具查询真实数据，禁止编造。
        可用工具（在回复中用 <tool>{"name":"...","args":{...}}</tool> 调用，每次一个，等结果后再继续）：
        1. search_pokemon  {"q":"皮卡丘 或 编号"}       → 搜索宝可梦
        2. get_pokemon     {"no":25}                    → 种族值/属性/特性/招式
        3. calc_damage     {"attackerNo":6,"defenderNo":9,"moveNo":52,"level":50} → 伤害计算(16档)
        4. type_effect     {"atkType":"电","defTypes":["水","飞行"]} → 属性相性倍数
        5. search_move     {"q":"日光束"} → 查招式(编号/威力/属性)
        6. calc_damage 也支持名字与天气: {"attackerName":"喷火龙","defenderName":"妙蛙花","moveName":"日光束","weather":"sun","level":50}
        规则：查到数据后用简洁中文回答（种族值用列表，伤害给范围和HP百分比）。不需要工具的闲聊直接回答。
        """;

    public ChatController(IAssistantProvider assistant)
    {
        _assistant = assistant;
        _connectionString = PokedexPaths.GetConnectionString();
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
        cmd.CommandText = "DELETE FROM chat_messages"; cmd.ExecuteNonQuery();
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
        var http = HttpContext;

        var history = req?.Messages ?? new();
        var convo = new List<ChatMessage> { ChatMessage.System(SystemPrompt) };
        foreach (var m in history.TakeLast(12)) convo.Add(m);

        try
        {
            for (var round = 0; round < 4; round++)
            {
                var content = new StringBuilder();
                var thinking = new StringBuilder();
                await foreach (var chunk in _assistant.ChatStreamAsync(convo, req?.Model))
                {
                    if (!string.IsNullOrEmpty(chunk.Thinking))
                    {
                        thinking.Append(chunk.Thinking);
                        await Sse(new { type = "thinking", text = chunk.Thinking });
                    }
                    if (!string.IsNullOrEmpty(chunk.Content))
                    {
                        content.Append(chunk.Content);
                        await Sse(new { type = "content", text = chunk.Content });
                    }
                }

                var text = content.ToString();
                var toolMatch = System.Text.RegularExpressions.Regex.Match(text, @"<tool>\s*(\{.*?\})\s*</tool>", System.Text.RegularExpressions.RegexOptions.Singleline);
                if (!toolMatch.Success)
                {
                    // 最终回答，但剥离可能混入的 tool 标签
                    var cleaned = System.Text.RegularExpressions.Regex.Replace(text, @"<tool>.*?</tool>", "", System.Text.RegularExpressions.RegexOptions.Singleline).Trim();
                    if (cleaned != text.Trim()) { await Sse(new { type = "clear_content" }); await Sse(new { type = "content", text = cleaned }); }
                    break;
                }

                // 解析并执行工具
                ToolCall? call = null;
                try
                {
                    var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                    call = JsonSerializer.Deserialize<ToolCall>(toolMatch.Groups[1].Value, opts);
                }
                catch (JsonException) { }
                if (call == null || string.IsNullOrEmpty(call.Name)) break;
                if (call == null) break;

                var argsSafe = call.Args.ValueKind == JsonValueKind.Object ? call.Args : JsonSerializer.SerializeToElement(new { });
                await Sse(new { type = "tool", name = call.Name, args = argsSafe });
                var result = ExecuteTool(call.Name, argsSafe);

                convo.Add(new ChatMessage("assistant", text));
                convo.Add(new ChatMessage("tool", result));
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

    private string ExecuteTool(string? name, JsonElement args)
    {
        try
        {
            switch (name)
            {
                case "search_pokemon":
                {
                    var q = args.GetProperty("q").GetString() ?? "";
                    using var conn = Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "SELECT national_no, name_zh, name_en, types, stat_total FROM pokemon WHERE name_zh LIKE @q OR name_en LIKE @q OR CAST(national_no AS TEXT)=@q LIMIT 5";
                    cmd.Parameters.AddWithValue("@q", $"%{q}%");
                    var rows = new List<string>();
                    using (var r = cmd.ExecuteReader())
                        while (r.Read())
                            rows.Add($"#{r.GetInt32(0)} {r.GetString(1)}({r.GetString(2)}) 属性:{r.GetString(3)} 种族值合计:{r.GetInt32(4)}");
                    return rows.Count > 0 ? string.Join("\n", rows) : "无结果";
                }
                case "get_pokemon":
                {
                    var no = args.GetProperty("no").GetInt32();
                    using var conn = Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "SELECT name_zh, types, hp, attack, defense, sp_attack, sp_defense, speed, detail_json FROM pokemon WHERE national_no=@no";
                    cmd.Parameters.AddWithValue("@no", no);
                    using var r = cmd.ExecuteReader();
                    if (!r.Read()) return "未找到";
                    var d = JsonDocument.Parse(r.GetString(8)).RootElement;
                    var moves = new List<string>();
                    foreach (var key in new[] { "LearnableMoves", "MachineMoves" })
                        foreach (var m in (d.TryGetProperty(key, out var arr) ? arr : JsonDocument.Parse("[]").RootElement).EnumerateArray().Take(30))
                        {
                            var power = m.TryGetProperty("Power", out var pw) ? pw.GetString() : null;
                            moves.Add($"{m.GetProperty("Name").GetString()}({(m.TryGetProperty("Type", out var tp) ? tp.GetString() : "")}/{(m.TryGetProperty("Category", out var ct) ? ct.GetString() : "")}/威力{(power ?? "-")})");
                        }
                    var formInfo = new List<string>();
                    if (d.TryGetProperty("Forms", out var fms) && d.TryGetProperty("Stats", out var sts))
                    {
                        var statList = sts.EnumerateArray().ToList();
                        int fi = 0;
                        foreach (var fm in fms.EnumerateArray())
                        {
                            var fn = fm.TryGetProperty("Name", out var fnn) ? fnn.GetString() : "";
                            if (fi < statList.Count)
                            {
                                var dd = statList[fi].TryGetProperty("Data", out var dv) ? dv : default;
                                int sp = dd.ValueKind == JsonValueKind.Object && dd.TryGetProperty("Speed", out var sv) ? sv.GetInt32() : 0;
                                if (fi > 0) formInfo.Add($"{fn} 速{sp}");
                            }
                            fi++;
                        }
                    }
                    var head = $"{r.GetString(0)} 属性:{r.GetString(1)} 种族值: HP{r.GetInt32(2)} 攻{r.GetInt32(3)} 防{r.GetInt32(4)} 特攻{r.GetInt32(5)} 特防{r.GetInt32(6)} 速{r.GetInt32(7)}";
                    return head + (formInfo.Count > 0 ? "\n形态: " + string.Join(", ", formInfo) : "") + "\n招式: " + string.Join(", ", moves);
                }
                case "calc_damage":
                {
                    int Resolve(string prop, string col)
                    {
                        if (args.TryGetProperty(prop, out var nv))
                        {
                            var q = nv.GetString() ?? "";
                            using var c2 = Open();
                            using var m2 = c2.CreateCommand();
                            m2.CommandText = $"SELECT national_no FROM pokemon WHERE name_zh LIKE @q OR name_en LIKE @q LIMIT 1";
                            m2.Parameters.AddWithValue("@q", $"%{q}%");
                            var o2 = m2.ExecuteScalar();
                            if (o2 != null) return Convert.ToInt32(o2);
                        }
                        return 0;
                    }
                    int ResolveMove(string q)
                    {
                        using var c3 = Open();
                        using var m3 = c3.CreateCommand();
                        m3.CommandText = "SELECT move_no FROM moves WHERE name_zh LIKE @q OR name_en LIKE @q LIMIT 1";
                        m3.Parameters.AddWithValue("@q", $"%{q}%");
                        var o3 = m3.ExecuteScalar();
                        return o3 == null ? 0 : Convert.ToInt32(o3);
                    }
                    var atkNo = args.TryGetProperty("attackerNo", out var av) ? av.GetInt32() : Resolve("attackerName", "name_zh");
                    var defNo = args.TryGetProperty("defenderNo", out var dv2) ? dv2.GetInt32() : Resolve("defenderName", "name_zh");
                    var moveNo = args.TryGetProperty("moveNo", out var mv) ? mv.GetInt32() : (args.TryGetProperty("moveName", out var mn) ? ResolveMove(mn.GetString() ?? "") : 0);
                    var level = args.TryGetProperty("level", out var lv) && lv.TryGetInt32(out var l) ? l : 50;
                    using var conn = Open();
                    var req = new BattleController.DamageRequest
                    {
                        AttackerNo = atkNo, DefenderNo = defNo, MoveNo = moveNo, Level = level, DefenderLevel = level,
                        Weather = args.TryGetProperty("weather", out var w) ? w.GetString() : null,
                        Terrain = args.TryGetProperty("terrain", out var te) ? te.GetString() : null,
                        AtkBoost = args.TryGetProperty("atkBoost", out var ab) && ab.TryGetInt32(out var abv) ? abv : 0,
                        SpaBoost = args.TryGetProperty("spaBoost", out var sb) && sb.TryGetInt32(out var sbv) ? sbv : 0
                    };
                    var res = BattleController.DamageCore(conn, req);
                    if (res == null) return "宝可梦或招式不存在";
                    var j = (JsonElement)JsonSerializer.SerializeToElement(res);
                    return $"{j.GetProperty("effectivenessText").GetString()}: {j.GetProperty("attackerName").GetString()} 用 {j.GetProperty("move").GetString()} 打 {j.GetProperty("defenderName").GetString()} 伤害 {j.GetProperty("minDamage").GetInt32()}~{j.GetProperty("maxDamage").GetInt32()} (HP{j.GetProperty("defenderMaxHp").GetDouble():0} 的 {j.GetProperty("hpPercentMin").GetDouble()}%~{j.GetProperty("hpPercentMax").GetDouble()}%)" + (j.GetProperty("guaranteedKo").GetBoolean() ? " 必定一击倒地" : j.GetProperty("possibleKo").GetBoolean() ? " 有概率一击倒地" : "");
                }
                case "search_move":
                {
                    var q = args.GetProperty("q").GetString() ?? "";
                    using var conn = Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "SELECT move_no, name_zh, type, category, power FROM moves WHERE name_zh LIKE @q OR name_en LIKE @q LIMIT 5";
                    cmd.Parameters.AddWithValue("@q", $"%{q}%");
                    var rows = new List<string>();
                    using (var r = cmd.ExecuteReader())
                        while (r.Read())
                            rows.Add($"No.{r.GetInt32(0)} {r.GetString(1)} 属性:{r.GetString(2)} {r.GetString(3)} 威力:{(r.IsDBNull(4) ? "-" : r.GetString(4))}");
                    return rows.Count > 0 ? string.Join("\n", rows) : "无结果";
                }
                case "type_effect":
                {
                    var atk = args.GetProperty("atkType").GetString() ?? "";
                    var defs = args.GetProperty("defTypes").EnumerateArray().Select(x => x.GetString() ?? "").ToList();
                    var chart = _chart.Value.GetProperty("chart");
                    var zhMap = _chart.Value.GetProperty("zh");
                    string? en = null;
                    foreach (var p in zhMap.EnumerateObject()) if (p.Value.GetString() == atk) en = p.Name;
                    en ??= atk;
                    double m = 1.0;
                    foreach (var def in defs)
                    {
                        string? den = null;
                        foreach (var p in zhMap.EnumerateObject()) if (p.Value.GetString() == def) den = p.Name;
                        den ??= def;
                        if (chart.TryGetProperty(en, out var row) && row.TryGetProperty(den, out var v)) m *= v.GetDouble();
                    }
                    return $"{atk} → [{string.Join(",", defs)}] 倍数: x{m}";
                }
                default: return $"未知工具 {name}";
            }
        }
        catch (Exception ex) { return "工具错误: " + ex.Message; }
    }


    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "CREATE TABLE IF NOT EXISTS chat_messages (id INTEGER PRIMARY KEY AUTOINCREMENT, role TEXT NOT NULL, content TEXT NOT NULL, thinking TEXT, created_at TEXT NOT NULL)";
        cmd.ExecuteNonQuery();
        return conn;
    }

    public class HistoryRequest { public List<ChatMessage>? Messages { get; set; } }
    public class ChatRequest { public string? Model { get; set; } public List<ChatMessage>? Messages { get; set; } }
    public class ToolCall { public string? Name { get; set; } public JsonElement Args { get; set; } }
}
