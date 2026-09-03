# PokemonDex — 原生 WPF 宝可梦图鉴

PokemonDex 是一款基于 **.NET 8 + WPF + SQLite** 的 Windows 原生桌面宝可梦图鉴应用。
数据源为 GitHub 开源数据集 [42arch/pokemon-dataset-zh](https://github.com/42arch/pokemon-dataset-zh)（MIT 协议），
覆盖 1025 只宝可梦的中/日/英名、属性、种族值、形态、进化链、世代图鉴描述、可学招式、官方图等完整资料。

> 技术选型：**Vue 3 + ASP.NET Core Web API**（本机自托管）、SQLite 本地存储、Ollama 本地大模型（可选）。
>
> Web 版通过 `http://localhost:5000` 提供 REST API + `http://localhost:5173` 前端页面，浏览器访问即可使用。

---

## 功能清单

- **快速查询**：按中文/日文/英文名或全国图鉴编号模糊搜索，支持 18 种属性多选、世代多选、仅看收藏、标签筛选。
- **列表排序**：DataGrid 列头点击排序——编号 / 名字 / 种族值总和 / 六维（HP·攻击·防御·特攻·特防·速度）/ 身高 / 体重 / 捕获率，支持升降序切换。
- **整理**：收藏（爱心）、自定义标签（多选编辑）、备注（失焦自动保存）。
- **详情页**：官方大图 + 闪光/形态切换；中/日/英名与属性徽章；分类、特性（含隐藏）、身高体重、颜色、捕获率、蛋组、性别比；种族值六维条形图与总和；属性相克表（18 属性倍率着色）；进化链横向排列；各世代图鉴描述切换；可学招式（升级/机器/蛋分组，可搜索排序）。
- **数据同步更新**：设置页「🔄 一键更新全部数据」一次完成：GitHub SHA 比对 → 整包下载 → 原子替换 →
  自动重导 → 重算派生数据（受击相克矩阵 1025×18 写入 `type_effectiveness` 表）→ 清空打击面缓存
  （打击面结果持久化在 `coverage_cache` 表，跨重启复用，数据更新后自动失效重算）；失败自动回滚，旧数据不受影响。
- **AI 助手（Agent 工具调用）**：支持本地 Ollama 与云端 StepFun（step-3.7-flash，OpenAI 兼容协议，
  在「设置 → AI 助手」填 API Key 即时切换，无需重启）；流式输出、模型选择、在线状态灯。
  内置 9 个 agent 工具——
  全库筛选排名（`search_pokemon`）、全量资料（`get_pokemon`）、招式/特性查询、伤害计算（`calc_damage`，支持天气/场地/道具/特性/性格/能力变化）、
  打击面分析（`calc_coverage`，对全图鉴 1025 只逐一致敌计算）、速度线排名（`speed_tiers`）、属性相性（`type_effect`）；
  支持一轮多个工具并发调用，对模型输出做 JSON 容错解析（扁平参数/缺失括号自动修复）。
  工具实现可按 [docs/AI_EXTENSION.md](docs/AI_EXTENSION.md) 扩展。

---

## 快速开始（Web 版）

```bash
# 0. 一键启动（后端 5000 + 前端 5173，各开一个独立窗口；脚本内写死了本机绝对路径）
start-services.bat

# 1. 或手动启动后端 API（端口 5000，首次自动导入数据）
cd src/PokemonDex.Web && dotnet run

# 2. 启动前端（另一个终端，端口 5173）
cd web-frontend && npm install && npm run dev

# 3. 浏览器打开
open http://localhost:5173
```

## 项目结构

- `src/PokemonDex.Core` — 数据层（SQLite/导入/同步/Ollama，Web 与 WPF 共用）
- `src/PokemonDex.Web` — ASP.NET Core Web API
- `web-frontend` — Vue 3 + Vite 前端
- `src/PokemonDex.App` — 旧 WPF 原生版（已弃用，保留参考）
- `src/PokemonDex.Core.Tests` — 单元测试 70 个
- `src/PokemonDex.Web.Tests` — API 集成测试（WebApplicationFactory 进程内：伤害计算/打击面/agent 工具与流式/Web API 与设置接口契约）

## 交付物

- `publish/win-x64/` — 自包含 win-x64 发布目录，含 `PokemonDex.exe` 与完整 `data/`
- `publish/PokemonDex-win-x64.zip` — 约 450MB，解压即用

## 验证结果

- [x] Core 单元测试 **70/70 通过**
- [x] WPF 桌面端真机启动成功（响应正常，内存 180MB）
- [x] 自动导入 1025 只宝可梦（DB 约 28MB）
- [x] 列表虚拟化，显示 "共 1025 只宝可梦"
- [x] win-x64 自包含发布包已重新生成

## 已修复的问题

- 侧边栏菜单点击导航（新增 Button + Command）
- ViewModel → View 的 DataTemplate 映射（页面不再显示类型名）
- 首次启动自动导入数据
- 图片路径解析（images/official、images/home 多目录查找）
- 列表虚拟化（内存从 1.1GB 降至 180MB）
- PageSize 默认只显示 50 条（改为 2000，覆盖全部 1025）
- 排序 key 无效（national_no → no）
- 收藏持久化（写入 SQLite）
- 设置页重新导入真实数据
- Chat 必须选择模型才可发送
- 重复窗口创建（移除 StartupUri）
- Types 属性徽章显示修复
- StringFormat 冒号转义
- ImageResolver 数据缺失不再崩溃
- JSON 导入各类类型兼容（重复 ID/字符串布尔/数组字段）

---

## Ollama 配置（可选）

AI 助手默认连接本机 Ollama：

1. 安装 [Ollama](https://ollama.com/) 并启动服务：`ollama serve`。
2. 拉取一个中文模型（约 2 GB）：`ollama pull qwen2.5:3b`（或任意其他模型）。
3. 在应用「AI 助手」面板中选择模型（模型列表来自 `GET /api/tags`，选择会持久化到应用设置 `ai_model`）。

- 默认 `base_url`：`http://127.0.0.1:11434`。
- **优雅降级**：Ollama 未启动/不可达时，AI 面板显示引导文案（启动 `ollama serve` / `ollama pull`），
  聊天会返回「Ollama 未连接」占位回复，应用其余功能不受影响。

---

## 数据更新机制

- **检查更新**：应用调用 GitHub API `GET /repos/42arch/pokemon-dataset-zh/commits?path=data&per_page=1` 取得远端最新提交 SHA，
  与本地产物哈希 `app_settings.source_sha` 比对，不一致即提示有更新。
- **下载应用**：流式下载仓库 tar.gz（带进度）→ 解包定位 `data/` → 校验（`national.json` 存在、精灵数 > 500）→
  原子替换（旧数据备份为 `data.bak`，成功后删除）→ 自动重导 → 写入 `source_sha` / `last_updated_at`。
- **失败回滚**：下载/解包/校验/重导任一环节失败，自动还原旧数据，不影响现有使用。
- **限流说明**：GitHub API 未认证存在速率限制（约 60 次/小时），应用将 429/网络错误吞掉并给出原因，不抛异常崩溃。
- 首次启动无数据时会引导下载/导入；导入过程在后台线程执行并显示进度。

---

## 开发构建

前置：Windows 侧 .NET 8 SDK（本仓库脚本使用 `%LOCALAPPDATA%\dotnet\dotnet.exe`）。

```bash
# 还原 + 构建整个解决方案
dotnet build PokemonDex.sln -c Debug

# 运行单元测试（Core 数据层/查询/存储/同步/AI，无网）
dotnet test src/PokemonDex.Core.Tests/PokemonDex.Core.Tests.csproj -c Debug

# 一键跑全部测试流程（构建 → 单测 → 伤害计算 → API 集成 → 冒烟/E2E），见 tests/README.md
powershell -ExecutionPolicy Bypass -File tests\run_all.ps1

# 发布 win-x64 自包含包 + 打包 zip（tools/publish.ps1）
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
```

开发期数据目录：默认读取 `AppContext.BaseDirectory/data`；开发时可用环境变量覆盖：

```bash
# Windows（PowerShell）
$env:POKEMON_DATA_DIR = "D:\AgentPrograms\PokemonData\pokemon-dataset-zh-main\pokemon-dataset-zh-main\data"
# 数据库默认在 %LOCALAPPDATA%\PokemonDex\pokedex.db，可用 POKEMON_DB_PATH 覆盖
```

---

## 目录结构

```
PokemonDex/
├── PokemonDex.sln              # 解决方案
├── src/
│   ├── PokemonDex.Core/        # 核心库：模型/数据导入/查询仓储/用户存储/GitHub 同步/Ollama Provider
│   ├── PokemonDex.Core.Tests/  # xUnit 单元测试（无网）
│   └── PokemonDex.App/         # WPF 桌面应用（界面/MVVM/DI）
├── docs/
│   └── AI_EXTENSION.md         # AI 扩展指南（换模型/自然语言查询路线）
├── tools/
│   └── publish.ps1             # win-x64 发布打包脚本
├── pokemon-dataset-zh-main/    # 本地数据源（data/ 含 1025 个宝可梦 JSON 与图片）
├── screenshots/                # 桌面实跑截图（联调验证产物）
└── dist/win-x64/               # 发布产物（脚本生成）
```

---

## 数据与许可

- 宝可梦数据与图片来自 [42arch/pokemon-dataset-zh](https://github.com/42arch/pokemon-dataset-zh)（MIT），
  应用内以 `data/` 目录内置并支持一键同步更新。
- 本项目代码结构基于该数据集重构，仅供学习研究使用。
