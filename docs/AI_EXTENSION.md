# AI 扩展指南（IAssistantProvider 扩展点）

PokemonDex 的 AI 能力通过 `PokemonDex.Core.Ai.IAssistantProvider` 抽象，UI 层只依赖该接口，
因此可以**不修改界面代码**地替换底层实现（Ollama → OpenAI / Semantic Kernel / 本地模型等）。

---

## 1. IAssistantProvider 契约

```csharp
namespace PokemonDex.Core.Ai;

public interface IAssistantProvider
{
    // 是否可用（Ollama 可达）。不可达返回 false，不抛异常。
    Task<bool> IsAvailableAsync(CancellationToken ct = default);

    // 获取可用模型列表（不可达返回空列表）。
    Task<IReadOnlyList<OllamaModel>> GetModelsAsync(CancellationToken ct = default);

    // 流式聊天：逐 chunk 产出内容，UI 用于打字机效果。
    IAsyncEnumerable<ChatChunk> ChatStreamAsync(
        IReadOnlyList<ChatMessage> messages, string? model = null, CancellationToken ct = default);

    // 非流式聊天：一次性返回完整回复。
    Task<AssistantReply> ChatAsync(
        IReadOnlyList<ChatMessage> messages, string? model = null, CancellationToken ct = default);
}
```

配套模型（`PokemonDex.Core.Models`）：

| 类型 | 说明 |
| --- | --- |
| `ChatMessage` | `Role`（`user`/`assistant`/`system`）+ `Content` |
| `ChatChunk` | 流式片段：`Content`（增量文本）+ `Done`（是否结束） |
| `AssistantReply` | `Content` / `Model` / `Success` / `Error` |
| `OllamaModel` | `Name` / `Size` / `ModifiedAt` |

**职责约定**：任何实现都应当「离线不崩溃」——网络不可达时 `IsAvailableAsync=false`、
`GetModelsAsync` 返回空列表、`ChatAsync` 返回 `Success=false` + `Error` 说明，而不是抛异常。

---

## 2. OllamaAssistantProvider 实现要点

当前默认实现 `OllamaAssistantProvider` 走 Ollama 原生 HTTP 协议：

- **base_url**：默认 `http://127.0.0.1:11434`（构造时可注入覆盖）。
- **模型列表**：`GET /api/tags` → 解析 `{"models":[{"name":"qwen2.5:3b","size":...,"modified_at":"..."}]}`。
- **流式聊天**：`POST /api/chat`，body：

  ```json
  {
    "model": "qwen2.5:3b",
    "messages": [{"role": "user", "content": "妙蛙种子的属性是什么？"}],
    "stream": true
  }
  ```

  响应为 **NDJSON 行协议**，每行一个 JSON：

  ```json
  {"model":"qwen2.5:3b","message":{"role":"assistant","content":"妙蛙种子是"},"done":false}
  {"model":"qwen2.5:3b","message":{"role":"assistant","content":"草+毒属性。"},"done":true}
  ```

  实现逐行解析 `message.content` 增量 yield，`done:true` 标记结束。
- **模型选择持久化**：UI 选择的模型写入应用设置 `app_settings.ai_model`，
  提供者通过 `Func<string?>` 模型提供器读取，未设置时用空串让 Ollama 使用默认模型。

> 流式解析容错：单行 JSON 解析失败应跳过该行继续，不中断整个流。

---

## 3. DI 注册与替换路径

Core 提供 `AddPokemonDexCore` 扩展（`Microsoft.Extensions.DependencyInjection`）：

```csharp
services.AddPokemonDexCore(
    dataRoot: envDataRoot,               // 可选，缺省按 POKEMON_DATA_DIR / 程序目录 data 解析
    connectionString: dbConn,            // 可选，缺省按 POKEMON_DB_PATH / %LOCALAPPDATA% 解析
    ollamaBaseUrl: "http://127.0.0.1:11434"); // 可选
```

默认注册：`IAssistantProvider → RoutingAssistantProvider`——按 `app_settings.ai_provider` 路由：
`ollama`（默认，本地）或 `stepfun`（云端 OpenAI 兼容，读 `ai_api_key` / `ai_base_url` / `ai_model`），切换无需重启。
OpenAI 兼容实现已内置（`OpenAiCompatibleProvider`），无需再手写。

### 换成 OpenAI（OpenAI SDK / HTTP）

> 内置的 `OpenAiCompatibleProvider` 是通用 OpenAI 兼容客户端：把 `ai_base_url`
> 指向任意 OpenAI 规范端点即可直接用；本节仅供需要完全自定义时参考。

