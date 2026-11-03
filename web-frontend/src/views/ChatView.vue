<script setup>
import { ref, computed, onMounted, nextTick, onUnmounted } from 'vue'
import { api } from '../api'
import AppIcon from '../components/AppIcon.vue'
import { renderMarkdown } from '../markdown'

defineEmits(['select'])

const messages = ref([])
const input = ref('')
const model = ref('')
const models = ref([])
const status = ref('正在连接')
const connected = ref(false)
const sending = ref(false)
const scrollRef = ref(null)
const inputEl = ref(null)
const expandedThinking = ref({})
const expandedTools = ref({})
let speakTimer = null
let abortController = null

const QUICK = [
  { icon: 'bolt',   tone: '#b89023', label: '谁速度最快', text: '速度种族值最高的宝可梦是哪些？' },
  { icon: 'sword',  tone: '#b93a2b', label: '电系打水系', text: '计算：皮卡丘(25) 用十万伏特(85) 打 喷火龙(6)，50级伤害多少？' },
  { icon: 'book',   tone: '#0c5b45', label: '喷火龙资料', text: '喷火龙的种族值和能学的强力招式？' },
  { icon: 'target', tone: '#2b5ed0', label: '水系克制谁', text: '水系攻击打哪些属性效果拔群？' },
]

const TOOL_LABELS = {
  search_pokemon: '检索图鉴',
  get_pokemon: '读取宝可梦资料',
  search_move: '检索招式',
  get_move: '读取招式资料',
  search_ability: '检索特性',
  calc_damage: '伤害计算',
  calc_coverage: '打击面分析',
  speed_tiers: '速度线排名',
  type_effect: '属性相性',
  get_usage: '读取双打配置',
  get_ranking: '读取双打排行榜',
}

const TOOL_GROUPS = [
  { title: '资料查询', keys: ['search_pokemon', 'get_pokemon', 'search_move', 'get_move', 'search_ability'] },
  { title: '对战计算', keys: ['calc_damage', 'calc_coverage', 'speed_tiers', 'type_effect'] },
  { title: '环境数据', keys: ['get_usage', 'get_ranking'] },
]
const toolCount = Object.keys(TOOL_LABELS).length

const toolLabel = name => TOOL_LABELS[name] || name
const toolKey = (i, ti) => i + '-' + ti
const modelName = m => m?.name || m || ''
const phaseText = phase => phase === 'tooling' ? '正在调用工具' : phase === 'speaking' ? '正在回答' : '正在思考'

async function init() {
  try {
    const history = await api.getChatHistory()
    if (!messages.value.length) {
      messages.value = (history || []).map(m => ({
        role: m.role,
        content: m.content || '',
        thinking: m.thinking || '',
        tools: Array.isArray(m.tools) ? m.tools : [],
        speaking: false,
      }))
      messages.value.forEach((_, i) => { expandedThinking.value[i] = false })
    }
    const m = await api.chatModels()
    models.value = m || []
    if (models.value.length) model.value = modelName(models.value[0])
    const s = await api.chatStatus()
    connected.value = !!s.available
    status.value = connected.value ? '模型已就绪' : '模型未连接'
    scrollToBottom()
  } catch {
    connected.value = false
    status.value = '服务未连接'
  }
}

async function persist() {
  try { await api.saveChatHistory(messages.value) } catch { /* local persistence must not block chat */ }
}

function toggleThinking(i) { expandedThinking.value[i] = !expandedThinking.value[i] }
function toggleTool(key) { expandedTools.value[key] = !expandedTools.value[key] }

function quickSend(q) {
  input.value = q.text
  send()
}

function resizeInput() {
  const el = inputEl.value
  if (!el) return
  el.style.height = 'auto'
  el.style.height = Math.min(140, el.scrollHeight) + 'px'
}

