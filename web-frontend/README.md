# 前端 · PITCH // DATA

PokemonDex 的 Vue 3 单页前端。没有引入路由库和 UI 组件库，页面切换、状态管理、交互反馈都由原生 Vue 3 + CSS 完成。

## 命令

```bash
npm install
npm run dev       # 127.0.0.1:5173，/api /img /assets/images 代理到 5000
npm run build     # 输出到 ../src/PokemonDex.Web/wwwroot
npm run preview   # 预览构建产物（仍需后端 5000）
```

API 默认同源。分域部署时设置 `VITE_API_BASE`；开发代理目标可用 `POKEMON_API` 覆盖。

## 页面

| 路由 hash | 页面 | 核心内容 |
| --- | --- | --- |
| `#chat` | 对话 | SSE 流式回答、思考过程、工具调用、Markdown |
| `#pokedex` | 图鉴 | 六维卡片/高密度列表、属性筛选、排序、收藏 |
| `#library` | 资料库 | 招式/特性/道具三栏浏览、完整机制与持有者 |
| `#battle` | 伤害计算 | 形态选择、招式、SP、环境、结果区间、配队导入 |
| `#coverage` | 打击面 | 两回合模拟、目标搜索、过期提示、自定义 SP/种族值 |
| `#speed` | 速度线 | 基础速度、SP 口径、属性筛选、Mega 显隐 |
| `#rank` | 排行榜 | 使用率、胜率、上场/首发/前八率 |
| `#settings` | 设置 | 数据导入/更新、AI 配置、派生缓存 |

`App.vue` 只负责应用壳、导航和全局详情抽屉；页面由 hash 决定，刷新后可以回到同一页。

## 结构

```
src/
  App.vue                 应用壳、导航、hash 页面切换、DetailDrawer 宿主
  api.js                  同源 API 封装、图片 URL、AbortSignal 透传
  style.css               设计 token、全局排版、按钮/面板/表单基础样式
  markdown.js             流式 Markdown 渲染（禁用原始 HTML）
  theme/
    types.js              18 属性顺序、颜色与透明度工具
    pokemon.js            按编号/属性生成稳定的个体主题色
  components/
    AppIcon.vue           内联 SVG 图标集
  composables/
    useReference.js       资料库列表/详情请求、分页、facet、竞态保护
  views/
    ChatView.vue
    PokedexView.vue
    LibraryView.vue
    DetailDrawer.vue
    BattleView.vue
    CoverageView.vue
    SpeedView.vue
    RankView.vue
    SettingsView.vue
```

`AbilityView.vue` / `DetailView.vue` 是早期独立页面的历史实现，当前导航不使用；实际详情统一走 `DetailDrawer.vue`。

## 设计语言

**PITCH // DATA** 是一套为“冠军战地手册”服务的视觉系统，而不是通用 SaaS 皮肤：

- 冷调球场网格背景、深绿主色、安全橙信号色、金色冠军强调。
- 切角面板、硬边分隔、编号与数据标签，强调“可核对的数据”，而不是装饰。
- Bahnschrift 用于标题与数字，正文使用系统无衬线；小号等宽字体用于编号、属性和状态。
- 属性颜色来自 `theme/types.js`，个体主题色来自 `theme/pokemon.js`，两者不混用。
- 动效只用于状态变化（页面切换、结果更新、抽屉），不做持续背景动画。

设计 token 集中在 `src/style.css` 的 `:root`，页面只使用 token，不硬编码主色。

## 数据与交互约定

- **请求竞态**：切换宝可梦、资料类型或筛选时使用递增序号；旧响应不能回填新界面。
- **取消请求**：伤害/打击面使用 `AbortController`，新计算会中止旧请求。
- **结果过期**：参数或招式变化后保留旧结果但标记为过期，并提示重算；切换宝可梦则清空旧结果。
- **SP 预算**：单项 0–32，总预算 66；超预算暂停计算并显示原因。默认攻击方 SP 按所选最强招式的物理/特殊类别分配。
- **变化招式**：在详情、资料库和招式中保留展示，伤害计算器中禁用选择。
- **空/错/加载**：每页都有明确的三态文案；API 错误显示可读消息，不暴露 JSON blob。
- **详情抽屉**：全局只存在一个 `DetailDrawer`，图鉴、资料库、速度线、排行榜和打击面共用。

## 响应式与可访问性

- 桌面三栏资料库；1080px 以下详情改为右侧抽屉；860px 以下筛选折叠、列表全宽。
- 390px 移动端所有页面无横向溢出；资料库初始不自动弹详情，点击条目才打开全宽抽屉。
- 交互元素使用 `button`/`label`/`select` 原生语义，提供 `aria-label`、`aria-pressed`、`tabindex` 与键盘 Enter/Space 处理。
- 保留 `:focus-visible`，支持减少动态效果；图片懒加载，缺失时使用属性色字母牌。

## 构建产物

`npm run build` 直接写入 `src/PokemonDex.Web/wwwroot`，由 ASP.NET Core 单进程托管。Vite 配置中 `emptyOutDir: false`，避免清空后端已有的静态资源。