```csharp
// 自定义实现 IAssistantProvider
public sealed class OpenAiAssistantProvider : IAssistantProvider { /* ... */ }

// 替换注册
services.AddSingleton<IAssistantProvider>(sp => new OpenAiAssistantProvider(
    apiKey: sp.GetRequiredService<IConfiguration>()["OpenAI:ApiKey"],
    http: sp.GetRequiredService<IHttpClientFactory>().CreateClient()));
```

### 换成 Semantic Kernel

在 `OpenAiAssistantProvider` 内部组合 `Kernel`/`ChatCompletionService`，
对外仍实现同一接口，UI 零改动。baseUrl、模型名、密钥建议全部走 `app_settings` / 配置，
不要在 UI 层写死。

---

## 4. 预留：自然语言 → SQL 查询（MVP 未启用）

> 状态更新：该方向已通过 **agent 工具调用** 落地——`ChatController` 内置 9 个工具
> （`search_pokemon` / `get_pokemon` / `search_move` / `get_move` / `search_ability` /
> `calc_damage` / `calc_coverage` / `speed_tiers` / `type_effect`），解析模型输出中的
> `<tool>` 标签执行并回填结果，未采用本节的 `INaturalLanguageQueryService` 草案。
> 本节保留作设计参考。

目标：用户输入「火系且速度 > 100 的宝可梦」这类自然语言，应用把它转成结构化筛选并执行。

### 4.1 契约草案

```csharp
namespace PokemonDex.Core.Ai;

// 自然语言查询意图（模型返回的 JSON 反序列化目标）
public class NaturalLanguageQuery
{
    public string? Text { get; set; }          // 搜索词（名称/编号）
    public string[] Types { get; set; }        // 属性筛选
    public int[] Gens { get; set; }            // 世代筛选
    public int? MinSpeed { get; set; }         // 可扩展更多数值条件
    // ...
}

public interface INaturalLanguageQueryService
{
    // 把自然语言 → 结构化意图 → 转成 PokedexQuery
    Task<PokedexQuery?> TranslateAsync(string userText, CancellationToken ct = default);
}
```

### 4.2 实现路线（Ollama tools / function calling）

1. 在 `POST /api/chat` 的请求中加入 `tools`（function calling）声明，定义
   `translate_query(query: object)` 工具，schema 描述 `NaturalLanguageQuery` 的字段。
2. 提示模型：只调用工具、返回合法 JSON、不编造数据；字段缺失用 null/空数组。
3. 应用收到 `tool_calls` 后反序列化参数 → 校验 → 映射为 `PokedexQuery`（复用 `PokedexRepository.Query` 的参数化 SQL，天然防注入）。
4. 执行查询并把结果作为上下文回填给模型，生成自然语言摘要回复。

### 4.3 扩展步骤清单（按序推进）

- [ ] `INaturalLanguageQueryService` 接口落库（Core.Ai 命名空间）
- [ ] Ollama tools 协议封装（请求/响应中 tool_calls 的序列化与解析）
- [ ] 参数校验 + `PokedexQuery` 映射 + 单元测试（fake HttpClient 覆盖 tool_calls 场景）
- [ ] UI：AI 抽屉增加「自然语言筛选」入口，结果回填主列表
- [ ] 兜底：模型未返回合法工具调用时，明确告知用户重试

---

## 5. 后续扩展方向

### 5.1 `/api/embed` 语义搜索

Ollama 提供 `POST /api/embed`（或 `POST /api/embeddings`）生成文本向量。
可将宝可梦描述/名字预计算向量存入本地（建议表 `embeddings`），查询时对用户输入做向量相似度检索，
实现「描述像 XX 的宝可梦」这类模糊语义搜索。MVP 不启用。

### 5.2 对话持久化（已实现）

聊天记录已持久化到 SQLite（建表见 `PokemonDex.Core.Data.AppDbContext`），实际表结构与草案略有出入——
以思考流字段 `thinking` 取代了 `model` 列：

```sql
CREATE TABLE IF NOT EXISTS chat_messages (
    id         INTEGER PRIMARY KEY AUTOINCREMENT,
    role       TEXT NOT NULL,           -- user | assistant | system
    content    TEXT NOT NULL,
    thinking   TEXT,
    created_at TEXT NOT NULL
);
```

由应用层（`PokemonDex.Web.Controllers.ChatController`）负责读写：进入聊天页加载历史、
发送后替换保存全部记录；提供者保持无状态，重启应用后可恢复历史会话。