async function send() {
  const text = input.value.trim()
  if (!text || sending.value) return
  messages.value.push({ role: 'user', content: text })
  input.value = ''
  nextTick(resizeInput)
  sending.value = true
  await persist()

  messages.value.push({ role: 'assistant', content: '', thinking: '', tools: [], speaking: false })
  const idx = messages.value.length - 1
  // 必须写入 push 后取到的响应式代理，否则流式增量不会触发重渲染
  const assistant = messages.value[idx]
  expandedThinking.value[idx] = true
  scrollToBottom()

  abortController = new AbortController()
  try {
    await api.chatStream(
      messages.value.slice(0, -1).filter(m => m.content),
      model.value,
      ev => {
        if (ev.type === 'thinking') assistant.thinking += ev.text
        else if (ev.type === 'content') {
          assistant.content += ev.text
          assistant.speaking = true
          clearTimeout(speakTimer)
          speakTimer = setTimeout(() => { assistant.speaking = false }, 700)
        } else if (ev.type === 'tool') {
          assistant.tools.push({ name: ev.name, args: ev.args, done: false, ok: null, preview: '' })
          assistant.speaking = false
          clearTimeout(speakTimer)
        } else if (ev.type === 'tool_result') {
          const t = [...assistant.tools].reverse().find(x => x.name === ev.name && !x.done)
          if (t) { t.done = true; t.ok = ev.ok; t.preview = ev.preview || '' }
        } else if (ev.type === 'clear_content') assistant.content = ''
        scrollToBottom()
      },
      abortController.signal
    )
  } catch (e) {
    assistant.content += e.name === 'AbortError' ? '\n（已停止生成）' : '\n[错误] ' + e.message
  } finally {
    abortController = null
    sending.value = false
    await persist()
    scrollToBottom()
  }
}

function stop() { abortController?.abort() }

const isActive = i => sending.value && i === messages.value.length - 1

function phaseOf(m, i) {
  if (m.role !== 'assistant') return 'idle'
  if (m.speaking) return 'speaking'
  if (!m.content && m.tools.length) return isActive(i) ? 'tooling' : 'done'
  if (!m.content) return isActive(i) ? 'thinking' : 'done'
  return 'done'
}
function statusText(m, i) {
  const p = phaseOf(m, i)
  if (p === 'tooling') return '正在调用 ' + toolLabel(m.tools[m.tools.length - 1]?.name || '工具')
  if (p === 'speaking') return '正在回答'
  if (p === 'thinking') return '正在思考'
  return '已完成'
}
function isLiveTool(m, i, ti) {
  return isActive(i) && !m.content && ti === m.tools.length - 1
}

function scrollToBottom() {
  nextTick(() => {
    requestAnimationFrame(() => {
      if (scrollRef.value) scrollRef.value.scrollTop = scrollRef.value.scrollHeight
    })
  })
}

async function clear() {
  if (sending.value) return
  messages.value = []
  expandedThinking.value = {}
  expandedTools.value = {}
  try { await api.clearChatHistory() } catch { /* ignore */ }
  nextTick(() => inputEl.value?.focus())
}

onMounted(async () => {
  await init()
  nextTick(() => inputEl.value?.focus())
})
onUnmounted(() => {
  clearTimeout(speakTimer)
  abortController?.abort()
})
</script>

