using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PokemonDex.Core.Ai;
using PokemonDex.Core.Models;

namespace PokemonDex.Web.Agents;

/// <summary>Agent 循环向上层抛出的一个事件（由 ChatController 序列化成 SSE）。</summary>
public sealed record AgentEvent(
    string Type,
    string? Text = null,
    string? Name = null,
    JsonElement? Args = null,
    bool? Ok = null,
    string? Preview = null);

/// <summary>
/// Agent 循环：流式对话 → 收集工具调用 → 执行 → 回灌结果 → 再对话，直到模型给出最终回答。
///
/// 两条路径：
/// 1. **原生 tools 协议**（首选）：请求带 tools，读 delta.tool_calls，工具结果按 role=tool + tool_call_id 回灌；
/// 2. **文本协议兜底**：模型把 &lt;tool&gt;{...}&lt;/tool&gt; 写在正文里（服务端不支持 tools，或模型不遵守工具协议），
///    由 AgentProtocol.ExtractToolCalls 解析，工具结果降级为 user 消息回灌。
/// </summary>
public sealed class AgentRunner
{
    public const int MaxRounds = 6;

    private readonly IAssistantProvider _assistant;
    private readonly AgentToolRegistry _registry;
    private readonly ILogger _logger;

    public AgentRunner(IAssistantProvider assistant, AgentToolRegistry registry, ILogger? logger = null)
    {
        _assistant = assistant;
        _registry = registry;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>系统提示：人设 + 规则 + 由工具注册表生成的能力目录（原生 tools 不可用时的兜底说明）。</summary>
    public string BuildSystemPrompt()
    {
        var sb = new StringBuilder();
        sb.AppendLine("你是 PokemonDex 宝可梦数据助手，可以查询图鉴全部数据并做对战计算。");
        sb.AppendLine("规则：");
        sb.AppendLine("1. 回答前必须用工具查真实数据，禁止编造数值；工具查不到的就直说查不到。");
        sb.AppendLine("2. 优先使用平台提供的函数调用能力。若不可用，改在回复里写 <tool>{\"name\":\"工具名\",\"args\":{...}}</tool>，");
        sb.AppendLine("   可以一次写多个工具；工具结果会自动回给你，最后用简洁中文总结，且不要再输出 tool 标签。");
        sb.AppendLine("3. 谁更快用 speed_tiers；一套招式能打谁用 calc_coverage；任何伤害数值都必须来自 calc_damage。");
        sb.AppendLine("4. 用户会用俗称缩写（如「Y喷」=喷火龙 Mega Y、「X喷」=喷火龙 Mega X、「日光术」可能指日光束），");
        sb.AppendLine("   不确定就先用 search_pokemon / search_move 查证，查无此名再换关键词。");
        sb.AppendLine("5. 与宝可梦无关的闲聊直接回答，不必调用工具。");
        sb.AppendLine();
        sb.AppendLine("可用工具：");
        sb.Append(_registry.BuildFallbackCatalog());
        return sb.ToString();
    }

    public async IAsyncEnumerable<AgentEvent> RunAsync(
        IReadOnlyList<ChatMessage> history,
        string? model,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var convo = new List<ChatMessage> { ChatMessage.System(BuildSystemPrompt()) };
        convo.AddRange(AgentProtocol.TrimHistory(history));
        var definitions = AgentToolRegistry.Definitions;

        for (var round = 0; round < MaxRounds && !ct.IsCancellationRequested; round++)
        {
            var content = new StringBuilder();
            var thinkFilter = new AgentProtocol.ThinkStreamFilter();
            var accs = new SortedDictionary<int, ToolAccumulator>();

            await foreach (var chunk in _assistant.ChatStreamAsync(convo, model, definitions, ct))
            {
                if (chunk.HasToolCall)
                {
                    if (!accs.TryGetValue(chunk.ToolCallIndex, out var acc))
                    {
                        acc = new ToolAccumulator();
                        accs[chunk.ToolCallIndex] = acc;
                    }
                    if (!string.IsNullOrEmpty(chunk.ToolCallId)) acc.Id = chunk.ToolCallId!;
                    if (!string.IsNullOrEmpty(chunk.ToolCallName)) acc.Name = chunk.ToolCallName!;
                    if (!string.IsNullOrEmpty(chunk.ToolCallArgumentsDelta)) acc.Args.Append(chunk.ToolCallArgumentsDelta);
                    continue;
                }
                if (!string.IsNullOrEmpty(chunk.Thinking))
                    yield return new AgentEvent("thinking", Text: chunk.Thinking);
                if (string.IsNullOrEmpty(chunk.Content)) continue;
                foreach (var (isThink, piece) in thinkFilter.Feed(chunk.Content))
                {
                    if (string.IsNullOrEmpty(piece)) continue;
                    yield return isThink
                        ? new AgentEvent("thinking", Text: piece)
                        : new AgentEvent("content", Text: piece);
                    if (!isThink) content.Append(piece);
                }
            }
            foreach (var (isThink, piece) in thinkFilter.Flush())
            {
                if (string.IsNullOrEmpty(piece)) continue;
                yield return isThink
                    ? new AgentEvent("thinking", Text: piece)
                    : new AgentEvent("content", Text: piece);
                if (!isThink) content.Append(piece);
            }

            var text = content.ToString();
            var native = accs.Values
                .Where(a => !string.IsNullOrWhiteSpace(a.Name))
                .Select(a => a.ToToolCall())
                .ToList();

            // 路径 2：文本协议兜底
            if (native.Count == 0)
            {
                var parsed = AgentProtocol.ExtractToolCalls(text);
                if (parsed.Count == 0)
                {
                    var cleaned = StripToolTags(text);
                    if (cleaned != text.Trim())
                    {
                        yield return new AgentEvent("clear_content");
                        yield return new AgentEvent("content", Text: cleaned);
                    }
                    yield break;
                }
                convo.Add(ChatMessage.Assistant(text));
                var fallbackCalls = parsed.Select(p => new ToolCall
                {
                    Id = "text_" + Guid.NewGuid().ToString("N")[..12],
                    Name = p.Name,
                    Arguments = p.Args.ValueKind == JsonValueKind.Undefined ? "{}" : p.Args.GetRawText()
                }).ToList();
                foreach (var c in fallbackCalls)
                    yield return new AgentEvent("tool", Name: c.Name, Args: TryParseArgs(c.Arguments));
                var fbResults = await ExecuteAllAsync(fallbackCalls, ct);
                for (var i = 0; i < fallbackCalls.Count; i++)
                {
                    var body = AgentProtocol.TruncateResult(fbResults[i]);
                    convo.Add(ChatMessage.ToolResultAsUser(fallbackCalls[i].Name, body));
                    yield return new AgentEvent("tool_result", Name: fallbackCalls[i].Name,
                        Ok: !body.StartsWith("工具错误") && !body.StartsWith("未知工具"), Preview: Preview(body));
                }
                yield return new AgentEvent("clear_content");
                continue;
            }

            // 路径 1：原生 tools
            convo.Add(new ChatMessage("assistant", text) { ToolCalls = native });
            foreach (var c in native)
                yield return new AgentEvent("tool", Name: c.Name, Args: TryParseArgs(c.Arguments));

            var results = await ExecuteAllAsync(native, ct);
            for (var i = 0; i < native.Count; i++)
            {
                var body = AgentProtocol.TruncateResult(results[i]);
                convo.Add(ChatMessage.ToolResult(native[i], body));
                yield return new AgentEvent("tool_result", Name: native[i].Name,
                    Ok: !body.StartsWith("工具错误") && !body.StartsWith("未知工具"), Preview: Preview(body));
            }
            yield return new AgentEvent("clear_content");
        }

        if (!ct.IsCancellationRequested)
            yield return new AgentEvent("content",
                Text: "\n[提示] 本次查询轮数已达上限，回答可能不完整；请换个更具体的问法重试。");
    }

    /// <summary>同轮多个工具并行执行（各自独立开库连接，互不依赖），结果按调用顺序返回。</summary>
    private async Task<string[]> ExecuteAllAsync(IReadOnlyList<ToolCall> calls, CancellationToken ct)
    {
        var results = new string[calls.Count];
        await Task.WhenAll(calls.Select((c, i) => Task.Run(() =>
        {
            try
            {
                results[i] = _registry.Execute(c.Name, TryParseArgs(c.Arguments) ?? default);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "工具 {Tool} 执行失败", c.Name);
                results[i] = "工具错误: " + ex.Message;
            }
        }, ct)));
        return results;
    }

    private static JsonElement? TryParseArgs(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            return doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Preview(string s)
    {
        var one = s.Replace("\r", " ").Replace("\n", " ").Trim();
        return one.Length > 120 ? one[..120] + "…" : one;
    }

    private static string StripToolTags(string text)
    {
        var cleaned = System.Text.RegularExpressions.Regex.Replace(text, @"<tool>.*?</tool>", "",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        cleaned = System.Text.RegularExpressions.Regex.Replace(cleaned, @"<tool_call>.*?</tool_call>", "",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        return cleaned.Trim();
    }

    private sealed class ToolAccumulator
    {
        public string Id = "";
        public string Name = "";
        public readonly StringBuilder Args = new();

        public ToolCall ToToolCall()
        {
            var raw = Args.ToString().Trim();
            if (raw.Length == 0) raw = "{}";
            var id = string.IsNullOrEmpty(Id) ? "call_" + Guid.NewGuid().ToString("N")[..12] : Id;
            return new ToolCall { Id = id, Name = Name, Arguments = raw };
        }
    }
}
