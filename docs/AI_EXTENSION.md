# AI 扩展指南（Agent 工具框架）

PokemonDex 的 AI 能力分三层，各自独立、可单独替换：

```
用户 ⇄ ChatController（HTTP / SSE）
        ⇄ AgentRunner（对话循环：收集工具调用 → 执行 → 回灌 → 再对话）
            ⇄ AgentToolRegistry（工具声明：名称 / 中文说明 / JSON Schema + 实现映射）
                ⇄ PokemonToolset（工具实现：查库 / 算伤害 / 打击面）
            ⇄ IAssistantProvider（模型接入：OpenAI 兼容云端）
```

**工具调用优先走原生 function calling**（OpenAI `tools` / `tool_calls` 协议）；
服务端不支持 tools、或模型不遵守工具协议时，自动降级为文本协议
（模型在正文里写 `<tool>{"name":...,"args":{...}}</tool>`），两条路径共用同一份工具声明。

---

## 1. IAssistantProvider 契约

```csharp
namespace PokemonDex.Core.Ai;

public interface IAssistantProvider
{
    Task<bool> IsAvailableAsync(CancellationToken ct = default);
    Task<IReadOnlyList<OllamaModel>> GetModelsAsync(CancellationToken ct = default);

    // tools 非空时走原生 function calling，分片经 ChatChunk 的 ToolCall* 字段回传
    IAsyncEnumerable<ChatChunk> ChatStreamAsync(
        IReadOnlyList<ChatMessage> messages, string? model = null,
        IReadOnlyList<ToolDefinition>? tools = null, CancellationToken ct = default);

    Task<AssistantReply> ChatAsync(
        IReadOnlyList<ChatMessage> messages, string? model = null,
        IReadOnlyList<ToolDefinition>? tools = null, CancellationToken ct = default);
}
```

配套模型（`PokemonDex.Core.Models`）：

| 类型 | 说明 |
| --- | --- |
| `ToolDefinition` | 工具声明：`Name` / `Description`（中文，写给模型看）/ `ParametersJson`（JSON Schema）/ `ParamsHint`（文本兜底目录的参数速记） |
| `ToolCall` | 一次工具调用：`Id` / `Name` / `Arguments`（JSON 字符串） |
| `ChatMessage` | `Role`（`user`/`assistant`/`system`/`tool`）+ `Content` + `Thinking` + `ToolCalls`（assistant）+ `ToolCallId`/`Name`（tool） |
| `ChatChunk` | 流式片段：`Content` / `Thinking` / `Done`，以及工具分片 `ToolCallIndex` / `ToolCallId` / `ToolCallName` / `ToolCallArgumentsDelta` |
| `AssistantReply` | `Content` / `Model` / `Success` / `Error` |

**职责约定**：任何实现都应「离线不崩溃」——不可达时 `IsAvailableAsync=false`、
`GetModelsAsync` 返回空列表、`ChatAsync` 返回 `Success=false` + `Error`，而不是抛异常。

---

## 2. OpenAiCompatibleProvider 实现要点

云端 OpenAI 兼容实现（默认 `https://api.stepfun.com/step_plan/v1`，模型 `step-3.7-flash`）：

- **模型列表**：`GET {base}/models` → `{"data":[{"id":"..."}]}`；失败时回退到配置的模型名。
- **流式聊天**：`POST {base}/chat/completions`，SSE（`data: {...}` / `data: [DONE]`）。
  - 正文取 `choices[0].delta.content`；
  - 思考取 `delta.reasoning_content`（部分实现叫 `reasoning`），单独走 `Thinking`，前端折叠展示；
  - 工具调用取 `delta.tool_calls[]`，逐片 yield `ToolCallArgumentsDelta`，由 AgentRunner 按 `index` 拼装。
