import MarkdownIt from 'markdown-it'

// html: false —— 消息里的原始 HTML 一律转义显示，杜绝 v-html 注入风险
// breaks: true —— 单个换行也换行（聊天习惯，与旧版 pre-wrap 视觉一致）
// linkify: true —— 裸链接自动变成可点的 <a>
const md = new MarkdownIt({ html: false, linkify: true, breaks: true })

// 外链新标签页打开，且不带 opener，防止反向钓鱼
const defaultLink = md.renderer.rules.link_open || ((tokens, idx, opts, _, self) => self.renderToken(tokens, idx, opts))
md.renderer.rules.link_open = (tokens, idx, opts, env, self) => {
  tokens[idx].attrSet('target', '_blank')
  tokens[idx].attrSet('rel', 'noopener noreferrer')
  return defaultLink(tokens, idx, opts, env, self)
}

// 流式中间态修复：代码块围栏还没闭合时（``` 只出现奇数次），
// 先临时补一个闭合再渲染，否则半截代码会被当成普通段落、闭合瞬间布局剧烈跳动
function closeOpenFence(src) {
  const fences = src.match(/^[ \t]*(```|~~~)/gm)
  if (fences && fences.length % 2 === 1) return src + '\n```'
  return src
}

// 字符串级缓存：流式期间每条历史消息的 content 都不变，
// 命中缓存后组件重渲染不再对旧消息反复跑 markdown-it
const cache = new Map()
const CACHE_MAX = 300

export function renderMarkdown(src) {
  if (!src) return ''
  const hit = cache.get(src)
  if (hit !== undefined) return hit
  const html = md.render(closeOpenFence(src))
  if (cache.size >= CACHE_MAX) cache.delete(cache.keys().next().value)
  cache.set(src, html)
  return html
}
