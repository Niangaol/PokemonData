<script setup>
import { ref, onMounted, nextTick, onUnmounted } from 'vue'
import { api } from '../api'
import AppIcon from '../components/AppIcon.vue'
import { renderMarkdown } from '../markdown'

const messages = ref([])
const input = ref('')
const model = ref('')
const models = ref([])
const status = ref('正在连接')
const connected = ref(false)
const sending = ref(false)
const scrollRef = ref(null)
const expandedThinking = ref({})
let speakTimer = null
let abortController = null

const QUICK = [
  { icon: 'bolt',   tone: '#d9a400', label: '谁速度最快', text: '速度种族值最高的宝可梦是哪些？' },
  { icon: 'sword',  tone: '#2f7fe0', label: '电系打水系', text: '计算：皮卡丘(25) 用十万伏特(85) 打 喷火龙(6)，50级伤害多少？' },
  { icon: 'book',   tone: '#e2552b', label: '喷火龙资料', text: '喷火龙的种族值和能学的强力招式？' },
  { icon: 'target', tone: '#3f9e4d', label: '水系克制谁', text: '水系攻击打哪些属性效果拔群？' },
]

// 与后端 AgentToolRegistry 的工具名一一对应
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

function toolLabel(name) {
  return TOOL_LABELS[name] || name
}

async function init() {
  try {
    const history = await api.getChatHistory()
    if (messages.value.length === 0) {
      // 旧历史可能缺 tools / thinking 字段，补默认值避免渲染崩溃
      messages.value = (history || []).map(m => ({
        role: m.role,
        content: m.content || '',
        thinking: m.thinking || '',
        tools: Array.isArray(m.tools) ? m.tools : [],
        speaking: false,
      }))
      messages.value.forEach((m, i) => { expandedThinking.value[i] = false })
    }
    const m = await api.chatModels()
    models.value = m || []
    if (models.value.length) model.value = models.value[0].name
    const s = await api.chatStatus()
    connected.value = !!s.available
    status.value = connected.value ? '模型已就绪' : '模型未连接'
    scrollToBottom()
  } catch (e) {
    connected.value = false
    status.value = '服务未连接'
  }
}

async function persist() {
  try { await api.saveChatHistory(messages.value) } catch (e) { /* 本地持久化失败不阻塞对话 */ }
}

function toggleThinking(i) { expandedThinking.value[i] = !expandedThinking.value[i] }

const expandedTools = ref({})
function toggleTool(key) { expandedTools.value[key] = !expandedTools.value[key] }

function quickSend(q) {
  input.value = q.text
  send()
}

