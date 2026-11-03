# AI 扩展指南

PokemonDex 的 AI 助手是“工具调用型 Agent”，不是把数据塞进提示词的聊天机器人。模型负责选择工具、读取工具结果并组织回答；所有数值、资料和计算结果来自本机数据库、原始数据集或共享战斗引擎。

## 分层

```
用户 ⇄ ChatController（HTTP / SSE）
        ⇄ AgentRunner（对话循环，最多 6 轮）
            ⇄ AgentToolRegistry（工具声明 + 实现映射）
                ⇄ PokemonToolset（查库、资料目录、伤害、打击面、速度、排行）
            ⇄ IAssistantProvider（OpenAI 兼容云端）
```

工具调用优先使用原生 function calling（OpenAI `tools` / `tool_calls`）。服务端不支持 tools 或模型不遵守协议时，降级为文本协议：模型在正文中写 `<tool>{"name":"...","args":{...}}</tool>`，服务端解析、执行并回灌结果。两条路径共用同一份工具声明。

## 内置工具

| 工具 | 用途 | 数据来源 |
| --- | --- | --- |
| `search_pokemon` | 按名称/编号搜索宝可梦 | SQLite 图鉴 |
| `get_pokemon` | 取属性、六维、特性、进化、学习集摘要 | SQLite + 原始数据 |
| `search_move` | 搜索招式名称并返回基础参数与效果摘要 | ReferenceCatalog + SQLite |
| `get_move` | 完整招式资料：追加效果、机制、版本变化、判定、范围、PP 上限、持有人数 | ReferenceCatalog |
| `search_ability` | 搜索特性并返回描述、机制与持有者数量 | ReferenceCatalog + SQLite |
| `calc_damage` | 单次伤害区间与击倒结论 | DamageEngine |
| `calc_coverage` | 打击面/两回合模拟摘要 | DamageEngine + DuelSimulator |
| `speed_tiers` | 某只宝可梦的冠军速度线 | clab 快照 + 本地名称解析 |
| `type_effect` | 属性相性倍率 | `typechart.json` |
| `get_usage` | 单只宝可梦的使用率、配置、招式、道具、特性 | 社区快照 |
| `get_ranking` | 双打使用率榜 | championslab → op.gg |

工具返回**纯文本**，由模型阅读。资料缺失时返回基础数据和明确提示，不伪造完整机制。

## 1. IAssistantProvider 契约

```csharp
public interface IAssistantProvider
{
    Task<bool> IsAvailableAsync(CancellationToken ct = default);
    Task<IReadOnlyList<OllamaModel>> GetModelsAsync(CancellationToken ct = default);

    IAsyncEnumerable<ChatChunk> ChatStreamAsync(
        IReadOnlyList<ChatMessage> messages,
        string? model = null,
        IReadOnlyList<ToolDefinition>? tools = null,
        CancellationToken ct = default);

    Task<AssistantReply> ChatAsync(
        IReadOnlyList<ChatMessage> messages,
        string? model = null,
        IReadOnlyList<ToolDefinition>? tools = null,
        CancellationToken ct = default);
}
```

核心模型：

| 类型 | 说明 |
| --- | --- |
| `ToolDefinition` | `Name` / 中文 `Description` / `ParametersJson` / `ParamsHint` |
| `ToolCall` | `Id` / `Name` / `Arguments`（JSON 字符串） |
| `ChatMessage` | 角色、正文、思考、工具调用与 `tool_call_id` |
| `ChatChunk` | 正文、思考、结束标记与工具参数分片 |
| `AssistantReply` | 正文、模型、成功标记、错误 |

实现约定：离线时不抛异常。不可达返回 `IsAvailableAsync=false`，模型列表为空，`ChatAsync` 返回 `Success=false` 和可读错误。

## 2. 云端 Provider

默认配置为 StepFun OpenAI 兼容接口（模型 `step-3.7-flash`），支持任何兼容服务：