<template>
  <div class="chat">
    <div class="chat-layout">
      <section class="chat-main">
        <header class="chat-head">
          <div class="ch-title">
            <span class="live" :class="{ on: connected }"></span>
            <div>
              <h1>对话</h1>
              <p>{{ status }}</p>
            </div>
          </div>
          <div class="ch-actions">
            <div class="model-select">
              <AppIcon name="agent" :size="14" />
              <select v-model="model" aria-label="选择模型">
                <option v-for="m in models" :key="modelName(m)" :value="modelName(m)">{{ modelName(m) }}</option>
                <option v-if="!models.length" value="">无可用模型</option>
              </select>
            </div>
            <button class="btn sm" :disabled="!messages.length || sending" @click="clear">
              <AppIcon name="refresh" :size="13" /> 新对话
            </button>
          </div>
        </header>

        <div ref="scrollRef" class="chat-stream">
          <div class="stream-inner">
            <div v-if="!messages.length" class="chat-empty">
              <div class="empty-status">
                <span class="live" :class="{ on: connected }"></span>
                <span>{{ connected ? 'AGENT READY' : 'AGENT OFFLINE' }}</span>
              </div>
              <h2>把环境问题，<br />交给数据回答。</h2>
              <p class="empty-sub">
                查图鉴、算伤害、比速度、看双打配置。所有结论都从本机数据出发，不靠记忆。
              </p>
              <div class="quick">
                <button
                  v-for="q in QUICK" :key="q.label"
                  class="quick-card" :style="{ '--tone': q.tone }"
                  @click="quickSend(q)"
                >
                  <span class="quick-icon"><AppIcon :name="q.icon" :size="17" /></span>
                  <span class="quick-tx"><b>{{ q.label }}</b><small>{{ q.text }}</small></span>
                  <AppIcon name="chev-right" :size="13" class="quick-chev" />
                </button>
              </div>
            </div>

            <div v-for="(m, i) in messages" :key="i" class="msg" :class="m.role">
              <template v-if="m.role === 'assistant'">
                <span class="msg-avatar" :class="phaseOf(m, i)" aria-hidden="true">
                  <AppIcon name="spark" :size="16" />
                </span>
                <div class="msg-body">
                  <div class="msg-meta">
                    <span class="agent-tag">AGENT</span>
                    <span class="phase">{{ statusText(m, i) }}</span>
                  </div>

                  <div v-if="m.thinking" class="reasoning">
                    <button class="reasoning-toggle" @click="toggleThinking(i)">
                      <AppIcon :name="expandedThinking[i] ? 'chev-up' : 'chev-down'" :size="12" />
                      <span>推理过程</span>
                      <em v-if="!m.content && isActive(i)">{{ statusText(m, i) }}</em>
                    </button>
                    <div v-if="expandedThinking[i]" class="reasoning-body">{{ m.thinking }}</div>
                  </div>

                  <div v-if="m.tools.length" class="tool-log">
                    <div v-for="(t, ti) in m.tools" :key="'tool-' + ti" class="tool-entry">
                      <div class="tool-line" :class="{ live: isLiveTool(m, i, ti), bad: t.done && t.ok === false }">
                        <span class="tool-state">
                          <span v-if="isLiveTool(m, i, ti)" class="spinner tiny"></span>
                          <AppIcon v-else :name="t.ok === false ? 'close' : 'check'" :size="11" :stroke="2.6" />
                        </span>
                        <span class="tool-name">{{ toolLabel(t.name) }}</span>
                        <button
                          v-if="t.preview"
                          class="tool-toggle" :aria-label="expandedTools[toolKey(i, ti)] ? '收起工具结果' : '展开工具结果'"
                          @click="toggleTool(toolKey(i, ti))"
                        >
                          <AppIcon :name="expandedTools[toolKey(i, ti)] ? 'chev-up' : 'chev-down'" :size="11" />
                        </button>
                      </div>
                      <div v-if="t.preview && expandedTools[toolKey(i, ti)]" class="tool-preview">{{ t.preview }}</div>
                    </div>
                  </div>

                  <div
                    v-if="m.content"
                    class="md answer" :class="{ streaming: m.speaking }"
                    v-html="renderMarkdown(m.content)"
                  ></div>
                  <div v-else-if="isActive(i)" class="waiting">
                    <span class="dots"><i></i><i></i><i></i></span>
                    <span>{{ statusText(m, i) }}</span>
                  </div>
                </div>
              </template>

              <template v-else>
                <div class="user-wrap">
                  <span class="user-tag">YOU</span>
                  <div class="user-bubble">{{ m.content }}</div>
                </div>
              </template>
            </div>
          </div>
        </div>

        <div class="composer">
          <div class="composer-inner">
            <div class="composer-box" :class="{ busy: sending }">
              <textarea
                ref="inputEl"
                v-model="input"
                rows="1"
                placeholder="例如：爽朗烈咬陆鲨大概能快过谁？"
                @input="resizeInput"
                @keydown.enter.exact.prevent="send"
              ></textarea>
              <button v-if="sending" class="send-btn stop" @click="stop" title="停止生成" aria-label="停止生成">
                <AppIcon name="close" :size="16" />
              </button>
              <button v-else class="send-btn" @click="send" :disabled="!input.trim()" title="发送" aria-label="发送">
                <AppIcon name="send" :size="16" />
              </button>
            </div>
            <div class="composer-hint">
              <span>Enter 发送 · Shift+Enter 换行</span>
              <span>基于本机图鉴与冠军环境数据</span>
            </div>
          </div>
        </div>
      </section>

      <aside class="chat-rail" aria-label="Agent 运行信息">
        <div class="rail-head">
          <span class="data-label">AGENT RAIL</span>
          <span class="rail-live" :class="{ on: connected }"></span>
        </div>

        <section class="rail-section">
          <h3 class="rail-title">运行状态</h3>
          <dl class="rail-kv">
            <div><dt>模型</dt><dd>{{ model || '未选择' }}</dd></div>
            <div><dt>连接</dt><dd :class="connected ? 'ok' : 'bad'">{{ connected ? '在线' : '离线' }}</dd></div>
            <div><dt>工具</dt><dd>{{ toolCount }} 个</dd></div>
            <div><dt>上下文</dt><dd>{{ messages.length }} 条消息</dd></div>
          </dl>
        </section>

        <section class="rail-section">
          <h3 class="rail-title">可用工具</h3>
          <div v-for="g in TOOL_GROUPS" :key="g.title" class="tool-group">
            <span class="tool-group-title">{{ g.title }}</span>
            <div class="tool-group-list">
              <span v-for="k in g.keys" :key="k">{{ toolLabel(k) }}</span>
            </div>
          </div>
        </section>

        <section class="rail-section rail-note">
          <h3 class="rail-title">数据口径</h3>
          <p>冠军双打环境 · 50 级 · SP 上限 32 · 两回合击倒规则。回答中的数值均来自本机数据库。</p>
        </section>

        <button class="btn rail-clear" :disabled="!messages.length || sending" @click="clear">
          <AppIcon name="refresh" :size="13" /> 清空对话历史
        </button>
      </aside>
    </div>
  </div>
