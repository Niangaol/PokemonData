# PokemonDex · 冠军分析台

面向 Pokémon Champions 双打环境的本地分析工具。Vue 3 前端 + ASP.NET Core 8 API + SQLite，覆盖图鉴、完整资料库、伤害计算、打击面、速度线、双打排行榜与 AI 助手。

所有图鉴、招式、特性、道具和对战数据都从本机数据集与数据库读取；AI 只负责选择工具、组织查询和表达结果，不靠模型记忆回答数值问题。

## 功能

- **图鉴**：1025 只全量数据，按 Champions 名单筛出约 208 只可用物种。卡片直接显示六维、世代、分类、身高体重与捕获率，支持搜索、属性多选、排序、收藏和卡片/列表双视图。
- **资料库**：招式 / 特性 / 道具三个页签。招式展示追加效果、详细机制、版本变化、判定标签、目标范围、PP 上限、学习来源与持有者；特性展示完整机制、机制要点和持有者；道具展示分类路径、描述与图标。
- **详情档案**：形态切换、属性相克、六维、特性机制、进化链、推荐配置、核心搭档、使用率、常见队友和可筛选学习集。Mega、地区形态、超极巨化等按稳定 key 和真实种族值解析，不按数组下标硬对齐。
- **伤害计算**：攻守双方等级、SP、性格、天气、场地、道具、特性、能力等级、灼伤与会心。形态属性与种族值参与 STAB 和伤害计算，输出 16 档随机区间、HP 百分比与击倒结论。
- **打击面**：按两回合胜负规则逐只模拟，支持自定义 SP、性格和种族值，给出打得过/打不过名单、最佳招式与剩余 HP。参数或招式变化会标记结果过期，切换宝可梦会清空旧榜单。
- **速度线**：championslab 双打速度线，展示基础速度、英文名、分级与 +性格/满 SP/无 SP/围巾口径。Mega 与地区形态会解析为中文名称和正确属性。
- **排行榜**：优先 championslab 双打天梯，缺失时回落 op.gg 双打。展示使用率、胜率、上场率、首发率、前八率与份额条。
- **AI 对话**：OpenAI 兼容云端模型，原生 function calling + 文本协议兜底，SSE 流式输出、思考过程、工具日志与 Markdown 渲染。招式/特性工具直接读取完整资料目录。
- **数据维护**：GitHub 数据集 SHA 检查、流式下载、原子替换、重新导入、派生数据重算，失败自动回滚。

## 技术栈

| 层 | 技术 |
| --- | --- |
| 前端 | Vue 3、Vite 8、原生 CSS 设计系统、Markdown 渲染 |
| 后端 | ASP.NET Core 8、Controller API、SSE |
| 数据 | SQLite、原始 JSON 数据集、仓库内社区快照 |
| AI | OpenAI 兼容接口、function calling、文本协议兜底 |
| 测试 | xUnit、WebApplicationFactory、Python 冒烟、Playwright/Edge E2E |

## 架构

```
原始数据集                     tools/cache 社区快照
pokemon/ pokedex/              champions.json / clab / home
moves/ abilities/ item_list
        │                              │
        ▼                              ▼
DataImporter ────────────────► SQLite（图鉴、用户数据、派生缓存）
        │                              │
        ▼                              ▼
ReferenceCatalog              PokedexRepository / DerivedStore
招式·特性·道具完整资料
        │                              │
        └──────────────┬───────────────┘
                       ▼
              CombatDataService
              形态解析 / 战斗单位组装
                       │
                       ▼
                 DamageEngine
        伤害计算 / 打击面 / 两回合模拟共用
                       │
                       ▼
    Pokemon / Battle / Coverage / Champions / Reference / Settings / Chat API
                       │
                       ▼
                 Vue 3 单页前端
```

关键约定：