- **消息映射**（`ToWireMessages`）：
  - `role=tool` 且有 `tool_call_id` → 标准 tool 消息；
  - `role=tool` 无 id → 降级为 `user` 消息并加 `[工具结果]` 前缀（文本协议兜底路径）；
  - `assistant` 带 `ToolCalls` → 回传 `tool_calls`，模型才能对上 `tool_call_id`。
- **两次自动重试**：① 服务端不认 `tools` → 去掉 tools 重试（触发文本协议）；② 请求的模型不存在 → 回落默认模型重试一次。

---

## 3. 新增一个工具（三步）

**第 1 步**：在 `PokemonDex.Web/Agents/PokemonToolset.cs` 里加实现（返回**文本**，给模型读）：

```csharp
internal string ToolMyThing(JsonElement args)
{
    var q = S(args, "q") ?? "";
    using var conn = Open();
    // ... 查询 ...
    return "结果文本";
}
```

约定：参数用现成的 `S/I/B` 小助手取；查不到就返回「未找到…」这类可读文本，
**不要抛异常**（异常会被 `AgentToolRegistry.Execute` 兜成「工具错误: …」回给模型）。

**第 2 步**：在 `PokemonDex.Web/Agents/AgentToolRegistry.cs` 注册两处：

```csharp
// (a) 构造函数里的实现映射
["my_thing"] = tools.ToolMyThing,

// (b) Definitions 列表里的声明（Description 要说清「什么时候用」，不是「是什么」）
new()
{
    Name = "my_thing",
    Description = "一句话说明用途，以及模型应该在什么场景调用它。",
    ParamsHint = "{\"q\":\"关键词\"}",
    ParametersJson = """
    {"type":"object","properties":{"q":{"type":"string","description":"关键词"}},"required":["q"]}
    """
},
```

**第 3 步**：前端如需中文标签，在 `web-frontend/src/views/ChatView.vue` 的
`TOOL_LABELS` 里补一行 `my_thing: '我的查询'`（缺失时直接显示工具名，不影响功能）。

> 系统提示里的「可用工具」目录由 `AgentToolRegistry.BuildFallbackCatalog()` 自动生成，
> 不需要手写维护——这是本次重做要解决的核心问题（旧实现里工具目录是控制器里一段手写字符串，
> 与实际实现容易漂移）。

---

## 4. DI 注册与替换

```csharp
services.AddPokemonDexCore(dataRoot: envDataRoot, connectionString: dbConn);
```

默认注册：`IAssistantProvider → ConfiguredAssistantProvider`——每次调用实时读
`app_settings` 的 `ai_api_key` / `ai_model` / `ai_base_url`，配置变化即重建客户端，
**换 Key / 换模型无需重启服务**；未配置 Key 时回落到 `NullAssistantProvider`（返回提示文案，不抛异常）。

要换成别的模型服务：实现 `IAssistantProvider` 并替换注册即可，Agent 层与 UI 层零改动。

---

## 5. 历史说明：自然语言 → SQL（未采用）

早期设想的 `INaturalLanguageQueryService`（把自然语言翻成结构化 `PokedexQuery`）没有落地，
最终选择 **agent 工具调用** 方案：模型自己决定调哪个工具、传什么参数，工具直接查库返回文本。
下面的内容仅作设计参考保留。

### 5.1 契约草案

```csharp
public class NaturalLanguageQuery
{
    public string? Text { get; set; }          // 搜索词（名称/编号）
    public string[] Types { get; set; }        // 属性筛选
    public int[] Gens { get; set; }            // 世代筛选
    public int? MinSpeed { get; set; }
}

public interface INaturalLanguageQueryService
{
    Task<PokedexQuery?> TranslateAsync(string userText, CancellationToken ct = default);
}
```

### 5.2 为什么没采用

- 结构化意图的表达力受 `PokedexQuery` 字段限制，「它打谁能秒」这类问题无法表达；
- 工具调用天然可组合、可扩展，且每个工具的结果都是自解释文本，模型容错更好。