</template>

<style scoped>
.chat { height: 100%; display: flex; background: transparent; }
.chat-layout {
  flex: 1;
  min-width: 0;
  min-height: 0;
  display: grid;
  grid-template-columns: minmax(0, 1fr) 296px;
}

/* ---------- main column ---------- */
.chat-main { display: flex; flex-direction: column; min-width: 0; min-height: 0; }

.chat-head {
  flex: none;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 14px;
  padding: 12px 24px;
  border-bottom: 1px solid var(--line);
  background: rgba(247, 248, 243, .7);
  backdrop-filter: blur(8px);
}
.ch-title { display: flex; align-items: center; gap: 10px; }
.ch-title h1 { font-size: 18px; font-weight: 800; letter-spacing: -.03em; line-height: 1.1; }
.ch-title p { margin-top: 2px; font-size: 10.5px; color: var(--ink-3); }
.live {
  width: 7px;
  height: 7px;
  flex: none;
  border-radius: 50%;
  background: var(--ink-4);
  box-shadow: 0 0 0 4px rgba(17, 26, 21, .05);
}
.live.on { background: var(--ok); box-shadow: 0 0 0 4px var(--ok-soft); }

.ch-actions { display: flex; align-items: center; gap: 9px; }
.model-select {
  display: flex;
  align-items: center;
  gap: 6px;
  height: 34px;
  padding-left: 10px;
  border: 1px solid var(--line);
  background: var(--surface);
  color: var(--ink-3);
}
.model-select select {
  height: 32px;
  border: 0;
  background: transparent;
  box-shadow: none;
  padding-right: 25px;
  font-size: 11.5px;
  font-weight: 650;
}
.model-select select:focus { box-shadow: none; border: 0; }

/* ---------- stream ---------- */
.chat-stream { flex: 1; min-height: 0; overflow-y: auto; }
.stream-inner { width: 100%; max-width: 860px; margin: 0 auto; padding: 28px 28px 34px; }

/* empty */
.chat-empty { padding-top: 4vh; animation: fade-up .3s ease both; }
.empty-status {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  font-family: var(--font-mono);
  font-size: 9px;
  font-weight: 600;
  letter-spacing: .1em;
  color: var(--ink-3);
}
.chat-empty h2 {
  margin-top: 22px;
  font-size: clamp(30px, 4.2vw, 46px);
  font-weight: 800;
  letter-spacing: -.06em;
  line-height: 1.1;
}
.empty-sub { margin-top: 14px; max-width: 46ch; font-size: 13.5px; line-height: 1.7; color: var(--ink-3); }