- 模型列表：`GET {base}/models`，失败时回退到配置的模型名。
- 流式对话：`POST {base}/chat/completions`，SSE `data: {...}` / `data: [DONE]`。
- 正文取 `delta.content`，思考取 `delta.reasoning_content` 或 `delta.reasoning`。
- 工具调用取 `delta.tool_calls[]`，按 `index` 拼装参数。
- 消息映射：`role=tool` 有 id 时走标准 tool 消息；无 id 时降级为带 `[工具结果]` 前缀的 user 消息。
- 自动重试：服务端不认 `tools` 时去掉 tools 重试；模型不存在时回落默认模型重试一次。

## 3. 新增工具

### 第一步：实现

在 `src/PokemonDex.Web/Agents/PokemonToolset.cs` 增加 `internal string ToolXxx(JsonElement args)`：

```csharp
internal string ToolMyThing(JsonElement args)
{
    var q = S(args, "q") ?? "";
    using var conn = Open();
    // 查询或调用共享服务
    return "可读文本结果";
}
```

注意：

- 参数用现成的 `S` / `I` / `B` 助手读取。
- 查不到返回“未找到……”，不要抛异常。异常会被注册表兜成“工具错误”回给模型。
- 需要完整招式/特性资料时，优先复用 `_reference`（`ReferenceCatalog`），不要重新解析原始文件。
- 需要伤害或打击面时调用 `DamageEngine` / `DuelSimulator`，不要复制公式。

### 第二步：注册

在 `src/PokemonDex.Web/Agents/AgentToolRegistry.cs` 补两处：

```csharp
// 实现映射
["my_thing"] = tools.ToolMyThing,

// 工具声明
new()
{
    Name = "my_thing",
    Description = "说明什么时候调用它，而不只是说明它是什么。",
    ParamsHint = "{\"q\":\"关键词\"}",
    ParametersJson = """
    {"type":"object","properties":{"q":{"type":"string","description":"关键词"}},"required":["q"]}
    """
},
```

### 第三步：前端标签（可选）

在 `web-frontend/src/views/ChatView.vue` 的 `TOOL_LABELS` 增加 `my_thing: '我的查询'`。缺失时显示工具名，不影响功能。

系统提示中的工具目录由 `AgentToolRegistry.BuildFallbackCatalog()` 自动生成，不需要手写维护。

## 4. DI 与替换

```csharp
services.AddPokemonDexCore(dataRoot: envDataRoot, connectionString: dbConn);
```

默认注册 `IAssistantProvider → ConfiguredAssistantProvider`，每次调用读取 `app_settings` 中的 Key、模型与地址；更换配置无需重启。未配置 Key 时使用 `NullAssistantProvider`，聊天页仍可打开，只是不产生模型回答。

要更换模型服务，实现 `IAssistantProvider` 并替换注册即可，Agent、工具和 UI 不需要改动。

## 5. 调试

- `GET /api/chat/tools` 查看当前注册的工具。
- `GET /api/chat/status` 查看 Key、模型、可用状态。
- `POST /api/chat/stream` 使用 SSE 调试完整工具循环。
- 工具执行异常会写入日志并回灌为“工具错误: …”，不会中断整个会话。
- 每个 Agent 轮次最多 6 轮工具调用；超过后返回当前结果，避免无限循环。

## 6. 设计边界

- 不把完整数据集直接塞进上下文；工具按需读取，控制 token 和延迟。
- 不模拟命中随机、换人、守住、掩护、Tera/Z/极巨化主动效果；相关工具会返回限制说明。
- 不把 AI 当作数据源。回答中的数值必须能追溯到工具结果。
- 资料库与 AI 使用同一套 `ReferenceCatalog`，避免两处资料口径漂移。

## 7. 历史方案：自然语言 → SQL（未采用）

早期曾考虑 `INaturalLanguageQueryService`，把自然语言翻译成 `PokedexQuery`。最终选择 Agent 工具调用，因为：

- 结构化查询字段无法表达“它打谁能秒”这类组合问题；
- 工具可组合、可扩展，每个结果都是自解释文本，模型容错更好；
- 新数据能力只需增加工具，不需要扩充一个通用查询 DSL。
