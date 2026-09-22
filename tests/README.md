# 测试流程

一键跑全部五层（约 3-5 分钟）：

```bash
powershell -ExecutionPolicy Bypass -File tests\run_all.ps1
# 可选开关：-SkipFrontend / -SkipSmoke / -SkipE2E
```

| 层 | 内容 | 入口 |
|---|---|---|
| L1 构建 | `dotnet build` 全解决方案（含 Web）；`npm run build` 前端 | run_all.ps1 |
| L2 Core 单测 | 导入/同步（含回滚路径）/仓储/用户存储/AI/弹性重试，共 70 例 | `src/PokemonDex.Core.Tests` |
| L3 伤害计算单测 | 直接静态调 `BattleController.DamageCore`：克制/免疫/STAB/性格/道具/特性/天气/场地/灼伤/暴击/能力变化/多段/随机区间，40 例之一部分 | `src/PokemonDex.Web.Tests/DamageCalcTests` |
| L4 API 集成测试 | `WebApplicationFactory` 进程内起完整 API，断言 HTTP 契约与 JSON 形状（含详情页种族值非零回归） | `src/PokemonDex.Web.Tests/WebApiTests` |
| L5 真实进程冒烟 + UI E2E | `smoke_api.py` 自起真实后端打 14 项检查；`e2e_ui.js` chromium 走查前端 8 项 | `tests/` |

## 单层运行

```bash
# 仅 .NET 测试（L2-L4）
%LOCALAPPDATA%\dotnet\dotnet.exe test PokemonDex.sln -c Debug

# 仅 API 冒烟（自管模式：自动构建、起停后端）
python tests/smoke_api.py

# 仅 UI E2E（要求后端已在 5000 且 dist 已构建）
node tests/e2e_ui.js

# 仅对话流式输出回归（要求后端 5000 + 前端 vite dev 5173 都在跑，且 AI 助手已配置 Key；
# 未配置时自动 SKIP。会用真实浏览器发一条测试问题并还原聊天历史）
node tests/e2e_chat_stream.cjs
```

## 本机前提

- .NET 8 SDK 在 `%LOCALAPPDATA%\dotnet\dotnet.exe`（PATH 上的 dotnet 无 SDK，脚本已按此惯例处理）
- Node 24 + 根目录 `node_modules` 里的 playwright（chromium 已装在 `%LOCALAPPDATA%\ms-playwright`）
- Python 3.12+（仅标准库）
- 5000 端口空闲；如被占用，L5 会提示跳过或直接失败

## 测试夹具说明

- **.NET 测试**：`TestEnvironment`（Core）与 `WebTestEnvironment`（Web）在 `%TEMP%` 下生成临时数据根 + 临时 SQLite，与真实数据库完全隔离；Web.Tests 通过 `<Compile Include>` 复用 Core.Tests 的 `TestData.cs`，并在其上扩展为 9 只宝可梦 + 11 个招式（`WebFixture`，加入水/地面属性以满足克制/免疫用例）。
- **L5 冒烟/E2E**：`smoke_api.py` 用 Python 生成同构夹具数据根，后端进程的 `POKEMON_DATA_DIR`/`POKEMON_DB_PATH` 指向临时目录，**不碰真实数据库**。
- 集成测试从不调用 `/api/battle/refresh`、`/api/battle/home-rank`、`/api/battle/opgg-*`（这些端点会拉起 python/node 子进程或依赖 `tools/cache` 产物）。

## 设计约定

- `Program.cs` 带 `public partial class Program` 且 Testing 环境不绑定端口——`WebApplicationFactory` 的前提。
- `typechart.json` 读取兼容「CWD=项目目录」与「程序目录」两种布局（Battle/Coverage 两个控制器）。
- `BattleController.DamageCore` 是 public static，伤害期望值在测试注释中给出手工推算过程，改公式前先看注释。
