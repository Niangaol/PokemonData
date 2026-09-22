using System.Text.Json;
using PokemonDex.Core.Models;

namespace PokemonDex.Web.Agents;

/// <summary>
/// Agent 协议工具：历史裁剪、结果截断、工具调用提取（原生 tools 之外的文本协议兜底）、
/// 以及推理模型 &lt;think&gt; 标签的流式拆分。与 HTTP 无关，便于单测。
/// </summary>
public static class AgentProtocol
{
    /// <summary>
    /// 历史裁剪：从最新往回收集直到字符预算用完；最近一条用户提问无论如何保留。
    /// 曾因"裁掉了用户最新提问"导致模型答非所问（commit 2dd4a35），故 user 提问不可被预算挤掉。
    /// </summary>
    internal static List<ChatMessage> TrimHistory(IReadOnlyList<ChatMessage> history, int maxChars = 6000)
    {
        var result = new List<ChatMessage>();
        var used = 0;
        for (var i = history.Count - 1; i >= 0; i--)
        {
            var m = history[i];
            if (string.IsNullOrWhiteSpace(m.Content)) continue;
            var isLatestUser = m.Role == "user" && !result.Any(r => r.Role == "user");
            if (!isLatestUser && used + m.Content.Length > maxChars) break;
            result.Insert(0, m);
            used += m.Content.Length;
        }
        return result;
    }

    /// <summary>工具结果过长时截断：多轮累计容易撑爆模型上下文窗口（Ollama num_ctx 超限会直接报错）。</summary>
    internal const int MaxToolResultChars = 2500;

    internal static string TruncateResult(string result)
    {
        if (result.Length <= MaxToolResultChars) return result;
        return result[..MaxToolResultChars] + $"\n(结果过长已截断，原 {result.Length} 字；请用更精确的参数缩小范围重查)";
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

        // 截断兜底：max_tokens 用完时标签可能没闭合，成对正则匹配不到，会把工具调用当正文丢掉。
        // 先移除已成对匹配的部分，再从残留文本里抓未闭合的 <tool> / <tool_call> 尾巴。
        var residual = System.Text.RegularExpressions.Regex.Replace(text, @"<tool>\s*.*?\s*</tool>", "", System.Text.RegularExpressions.RegexOptions.Singleline);
        residual = System.Text.RegularExpressions.Regex.Replace(residual, @"<tool_call>\s*.*?\s*</tool_call>", "", System.Text.RegularExpressions.RegexOptions.Singleline);
        foreach (System.Text.RegularExpressions.Match m in
                 System.Text.RegularExpressions.Regex.Matches(residual, @"<(tool|tool_call)>\s*(.+)$",
                     System.Text.RegularExpressions.RegexOptions.Singleline))
            TryFromJson(m.Groups[2].Value.Trim());
        return result;
    }

    /// <summary>容错解析模型输出的 JSON：原样 → 补右括号 → 删多余右括号，逐个尝试；引号数为奇数（截断在字符串中间）时先补右引号。</summary>
    private static JsonElement? TryParseFlexibleJson(string raw)
    {
        var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var bases = raw.Count(c => c == '"') % 2 == 1 ? new[] { raw, raw + "\"" } : new[] { raw };
        foreach (var baseRaw in bases)
        {
            var candidates = new List<string> { baseRaw };
            for (var i = 1; i <= 3; i++) candidates.Add(baseRaw + new string('}', i));
            var trimmed = baseRaw.TrimEnd();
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
        }
        return null;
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
}