- `DataImporter` 把原始数据集导入 SQLite，并记录源数据 SHA。
- `ReferenceCatalog` 按需读取原始 `moves/`、`abilities/` 与 `item_list.json`，进程内缓存；资料缺失时返回基础数据并明确标注。
- `FormResolver` 负责形态与种族值配对；`MovesetNormalizer` 统一补全招式编号、属性和完整效果。
- `DamageEngine` 是唯一的伤害公式入口；`DuelSimulator` 只复用引擎，不复制公式。
- `RuntimePaths` 统一解析数据集、`typechart.json`、仓库缓存和发布目录，不依赖当前工作目录。

## 快速开始

### 前置条件

- .NET 8 SDK
- Node.js 20+（当前开发使用 Node 24）
- 原始数据集目录（见下文「数据与缓存」）

### 开发模式：Vite 5173 + API 5000

```bat
start-services.bat
```

或手动：

```bash
# 后端
set POKEMON_DATA_DIR=D:\path\to\pokemon-dataset-zh\data
cd src/PokemonDex.Web
dotnet run

# 前端
cd web-frontend
npm install
npm run dev
```

打开 `http://127.0.0.1:5173`。Vite 会把 `/api`、`/img`、`/assets/images` 代理到 `127.0.0.1:5000`。

### 单进程模式（日常使用）

```bash
cd web-frontend
npm install
npm run build          # 输出到 src/PokemonDex.Web/wwwroot
cd ..
dotnet run --project src/PokemonDex.Web
```

打开 `http://127.0.0.1:5000`。ASP.NET Core 直接托管构建后的前端，不需要同时运行 Vite。

### 发布 win-x64 自包含包

```powershell
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
# 同时打包本机数据集（体积较大）：
powershell -ExecutionPolicy Bypass -File tools\publish.ps1 -IncludeData
```

产物位于 `publish/web-win-x64/`，压缩包为 `publish/PokemonDex-web-win-x64.zip`。默认包含 .NET 运行时和 `cache/` 快照；未打包数据时，首次启动可在设置页下载导入，或用 `POKEMON_DATA_DIR` 指向已有数据目录。

## 数据与缓存

