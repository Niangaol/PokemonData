# 测试手册

测试分为五层：构建、Core 单测、战斗规则/API 集成、真实进程冒烟、浏览器 E2E。默认窗口为 `127.0.0.1:5000`，所有后端只绑定回环地址。

## 一键运行

```powershell
powershell -ExecutionPolicy Bypass -File tests\run_all.ps1

# 可选开关
-SkipFrontend
-SkipSmoke
-SkipE2E
```

流水线依次执行：`dotnet build` → Core.Tests → Web.Tests → `npm run build` → 夹具后端 → `smoke_api.py` → `e2e_ui.js`。

## 分层

| 层 | 内容 | 入口 |
| --- | --- | --- |
| L1 构建 | .NET 解决方案与 Vue 生产构建 | `run_all.ps1` |
| L2 Core 单测 | 导入/回滚、仓储、用户存储、同步、AI、形态解析、学习集归一化、资料目录 | `src/PokemonDex.Core.Tests` |
| L3 战斗规则 | 共享 `DamageEngine`：灼伤/毅力、猛火门槛、有色眼镜、达人带、多段、突击背心、沙暴、未知选项警告 | `src/PokemonDex.Web.Tests/CombatEngineTests` |
| L4 API 集成 | `WebApplicationFactory` 进程内 API：伤害基线、打击面规则、资料目录降级、契约形状 | `src/PokemonDex.Web.Tests` |
| L5 真实进程 | Python 冒烟 + Playwright 浏览器验收 | `smoke_api.py`、`e2e_ui.js`、`e2e_calculators.js` |

## 单层命令

```bash
# .NET 全部测试
%LOCALAPPDATA%\dotnet\dotnet.exe test PokemonDex.sln -c Debug

# 只跑纯规则测试（不依赖临时数据夹具）
%LOCALAPPDATA%\dotnet\dotnet.exe test src\PokemonDex.Web.Tests\PokemonDex.Web.Tests.csproj ^
  --filter "FullyQualifiedName~CombatEngineTests|FullyQualifiedName~ChampionsNamingTests"

# API 冒烟：自动构建夹具后端、启动、检查、停止
python tests/smoke_api.py

# 夹具 UI 冒烟（要求后端 5000 与已构建前端）
node tests/e2e_ui.js

# 完整数据集 UI 验收（要求后端使用完整 POKEMON_DATA_DIR）
node tests/e2e_calculators.js

# 对话流式回归（需要后端 5000 + Vite 5173 + 已配置 AI Key；未配置自动 SKIP）
node tests/e2e_chat_stream.cjs
```

`e2e_calculators.js` 会检测 5173：已在运行则复用，否则自动启动并在结束后停止。`e2e_ui.js` 会直接启动 preview，运行前请确保 5173 空闲。

## 夹具

- **Core / Web 单测**：`TestEnvironment` 在 `%TEMP%` 下生成临时数据根与临时 SQLite；Web 测试复用 `TestData.cs`，并扩展为 9 只宝可梦、11 个招式和 1 个 Mega 形态（`WebFixture`）。
- **L5 冒烟**：`smoke_api.py` 用 Python 生成同构夹具数据根，设置 `POKEMON_DATA_DIR` / `POKEMON_DB_PATH`，不会触碰真实数据库。
- **完整数据集 E2E**：`e2e_calculators.js` 不做数据隔离，要求 5000 后端指向完整数据集；会验证 >24 个招式、资料详情、形态名称/属性、移动端布局等真实数据特征。
- `RuntimePaths` 在测试数据根位于仓库外时不会误读真实 `tools/cache`。

## 当前覆盖重点

- 伤害基线：小火龙撞击皮卡丘为 `19..23`。
- 形态：Mega/地区/超极巨化/Cosmetic 种族值与可用性；`Meganium` 不得被误判为 Mega。
- 资料：920 个编号招式、311 个特性、1425 个道具与原始数据字段一致；缺失详情时返回基础数据与提示。
- 计算器：SP 超预算、等级越界返回 400；打击面目标数量来自冠军 roster；切换宝可梦清空旧结果。
- UI：桌面 1440 与移动 390 无横向溢出；无未捕获 JS 异常和 API 5xx。

## 环境要求

- .NET 8 SDK；开发机约定为 `%LOCALAPPDATA%\dotnet\dotnet.exe`。
- Node.js 20+；根目录 `node_modules` 中安装 Playwright。
- Python 3.12+（仅标准库）。
- 5000 和 5173 端口可用；后端、preview 与测试统一使用 `127.0.0.1`，避免 IPv6 localhost 差异。
- UI E2E 优先使用 Playwright Chromium；缺失时自动回落到本机 Edge / Chrome。

## 常见问题

- **5000 已被占用**：先停止旧的 PokemonDex.Web 进程，再运行冒烟或 `run_all.ps1`。
- **5173 状态异常**：关闭残留的 Vite preview 进程；E2E 会自行启动和停止 preview。
- **Windows 受限沙箱**：testhost 或 Python 可能无法在临时目录创建夹具，表现为 `UnauthorizedAccessException`。这种情况下 `.NET` 夹具测试和 `smoke_api.py` 不可执行，可先用纯规则测试、真实后端 API 检查和 `e2e_calculators.js` 覆盖；不要把“未执行”写成“通过”。
- **浏览器缺失**：`npx playwright install chromium`，或安装 Edge/Chrome 让 E2E 自动回落。

## 设计约定

- `Program.cs` 带 `public partial class Program`，Testing 环境不绑定端口，供 `WebApplicationFactory` 使用。
- `RuntimePaths` 统一解析 `typechart.json`、仓库 `tools/cache` 和发布目录 `cache/`。
- `DamageEngine` 是唯一伤害入口；新增规则时同时补规则测试和 API 基线测试。
- 测试失败先读完整错误和堆栈；不要用放宽断言来掩盖真实回归。