async function send() {
  const text = input.value.trim()
  if (!text || sending.value) return
  messages.value.push({ role: 'user', content: text })
  input.value = ''
  sending.value = true
  await persist()

  messages.value.push({ role: 'assistant', content: '', thinking: '', tools: [], speaking: false })
  const idx = messages.value.length - 1
  // 关键：增量必须写进 messages.value[idx] 返回的响应式代理。
  // 若直接改 push 进去的原始对象，写入绕过了 Proxy 的 set 陷阱、不触发重渲染，
  // 整条回复要等到结束时才"整段蹦出来"，视觉上完全没有流式效果。
  const assistant = messages.value[idx]
  expandedThinking.value[idx] = true
  scrollToBottom()

  abortController = new AbortController()
  try {
    await api.chatStream(
      messages.value.slice(0, -1).filter(m => m.content),
      model.value,
      (ev) => {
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
          // 后端按调用顺序回带结果：匹配最近一个同名且未完成的调用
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

function isActive(i) { return sending.value && i === messages.value.length - 1 }

function stop() { abortController?.abort() }

function phaseOf(m, i) {
  if (m.role !== 'assistant') return 'idle'
  const live = isActive(i)
  if (m.speaking) return 'speaking'
  if (!m.content && m.tools.length) return live ? 'tooling' : 'done'
  if (!m.content) return live ? 'thinking' : 'done'
  return 'done'
}

function statusText(m, i) {
  const p = phaseOf(m, i)
  if (p === 'tooling') return '正在调用 ' + toolLabel(m.tools[m.tools.length - 1]?.name || '工具')
  if (p === 'speaking') return '正在回答'
  return '正在思考'
}

function isLastLiveTool(m, i, ti) {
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
  messages.value = []
  expandedThinking.value = {}
  try { await api.clearChatHistory() } catch (e) { /* 忽略 */ }
}

onMounted(init)
onUnmounted(() => clearTimeout(speakTimer))
</script>

<template>
  <div class="chat">
    <header class="chat-hd">
      <div class="hd-left">
        <span class="live" :class="{ on: connected }"></span>
        <div class="hd-tx">
          <h1>对话</h1>
          <p>用自然语言查图鉴、算伤害、看打击面</p>
        </div>
      </div>
      <div class="hd-right">
        <span class="state">{{ status }}</span>
        <div class="model">
          <AppIcon name="agent" :size="14" />
          <select v-model="model">
            <option v-for="m in models" :key="m.name" :value="m.name">{{ m.name }}</option>
            <option v-if="!models.length" value="">无可用模型</option>
          </select>
        </div>
        <button class="btn sm" @click="clear" :disabled="!messages.length">
          <AppIcon name="refresh" :size="13" /> 新对话
        </button>
      </div>
    </header>

    <div ref="scrollRef" class="stream">
      <div class="stream-inner">
        <div v-if="!messages.length" class="hello">
          <div class="hello-mark">
            <span class="hm-glow"></span>
            <AppIcon name="spark" :size="30" />
          </div>
          <h2>今天想查点什么？</h2>
          <p>我会自动翻图鉴、算数值、比配置，答案里尽量只给你有用的部分。</p>
          <div class="quick">
            <button v-for="q in QUICK" :key="q.label" class="qcard" :style="{ '--tone': q.tone }" @click="quickSend(q)">
              <span class="q-ic"><AppIcon :name="q.icon" :size="17" /></span>
              <b>{{ q.label }}</b>
              <small>{{ q.text }}</small>
            </button>
          </div>
        </div>

        <div v-for="(m, i) in messages" :key="i" class="msg" :class="m.role">
          <template v-if="m.role === 'assistant'">
            <div class="who">
              <span class="avatar" :class="phaseOf(m, i)">
                <span class="ring"></span>
                <AppIcon name="spark" :size="17" />
              </span>
            </div>
            <div class="body">
              <div v-if="m.thinking" class="think">
                <button class="think-tg" @click="toggleThinking(i)">
                  <AppIcon :name="expandedThinking[i] ? 'chev-down' : 'chev-right'" :size="12" />
                  <span v-if="!m.content && isActive(i)">{{ statusText(m, i) }}</span>
                  <span v-else>查看推理过程</span>
                </button>
                <div v-if="expandedThinking[i]" class="think-body">{{ m.thinking }}</div>
              </div>

              <div v-if="m.tools.length" class="tools">
                <div v-for="(t, ti) in m.tools" :key="'t' + ti" class="tool-row">
                  <button
                    class="tool-chip"
                    :class="{ live: isLastLiveTool(m, i, ti), bad: t.done && t.ok === false, open: expandedTools['t' + i + '-' + ti] }"
                    @click="t.preview && toggleTool('t' + i + '-' + ti)"
                  >
                    <span v-if="isLastLiveTool(m, i, ti)" class="spinner tiny"></span>
                    <AppIcon v-else :name="t.ok === false ? 'close' : 'check'" :size="12" />
                    {{ toolLabel(t.name) }}
                    <AppIcon v-if="t.preview" :name="expandedTools['t' + i + '-' + ti] ? 'chev-down' : 'chev-right'" :size="11" />
                  </button>
                  <div v-if="t.preview && expandedTools['t' + i + '-' + ti]" class="tool-preview">{{ t.preview }}</div>
                </div>
              </div>

              <div
                v-if="m.content"
                class="bubble md"
                :class="{ streaming: m.speaking }"
                v-html="renderMarkdown(m.content)"
              ></div>
              <div v-else class="bubble waiting">
                <span class="dots"><i></i><i></i><i></i></span>
                <span class="st">{{ statusText(m, i) }}</span>
              </div>
            </div>
          </template>

          <template v-else>
            <div class="bubble me">{{ m.content }}</div>
          </template>
        </div>
      </div>
    </div>

    <div class="composer">
      <div class="composer-inner">
        <div class="box" :class="{ busy: sending }">
          <input
            v-model="input"
            placeholder="例如：爽朗烈咬陆鲨大概能快过谁？"
            @keyup.enter="send"
            :disabled="sending"
          />
          <button v-if="sending" class="send stop" @click="stop" title="停止生成">
            <AppIcon name="close" :size="16" />
          </button>
          <button v-else class="send" @click="send" :disabled="!input.trim()" title="发送 (Enter)">
            <AppIcon name="send" :size="17" />
          </button>
        </div>
        <div class="hint">Enter 发送 · 结果基于本机图鉴与冠军环境数据</div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.chat { display: flex; flex-direction: column; height: 100%; min-height: 0; }

/* ---------- 头部 ---------- */
.chat-hd {
  display: flex; align-items: center; gap: 14px; flex-wrap: wrap;
  padding: 16px 26px; border-bottom: 1px solid var(--line);
  background: rgba(255,255,255,.62); backdrop-filter: blur(8px);
}
.hd-left { display: flex; align-items: center; gap: 11px; }
.live {
  width: 8px; height: 8px; border-radius: 50%; background: var(--ink-4);
  box-shadow: 0 0 0 4px rgba(24,20,15,.05);
}
.live.on { background: #3f9a63; box-shadow: 0 0 0 4px rgba(63,154,99,.14); }
.hd-tx h1 { font-size: 17px; letter-spacing: -.01em; }
.hd-tx p { margin: 1px 0 0; font-size: 11.5px; color: var(--ink-3); }
.hd-right { margin-left: auto; display: flex; align-items: center; gap: 9px; }
.state { font-size: 11.5px; color: var(--ink-3); }
.model {
  display: flex; align-items: center; gap: 7px; padding-left: 10px;
  background: var(--card); border: 1px solid var(--line-2); border-radius: 10px;
  color: var(--ink-3);
}
.model select { border: 0; background: transparent; height: 32px; padding: 0 26px 0 0; font-size: 12.5px; }
.model select:focus { box-shadow: none; border: 0; }

/* ---------- 消息流 ---------- */
.stream { flex: 1; overflow-y: auto; min-height: 0; }
.stream-inner { max-width: 880px; margin: 0 auto; padding: 26px 26px 8px; }

.hello { text-align: center; padding: 34px 0 10px; animation: fade-up .4s ease both; }
.hello-mark {
  position: relative; width: 66px; height: 66px; margin: 0 auto 18px;
  border-radius: 20px; display: flex; align-items: center; justify-content: center;
  background: linear-gradient(150deg, #d4553a, #a8361f); color: #fff;
  box-shadow: 0 12px 26px -14px rgba(200,69,47,.9), inset 0 1px 0 rgba(255,255,255,.3);
}
.hm-glow {
  position: absolute; inset: -18px; border-radius: 50%;
  background: radial-gradient(circle, rgba(200,69,47,.22), transparent 65%);
  z-index: -1;
}
.hello h2 { font-size: 21px; letter-spacing: -.02em; }
.hello p { margin: 7px auto 0; max-width: 460px; font-size: 13px; color: var(--ink-3); }

.quick { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; margin-top: 26px; text-align: left; }
.qcard {
  display: grid; grid-template-columns: 34px 1fr; grid-template-rows: auto auto;
  gap: 2px 11px; align-items: center; cursor: pointer;
  padding: 12px 14px; border-radius: 14px; text-align: left;
  border: 1px solid var(--line);
  background: linear-gradient(150deg, color-mix(in srgb, var(--tone) 9%, #fff), var(--card) 62%);
  box-shadow: var(--sh-1); transition: transform .16s, box-shadow .18s, border-color .18s;
}
.qcard:hover { transform: translateY(-2px); border-color: var(--tone); box-shadow: 0 14px 26px -18px var(--tone); }
.q-ic {
  grid-row: span 2; width: 34px; height: 34px; border-radius: 10px;
  display: flex; align-items: center; justify-content: center;
  background: color-mix(in srgb, var(--tone) 13%, #fff); color: var(--tone);
}
.qcard b { font-size: 13.5px; }
.qcard small { font-size: 11.5px; color: var(--ink-3); line-height: 1.35; }

/* ---------- 单条消息 ---------- */
.msg { display: flex; gap: 11px; margin-top: 20px; animation: fade-up .3s ease both; }
.msg.assistant { align-items: flex-start; }
.msg.user { justify-content: flex-end; }
.who { flex: none; }
.avatar {
  position: relative; width: 34px; height: 34px; border-radius: 11px;
  display: flex; align-items: center; justify-content: center; color: #fff;
  background: linear-gradient(150deg, #4a423a, #26211c);
  box-shadow: var(--sh-1);
}
.avatar .ring { position: absolute; inset: -4px; border-radius: 14px; border: 2px solid transparent; }
.avatar.thinking .ring { border-color: rgba(200,69,47,.18); border-top-color: var(--brand); animation: spin 1.1s linear infinite; }
.avatar.thinking { animation: breathe 2.4s ease-in-out infinite; }
.avatar.tooling .ring { border-color: rgba(63,154,99,.18); border-top-color: #3f9a63; animation: spin .8s linear infinite reverse; }
.avatar.speaking .ring { border-color: rgba(200,69,47,.35); animation: glow 1.2s ease-in-out infinite; }
@keyframes breathe { 0%,100% { transform: scale(1); } 50% { transform: scale(1.06); } }
@keyframes glow { 0%,100% { box-shadow: 0 0 0 0 rgba(200,69,47,0); } 50% { box-shadow: 0 0 12px 1px rgba(200,69,47,.35); } }

.body { min-width: 0; max-width: 76%; display: flex; flex-direction: column; align-items: flex-start; gap: 7px; }

.bubble {
  padding: 11px 15px; border-radius: 4px 14px 14px 14px; line-height: 1.68;
  font-size: 14px; white-space: pre-wrap; word-break: break-word;
  background: var(--card); border: 1px solid var(--line); box-shadow: var(--sh-1);
  animation: fade-up .28s ease both;
}
.bubble.me {
  border-radius: 14px 4px 14px 14px; max-width: 76%;
  background: linear-gradient(140deg, #2c251d, #1b1713);
  color: #f2ebdf; border-color: #17130f;
  box-shadow: 0 10px 24px -16px rgba(24,20,15,.9);
}
.bubble.streaming::after {
  content: "▍"; margin-left: 2px; color: var(--brand);
  animation: blink 1s steps(2) infinite;
}
@keyframes blink { 0%,49% { opacity: 1; } 50%,100% { opacity: 0; } }

/* ---------- Markdown 正文 ---------- */
.bubble.md { white-space: normal; }
.md > :first-child { margin-top: 0; }
.md > :last-child { margin-bottom: 0; }
.md p { margin: .5em 0; }
.md :is(h1, h2, h3, h4, h5) { margin: .9em 0 .45em; line-height: 1.35; letter-spacing: -.01em; }
.md h1 { font-size: 1.3em; }
.md h2 { font-size: 1.18em; }
.md h3 { font-size: 1.07em; }
.md h4, .md h5 { font-size: 1em; }
.md :is(ul, ol) { margin: .5em 0; padding-left: 1.35em; }
.md li { margin: .22em 0; }
.md li::marker { color: var(--brand); }
.md strong { font-weight: 700; }
.md em { font-style: italic; }
.md hr { border: 0; border-top: 1px solid var(--line); margin: .9em 0; }
.md a { color: var(--brand); text-decoration: underline; text-underline-offset: 2px; }
.md blockquote {
  margin: .55em 0; padding: .1em .9em; border-left: 3px solid var(--brand);
  background: var(--card-2); border-radius: 0 8px 8px 0; color: var(--ink-2);
}
.md blockquote > :first-child { margin-top: .4em; }
.md blockquote > :last-child { margin-bottom: .4em; }
.md code {
  font-family: ui-monospace, SFMono-Regular, Consolas, Menlo, monospace;
  font-size: .9em; background: rgba(24,20,15,.07);
  padding: .13em .4em; border-radius: 5px; word-break: break-word;
}
.md pre {
  margin: .6em 0; padding: 11px 13px; border-radius: 10px; overflow-x: auto;
  background: #26211c; border: 1px solid #17130f;
  box-shadow: inset 0 1px 0 rgba(255,255,255,.04);
}
.md pre code { display: block; background: transparent; padding: 0; color: #f2ebdf; font-size: 12.5px; line-height: 1.6; }
.md table { display: block; overflow-x: auto; border-collapse: collapse; margin: .6em 0; font-size: .95em; }
.md :is(th, td) { border: 1px solid var(--line-2); padding: 5px 11px; text-align: left; white-space: nowrap; }
.md th { background: var(--card-2); font-weight: 700; }
.md tbody tr:nth-child(even) { background: rgba(24,20,15,.025); }
.md img { max-width: 100%; border-radius: 8px; }

.bubble.waiting { display: inline-flex; align-items: center; gap: 10px; }
.dots { display: inline-flex; gap: 4px; }
.dots i {
  width: 6px; height: 6px; border-radius: 50%; background: var(--brand);
  animation: dot 1.2s ease-in-out infinite;
}
.dots i:nth-child(2) { animation-delay: .15s; }
.dots i:nth-child(3) { animation-delay: .3s; }
@keyframes dot { 0%,60%,100% { transform: translateY(0); opacity: .4; } 30% { transform: translateY(-5px); opacity: 1; } }
.st { font-size: 12.5px; color: var(--ink-3); }

/* ---------- 推理 / 工具 ---------- */
.think { width: 100%; }
.think-tg {
  display: inline-flex; align-items: center; gap: 6px; cursor: pointer;
  border: 1px dashed var(--line-2); background: var(--card-2); color: var(--ink-3);
  border-radius: 9px; padding: 4px 11px; font-size: 11.5px; font-weight: 650;
}
.think-tg:hover { color: var(--brand); border-color: var(--brand); }
.think-body {
  margin-top: 7px; padding: 11px 13px; border-radius: 11px;
  background: var(--card-2); border: 1px solid var(--line); border-left: 3px solid var(--line-2);
  font-size: 12.5px; color: var(--ink-2); line-height: 1.65;
  white-space: pre-wrap; word-break: break-word; max-height: 320px; overflow-y: auto;
}
.tools { display: flex; flex-direction: column; gap: 5px; align-items: flex-start; }
.tool-row { display: flex; flex-direction: column; gap: 4px; align-items: flex-start; }
.tool-chip { cursor: default; }
.tool-chip:has(svg:last-child) { cursor: pointer; }
.tool-chip.bad { background: var(--bad-soft); color: var(--bad); border-color: rgba(192,57,43,.24); }
.tool-preview {
  margin-left: 8px; padding: 7px 11px; max-width: 560px;
  border-left: 2px solid var(--line-2); background: var(--card-2);
  border-radius: 0 8px 8px 0; font-size: 11.5px; line-height: 1.55;
  color: var(--ink-2); white-space: pre-wrap; word-break: break-word;
}
.tool-chip {
  display: inline-flex; align-items: center; gap: 6px;
  padding: 4px 11px; border-radius: 99px; font-size: 11.5px; font-weight: 650;
  background: var(--ok-soft); color: var(--ok); border: 1px solid rgba(47,125,79,.22);
}
.tool-chip.live { background: var(--gold-soft); color: var(--warn); border-color: rgba(181,118,26,.28); }
.spinner.tiny { width: 11px; height: 11px; border-width: 2px; border-top-color: var(--warn); border-color: rgba(181,118,26,.25); border-top-color: currentColor; }

/* ---------- 输入区 ---------- */
.composer {
  border-top: 1px solid var(--line);
  background: rgba(255,255,255,.7); backdrop-filter: blur(10px);
  padding: 13px 26px 15px;
}
.composer-inner { max-width: 880px; margin: 0 auto; }
.box {
  display: flex; align-items: center; gap: 9px; padding: 6px 6px 6px 16px;
  background: var(--card); border: 1px solid var(--line-2); border-radius: 15px;
  box-shadow: var(--sh-2); transition: border-color .16s, box-shadow .16s;
}
.box:focus-within { border-color: var(--brand); box-shadow: 0 0 0 3px rgba(200,69,47,.13), var(--sh-2); }
.box input {
  flex: 1; border: 0; background: transparent; padding: 8px 0; font-size: 14.5px;
  outline: none; box-shadow: none;
}
.box input:focus { box-shadow: none; }
.send {
  flex: none; width: 38px; height: 38px; border-radius: 11px; cursor: pointer;
  display: flex; align-items: center; justify-content: center; border: 0;
  background: linear-gradient(150deg, #d4553a, #a8361f); color: #fff;
  box-shadow: 0 6px 14px -8px rgba(200,69,47,.9); transition: transform .14s, opacity .14s;
}
.send:hover { transform: translateY(-1px); }
.send:disabled { opacity: .4; cursor: not-allowed; transform: none; box-shadow: none; }
.send.stop { background: var(--card); color: var(--bad); border: 1px solid var(--line-2); box-shadow: var(--sh-1); }
.hint { margin-top: 7px; text-align: center; font-size: 11px; color: var(--ink-4); }

@media (max-width: 720px) {
  .chat-hd, .composer { padding-left: 14px; padding-right: 14px; }
  .stream-inner { padding: 18px 14px 6px; }
  .quick { grid-template-columns: 1fr; }
  .body, .bubble.me { max-width: 88%; }
  .state { display: none; }
}
</style>
