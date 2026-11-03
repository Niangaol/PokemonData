# 冠军环境快照

这些文件是应用启动即可用的社区数据快照，随仓库分发，避免新环境必须先跑抓取脚本。它们不是官方数据，也不包含 API Key 或用户数据。

## 文件

| 路径 | 内容 | 使用位置 |
| --- | --- | --- |
| `champions.json` | Champions 可用图鉴编号（`nos`） | 图鉴、伤害 roster、打击面过滤 |
| `clab/meta.json` | championslab 双打天梯、速度线、核心搭档、赛季与更新时间 | 速度线、排行榜、核心搭档 |
| `clab/pokedex.json` | championslab roster、推荐配置、形态属性与种族值 | 推荐配置、使用率、形态解析 |
| `clab/raw_meta.json` | championslab 原始元数据；本地抓取生成，默认不入库 | 排查抓取差异 |
| `clab/raw_pokedex.json` | championslab 原始 roster；本地抓取生成，默认不入库 | 排查抓取差异 |
| `home/usage_41_1.json` | 双打使用率：招式、道具、特性、性格、SP | 详情页使用率 |
| `home/opgg_usage_by_no.json` | 按编号索引的单打使用率兜底 | 详情页、配队预设 |
| `home/opgg_double.json` | op.gg 双打榜兜底 | 排行榜降级 |
| `home/opgg_tier*.json`、`home/opgg_rank.json` | op.gg 历史单打榜 | 兼容旧端点 |
| `home/rank_*.json` | Pokémon HOME 排名 | 旧排行榜端点 |
| `home/scarf.json`、`home/slow.json` | 围巾与慢速配置辅助数据 | 速度线补充 |

`raw_*` 文件体积较大，只在需要核对抓取结果时使用；运行时不依赖它们。

## 数据口径

- Champions 双打，Bring 6 Pick 4，50 级，个体值 31，SP 单项上限 32、总预算 66，无太晶。
- 速度线按 +性格满 SP、满 SP、无 SP、-性格无 SP、围巾分别计算；Mega 不能携带道具，围巾列为 `N/A`。
- 排行榜优先 championslab 天梯；缺失时回落 op.gg 双打。
- 英文形态名会在后端解析为基础物种并生成中文显示名，例如 `Mega Absol Z` → `超级阿勃梭鲁Ｚ`、`Alolan Ninetales` → `阿罗拉九尾`、`Paldean Tauros (Blaze)` → `肯泰罗（帕底亚·火炽种）`。
- 地区形态的属性使用 championslab roster 中的形态属性，不再套用基础形态。
- 完全重复的速度线行会在 API 层去重；来源快照本身保持不变。

当前快照更新时间以 `clab/meta.json` 的 `updatedAt` 为准（约 2026-09），赛季与规则以 `season` 字段为准。

## 更新

推荐在应用内更新：

1. 打开「排行榜」页，点击「刷新数据」；或调用 `POST /api/battle/refresh`。
2. 数据更新后，设置页的导入/派生操作会清理资料目录与打击面缓存。

也可以在本地运行 `tools/` 下的抓取脚本重新生成快照。抓取脚本、临时文件和中间产物默认不入库，只保留运行所需文件。

## 许可

社区快照来自 championslab、Pokémon HOME 与 op.gg 的公开页面，仅用于本地学习研究；宝可梦名称、图片与数据版权归原权利人所有。使用或再分发前请自行确认来源站点条款。