.quick {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 8px;
  margin-top: 30px;
  max-width: 690px;
}
.quick-card {
  display: flex;
  align-items: center;
  gap: 11px;
  padding: 12px 13px;
  border: 1px solid var(--line);
  background: var(--surface);
  text-align: left;
  cursor: pointer;
  transition: border-color .15s, background .15s;
}
.quick-card:hover { border-color: var(--tone); background: var(--surface); }
.quick-icon {
  width: 34px;
  height: 34px;
  flex: none;
  display: flex;
  align-items: center;
  justify-content: center;
  color: var(--tone);
  border: 1px solid color-mix(in srgb, var(--tone) 34%, var(--line));
  background: color-mix(in srgb, var(--tone) 7%, var(--surface));
}
.quick-tx { display: flex; flex-direction: column; gap: 2px; min-width: 0; flex: 1; }
.quick-tx b { font-size: 12.5px; font-weight: 750; }
.quick-tx small { font-size: 10.5px; line-height: 1.4; color: var(--ink-3); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.quick-chev { color: var(--ink-4); }

/* messages */
.msg { margin-top: 26px; animation: fade-up .22s ease both; }
.msg.assistant { display: grid; grid-template-columns: 34px minmax(0, 1fr); gap: 12px; align-items: start; }
.msg-avatar {
  position: relative;
  width: 34px;
  height: 34px;
  display: flex;
  align-items: center;
  justify-content: center;
  background: var(--dark);
  color: var(--dark-ink);
  border: 1px solid var(--dark-line);
}
.msg-avatar.thinking::after,
.msg-avatar.tooling::after {
  content: "";
  position: absolute;
  inset: -4px;
  border: 2px solid transparent;
  border-top-color: var(--signal);
  animation: spin 1s linear infinite;
}
.msg-avatar.speaking::after {
  content: "";
  position: absolute;
  inset: -4px;
  border: 2px solid rgba(237, 90, 44, .22);
  border-top-color: var(--signal);
  animation: spin 1.1s linear infinite;
}
.msg-body { min-width: 0; }
.msg-meta { display: flex; align-items: center; gap: 8px; min-height: 20px; }
.agent-tag { font-family: var(--font-mono); font-size: 8.5px; font-weight: 600; letter-spacing: .1em; color: var(--ink); }
.phase { font-family: var(--font-mono); font-size: 9px; color: var(--ink-4); }

.reasoning { margin: 7px 0 0; }
.reasoning-toggle {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 4px 9px;
  border: 1px dashed var(--line-strong);
  background: transparent;
  color: var(--ink-3);
  font-size: 10.5px;
  font-weight: 650;
  cursor: pointer;
}
.reasoning-toggle:hover { color: var(--signal); border-color: var(--signal); }
.reasoning-toggle em { font-style: normal; color: var(--ink-4); }
.reasoning-body {
  margin-top: 7px;
  padding: 10px 12px;
  max-height: 260px;
  overflow-y: auto;
  border-left: 2px solid var(--line-strong);
  background: var(--surface-2);
  font-size: 11.5px;
  line-height: 1.65;
  color: var(--ink-2);
  white-space: pre-wrap;
  word-break: break-word;
}

.tool-log {
  margin-top: 9px;
  padding-left: 11px;
  border-left: 2px solid var(--line);
}
.tool-entry { margin-bottom: 3px; }
.tool-line { display: flex; align-items: center; gap: 7px; min-height: 22px; }
.tool-state { display: flex; align-items: center; justify-content: center; width: 14px; color: var(--ok); }
.tool-line.bad .tool-state { color: var(--bad); }
.tool-line.live .tool-state { color: var(--signal); }
.tool-name { font-size: 11px; font-weight: 650; color: var(--ink-2); }
.tool-toggle {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 18px;
  height: 18px;
  padding: 0;
  border: 0;
  background: transparent;
  color: var(--ink-4);
  cursor: pointer;
}
.tool-toggle:hover { color: var(--ink); }
.tool-preview {
  margin: 3px 0 7px 21px;
  padding: 7px 10px;
  border: 1px solid var(--line);
  background: var(--surface-2);
  font-family: var(--font-mono);
  font-size: 10px;
  line-height: 1.55;
  color: var(--ink-2);
  white-space: pre-wrap;
  word-break: break-word;
}

.answer {
  margin-top: 7px;
  font-size: 14px;
  line-height: 1.75;
  color: var(--ink);
  word-break: break-word;
}
.answer.streaming::after {
  content: "▌";
  margin-left: 2px;
  color: var(--signal);
  animation: blink 1s steps(2) infinite;
}
@keyframes blink { 0%, 49% { opacity: 1; } 50%, 100% { opacity: 0; } }

.waiting { display: flex; align-items: center; gap: 9px; margin-top: 9px; font-size: 11.5px; color: var(--ink-3); }
.dots { display: inline-flex; gap: 3px; }
.dots i {
  width: 5px;
  height: 5px;
  border-radius: 50%;
  background: var(--signal);
  animation: dot 1.2s ease-in-out infinite;
}
.dots i:nth-child(2) { animation-delay: .15s; }
.dots i:nth-child(3) { animation-delay: .3s; }
@keyframes dot { 0%, 60%, 100% { transform: translateY(0); opacity: .35; } 30% { transform: translateY(-4px); opacity: 1; } }

/* user */
.msg.user { display: flex; justify-content: flex-end; }
.user-wrap { display: flex; flex-direction: column; align-items: flex-end; gap: 4px; max-width: 78%; }
.user-tag { font-family: var(--font-mono); font-size: 8.5px; letter-spacing: .1em; color: var(--ink-4); }
.user-bubble {
  padding: 11px 14px;
  background: var(--dark);
  border: 1px solid var(--dark-line);
  color: var(--dark-ink);
  font-size: 13.5px;
  line-height: 1.65;
  white-space: pre-wrap;
  word-break: break-word;
}

/* markdown */
.md :deep(> :first-child) { margin-top: 0; }
.md :deep(> :last-child) { margin-bottom: 0; }
.md :deep(p) { margin: .55em 0; }
.md :deep(h1), .md :deep(h2), .md :deep(h3), .md :deep(h4) {
  margin: 1.1em 0 .45em;
  line-height: 1.35;
  font-weight: 800;
  letter-spacing: -.02em;
}
.md :deep(h1) { font-size: 1.35em; }
.md :deep(h2) { font-size: 1.2em; }
.md :deep(h3) { font-size: 1.08em; }
.md :deep(ul), .md :deep(ol) { margin: .55em 0; padding-left: 1.3em; }
.md :deep(li) { margin: .2em 0; }
.md :deep(li::marker) { color: var(--signal); }
.md :deep(strong) { font-weight: 750; }
.md :deep(hr) { border: 0; border-top: 1px solid var(--line); margin: 1em 0; }
.md :deep(a) { color: var(--pitch); text-decoration: underline; text-underline-offset: 2px; }
.md :deep(blockquote) {
  margin: .6em 0;
  padding: .15em .9em;
  border-left: 3px solid var(--pitch);
  background: var(--surface-2);
  color: var(--ink-2);
}
.md :deep(code) {
  font-family: var(--font-mono);
  font-size: .88em;
  background: rgba(17, 26, 21, .07);
  padding: .12em .38em;
}
.md :deep(pre) {
  margin: .7em 0;
  padding: 11px 13px;
  overflow-x: auto;
  background: var(--dark);
  border: 1px solid var(--dark-line);
}
.md :deep(pre code) { background: transparent; color: var(--dark-ink); padding: 0; font-size: 11.5px; line-height: 1.6; }
.md :deep(table) { display: block; overflow-x: auto; border-collapse: collapse; margin: .7em 0; font-size: .92em; }
.md :deep(th), .md :deep(td) { border: 1px solid var(--line); padding: 5px 10px; text-align: left; white-space: nowrap; }
.md :deep(th) { background: var(--surface-2); font-weight: 700; }

/* ---------- composer ---------- */
.composer {
  flex: none;
  padding: 11px 24px 14px;
  border-top: 1px solid var(--line);
  background: rgba(247, 248, 243, .8);
  backdrop-filter: blur(10px);
}
.composer-inner { max-width: 860px; margin: 0 auto; }
.composer-box {
  display: flex;
  align-items: flex-end;
  gap: 8px;
  padding: 7px 7px 7px 14px;
  border: 1.5px solid var(--line-strong);
  background: var(--surface);
  transition: border-color .15s, box-shadow .15s;
}
.composer-box:focus-within { border-color: var(--pitch); box-shadow: 0 0 0 3px rgba(12, 91, 69, .1); }
.composer-box textarea {
  flex: 1;
  min-width: 0;
  min-height: 38px;
  max-height: 140px;
  padding: 9px 0;
  border: 0;
  background: transparent;
  box-shadow: none;
  resize: none;
  outline: none;
  font-size: 13.5px;
  line-height: 1.5;
}
.composer-box textarea:focus { box-shadow: none; border: 0; }
.send-btn {
  width: 38px;
  height: 38px;
  flex: none;
  display: flex;
  align-items: center;
  justify-content: center;
  border: 0;
  background: var(--pitch);
  color: #fff;
  cursor: pointer;
  transition: background .15s, opacity .15s;
}
.send-btn:hover { background: var(--pitch-2); }
.send-btn:disabled { opacity: .35; cursor: not-allowed; }
.send-btn.stop { background: var(--signal-soft); color: var(--bad); border: 1px solid rgba(185, 58, 43, .3); }
.composer-hint {
  display: flex;
  justify-content: space-between;
  gap: 12px;
  margin-top: 6px;
  font-family: var(--font-mono);
  font-size: 8.5px;
  color: var(--ink-4);
}

/* ---------- rail ---------- */
.chat-rail {
  border-left: 1px solid var(--line);
  background: rgba(247, 248, 243, .58);
  padding: 18px 16px 20px;
  overflow-y: auto;
}
.rail-head { display: flex; align-items: center; justify-content: space-between; padding-bottom: 10px; border-bottom: 1px solid var(--line); }
.rail-live { width: 6px; height: 6px; border-radius: 50%; background: var(--ink-4); }
.rail-live.on { background: var(--ok); box-shadow: 0 0 0 3px var(--ok-soft); }
.rail-section { padding: 15px 0; border-bottom: 1px solid var(--line); }
.rail-title { font-size: 11px; font-weight: 800; color: var(--ink); margin-bottom: 9px; }
.rail-kv { margin: 0; display: flex; flex-direction: column; gap: 6px; }
.rail-kv div { display: flex; align-items: baseline; justify-content: space-between; gap: 10px; }
.rail-kv dt { font-family: var(--font-mono); font-size: 9px; color: var(--ink-4); }
.rail-kv dd { margin: 0; font-size: 10.5px; font-weight: 650; color: var(--ink-2); text-align: right; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; max-width: 155px; }
.rail-kv dd.ok { color: var(--ok); }
.rail-kv dd.bad { color: var(--bad); }
.tool-group { margin-top: 9px; }
.tool-group-title { display: block; font-family: var(--font-mono); font-size: 8.5px; color: var(--ink-4); margin-bottom: 4px; }
.tool-group-list { display: flex; flex-direction: column; gap: 2px; }
.tool-group-list span { font-size: 10.5px; color: var(--ink-2); padding: 2px 0 2px 9px; border-left: 2px solid var(--line); }
.rail-note p { font-size: 10.5px; line-height: 1.65; color: var(--ink-3); }
.rail-clear { width: 100%; margin-top: 16px; justify-content: center; }

@media (max-width: 1120px) {
  .chat-layout { grid-template-columns: minmax(0, 1fr); }
  .chat-rail { display: none; }
}
@media (max-width: 760px) {
  .chat-head { padding: 10px 14px; flex-wrap: wrap; gap: 8px; }
  .ch-actions { width: 100%; justify-content: space-between; }
  .ch-actions .btn { padding: 4px 8px; }
  .model-select { flex: 1; min-width: 0; }
  .model-select select { flex: 1; min-width: 0; }
  .stream-inner { padding: 20px 14px 26px; }
  .chat-empty { padding-top: 2vh; }
  .chat-empty h2 { margin-top: 16px; font-size: 32px; }
  .quick { grid-template-columns: 1fr; margin-top: 22px; }
  .quick-tx small { white-space: normal; }
  .msg.assistant { grid-template-columns: 28px minmax(0, 1fr); gap: 9px; }
  .msg-avatar { width: 28px; height: 28px; }
  .user-wrap { max-width: 88%; }
  .composer { padding: 9px 12px 11px; }
  .composer-hint span:last-child { display: none; }
}
</style>