数据来自 [42arch/pokemon-dataset-zh](https://github.com/42arch/pokemon-dataset-zh)（MIT）。仓库不跟踪原始数据集，首次使用需准备：

```
pokemon-dataset-zh-main/pokemon-dataset-zh-main/data/
  pokemon/*.json  pokedex/*.json
  move_list.json  moves/*.json
  ability_list.json  abilities/*.json
  item_list.json  images/
```

当前数据快照包含约 1025 只宝可梦、920 个有编号招式、311 个特性和 1425 个道具；`moves/` 与 `abilities/` 详情目录分别覆盖 349 和 307 个条目。

| 环境变量 | 说明 |
| --- | --- |
| `POKEMON_DATA_DIR` | 原始 JSON / 图片数据根目录 |
| `POKEMON_DB_PATH` | SQLite 路径，默认 `%LOCALAPPDATA%\PokemonDex\pokedex.db` |
| `POKEMON_CACHE_DIR` | 社区数据缓存根目录，默认自动查找仓库 `tools/cache` 或发布目录 `cache/` |
| `VITE_API_BASE` | 前端 API 基址覆盖；同源部署时无需设置 |
| `POKEMON_API` | Vite 开发代理目标，默认 `http://127.0.0.1:5000` |
| `STEPFUN_API_KEY` | AI Key 的环境变量兜底；设置页保存的 Key 优先 |

`tools/cache/` 已入库，包含冠军名单、速度线、使用率和双打榜快照，详见 [tools/cache/README.md](tools/cache/README.md)。

## 计算口径

默认按 Champions 双打环境计算：

- 50 级、个体值 31。
- 每项 SP 0–32，总预算 66，能力值按 SP×2 计入。
- 性格修正、能力等级、本系加成、属性相性、天气、场地、主要进攻/防守特性与道具统一进入引擎。
- 连续攻击按每段伤害区间累计；2–5 段招式使用 3.1 次期望，Skill Link / Loaded Dice 会调整次数。
- 两回合模拟只判断“能否在两次行动内击倒”，速度决定行动顺序。

明确不模拟：换人、守住、掩护、命中随机、异常状态回合损失、Tera / Z 招式 / 极巨化的主动效果，以及复杂状态型特性。界面会显示对应提示，不用虚假结果填充。

## API 概览

| 路由组 | 主要用途 |
| --- | --- |
| `/api/pokemon` | 图鉴列表、详情、收藏、官方图 |
| `/api/reference` | 招式/特性/道具资料库、筛选 facet、计算器选项 |
| `/api/battle` | 搜索、伤害、配队导入、打击面、两回合模拟、roster |
| `/api/battle/clab-*` | championslab 速度线、排行榜、推荐配置、核心搭档 |
| `/api/chat` | 历史、模型、状态、SSE 流式对话 |
| `/api/settings` | 导入状态、AI 配置、数据检查/更新、派生重算 |
| `/api/tags`、`/api/notes` | 标签与备注 |

## AI 助手

默认走 StepFun OpenAI 兼容接口（`step-3.7-flash`），也支持任何 OpenAI 兼容服务：

1. 打开「设置 → AI 助手」，填写 API Key、模型和接口地址，保存即生效。
2. 未配置 Key 时回落到空实现，不影响图鉴与计算功能。
3. 工具定义与扩展方式见 [docs/AI_EXTENSION.md](docs/AI_EXTENSION.md)。

内置工具：`search_pokemon`、`get_pokemon`、`search_move`、`get_move`、`search_ability`、`calc_damage`、`calc_coverage`、`speed_tiers`、`type_effect`、`get_usage`、`get_ranking`。

## 目录结构

```
src/PokemonDex.Core       导入、SQLite 仓储、用户数据、同步、AI provider、资料目录
src/PokemonDex.Web        ASP.NET Core API、战斗引擎、Agent 工具、静态前端托管
src/PokemonDex.Core.Tests Core 单元测试
src/PokemonDex.Web.Tests  Web 集成与规则测试
web-frontend              Vue 3 + Vite 前端
tools/cache               已入库的社区数据快照
tests                     冒烟、UI E2E 与一键流水线
docs                      扩展文档
src/PokemonDex.App        旧 WPF 版本，仅归档参考，不参与当前构建
```

## 测试

```bash
# 全流水线：构建 → Core 单测 → Web 集成 → 冒烟 → UI E2E
powershell -ExecutionPolicy Bypass -File tests\run_all.ps1

# 仅 .NET
dotnet test PokemonDex.sln -c Debug

# UI E2E（需要后端 5000 与已构建前端）
node tests/e2e_ui.js

# 完整数据集验收：资料库、计算器、配队、速度/排行、移动端
node tests/e2e_calculators.js

# 对话流式回归（需要已配置 AI Key；未配置自动跳过）
node tests/e2e_chat_stream.cjs
```

测试夹具使用临时数据根与临时 SQLite，不会修改真实数据库。分层说明、环境要求和常见问题见 [tests/README.md](tests/README.md)。

## 已知边界

- 本项目是**单机自托管工具**：API 无鉴权，默认只绑定 `127.0.0.1`。不要直接暴露到局域网或公网。AI Key 以明文保存在本机 SQLite。
- 社区快照中的少量 Champions 专属变体可能没有官方中文名或精灵图，界面会用属性色字母牌或基础形态图兜底，并保留英文名。
- 冠军环境数据来自 championslab / Pokémon HOME / op.gg，属于社区口径，不等于官方数值。
- 原始数据集不随仓库分发；缺少数据时只有图鉴骨架和基础资料，完整资料库与计算功能需要先导入数据。
- 旧 WPF 版本保留在 `src/PokemonDex.App`，不再维护。

## 许可

本仓库自有应用代码以 MITNC-1.0（MIT + NO CLAUDE License）发布，见 [LICENSE](LICENSE)。宝可梦数据与图片版权归原权利人所有，数据源 [42arch/pokemon-dataset-zh](https://github.com/42arch/pokemon-dataset-zh) 遵循其 MIT 协议。
