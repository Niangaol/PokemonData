<script setup>
import { ref, onMounted } from 'vue'
import { api } from '../api'

const messages = ref([])
const input = ref('')
const model = ref('')
const models = ref([])
const status = ref('未连接')
const sending = ref(false)
const scrollRef = ref(null)
const expandedThinking = ref({})
let speakTimer = null

const quickQueries = [
  { label: '⚡ 谁速度最快', text: '速度种族值最高的宝可梦是哪些？' },
  { label: '🆚 电系打水系', text: '计算：皮卡丘(25) 用十万伏特(85) 打 喷火龙(6)，50级伤害多少？' },
  { label: '🔥 喷火龙资料', text: '喷火龙的种族值和能学的强力招式？' },
  { label: '💧 水系克制谁', text: '水系攻击打哪些属性效果拔群？' },
]

async function init() {
  try {
    const history = await api.getChatHistory()
    // 若用户在历史载入前已经开始新对话，不覆盖正在进行的消息
    if (messages.value.length === 0) {
      messages.value = history || []
      messages.value.forEach((m, i) => { expandedThinking.value[i] = false })
    }
    const m = await api.chatModels()
    models.value = m
    if (m.length) model.value = m[0].name
    const s = await api.chatStatus()
    status.value = s.available ? '已连接' : '服务未连接'
    scrollToBottom()
  } catch (e) { status.value = '连接失败' }
}

async function persist() {
  try { await api.saveChatHistory(messages.value) } catch (e) {}
}

function toggleThinking(i) { expandedThinking.value[i] = !expandedThinking.value[i] }

function quickSend(q) {
  input.value = q
  send()
}

async function send() {
  const text = input.value.trim()
  if (!text || sending.value) return
  messages.value.push({ role: 'user', content: text })
  input.value = ''
  sending.value = true
  await persist()

  const assistant = { role: 'assistant', content: '', thinking: '', tools: [], speaking: false }
  messages.value.push(assistant)
  const idx = messages.value.length - 1
  expandedThinking.value[idx] = true
  scrollToBottom()

  try {
    await api.chatStream(
      // 先切掉末尾的 assistant 占位消息（content 为空），再过滤——
      // 反过来写会把用户最新提问一起裁掉，导致模型看不到问题
      messages.value.slice(0, -1).filter(m => m.content),
      model.value,
      (ev) => {
        if (ev.type === 'thinking') assistant.thinking += ev.text
        else if (ev.type === 'content') {
          assistant.content += ev.text
          // 有文字生成时：头像进入「说话」状态，停顿 700ms 自动回落
          assistant.speaking = true
          clearTimeout(speakTimer)
          speakTimer = setTimeout(() => { assistant.speaking = false }, 700)
        }
        else if (ev.type === 'tool') {
          assistant.tools.push({ name: ev.name, args: ev.args })
          assistant.speaking = false
          clearTimeout(speakTimer)
        }
        else if (ev.type === 'clear_content') assistant.content = ''
        scrollToBottom()
      }
    )
  } catch (e) {
    assistant.content += '\n[错误] ' + e.message
  } finally {
    // 不立即清 speaking：让 700ms 衰减定时器自然结束，
    // 保证短回答也能看到「正在回答」动画，而不是一帧即逝
    sending.value = false
    await persist()
    scrollToBottom()
  }
}

function isActive(i) { return sending.value && i === messages.value.length - 1 }

// 阶段：thinking 思考中 / tooling 调用工具 / speaking 正在回答 / done 完成
function phaseOf(m, i) {
  if (m.role !== 'assistant') return 'idle'
  const live = isActive(i)
  // speaking 标记带 700ms 自然衰减：回答（含一次性整块回答）呈现期内头像保持说话动画
  if (m.speaking) return 'speaking'
  if (!m.content && m.tools.length) return live ? 'tooling' : 'done'
  if (!m.content) return live ? 'thinking' : 'done'
  return 'done'
}

function statusText(m, i) {
  const p = phaseOf(m, i)
  if (p === 'tooling') return '正在调用 ' + (m.tools[m.tools.length - 1]?.name || '工具')
  if (p === 'speaking') return '正在回答'
  return '正在思考'
}

function isLastLiveTool(m, i, ti) {
  return isActive(i) && !m.content && ti === m.tools.length - 1
}

function scrollToBottom() {
  requestAnimationFrame(() => {
    if (scrollRef.value) scrollRef.value.scrollTop = scrollRef.value.scrollHeight
  })
}

async function clear() {
  messages.value = []
  expandedThinking.value = {}
  try { await api.clearChatHistory() } catch (e) {}
}

onMounted(init)
</script>

<template>
  <div class="chat-page">
    <div class="status-bar">
      <span class="dot" :class="{ online: status === '已连接' }"></span>
      <span>{{ status }}</span>
      <span class="agent-tag">🔍 查询 Agent</span>
      <select v-model="model" class="model-select">
        <option v-for="m in models" :key="m.name" :value="m.name">{{ m.name }}</option>
      </select>
    </div>

    <div ref="scrollRef" class="messages">
      <div v-if="messages.length === 0" class="empty">
        <div class="welcome">🔍 宝可梦快速查询助手</div>
        <div class="welcome-sub">直接提问，我会自动查图鉴、算伤害</div>
        <div class="chips">
          <button v-for="q in quickQueries" :key="q.label" @click="quickSend(q.text)">{{ q.label }}</button>
        </div>
      </div>

      <div v-for="(m, i) in messages" :key="i" class="msg" :class="[m.role]">
        <!-- 助手消息：头像 + 内容列 -->
        <template v-if="m.role === 'assistant'">
          <div class="ai-row">
            <div class="avatar" :class="phaseOf(m, i)">
              <span class="ring"></span>
              <span class="face base">🤖</span>
              <span class="face alt">😄</span>
            </div>
            <div class="ai-col">
              <div v-if="m.thinking" class="thinking-wrap">
                <button class="thinking-toggle" @click="toggleThinking(i)">
                  <span class="chevron" :class="{ open: expandedThinking[i] }">▸</span>
                  <span v-if="!m.content && isActive(i)" class="s-text">{{ statusText(m, i) }}</span>
                  <span v-else>💭 已思考</span>
                </button>
                <div v-if="expandedThinking[i]" class="thinking-body">{{ m.thinking }}</div>
              </div>

              <div v-for="(t, ti) in m.tools" :key="'t' + ti" class="tool-call">
                <span v-if="isLastLiveTool(m, i, ti)" class="spin"></span>
                <span v-else class="tool-done">✓</span>
                {{ t.name }}
              </div>

              <div v-if="m.content" class="bubble appear" :class="{ streaming: m.speaking }">{{ m.content }}</div>
              <div v-else class="bubble waiting">
                <span class="s-dots"><i></i><i></i><i></i></span>
                <span class="s-text">{{ statusText(m, i) }}</span>
              </div>
            </div>
          </div>
        </template>
        <template v-else>
          <div class="bubble">{{ m.content }}</div>
        </template>
      </div>
    </div>

    <div class="input-bar">
      <input v-model="input" placeholder="例如：皮卡丘能打赢喷火龙吗？" @keyup.enter="send" :disabled="sending" />
      <button @click="send" :disabled="sending || !model || !input.trim()">
        {{ sending ? '查询中...' : '发送' }}
      </button>
      <button @click="clear">清空</button>
    </div>
  </div>
</template>

<style scoped>
.chat-page { display: flex; flex-direction: column; height: 100%; }
.status-bar {
  display: flex; align-items: center; gap: 8px; padding: 10px 16px;
  background: #fff; border-bottom: 1px solid #e5e7eb; font-size: 13px; color: #6b7280;
}
.dot { width: 8px; height: 8px; border-radius: 50%; background: #9ca3af; }
.dot.online { background: #10b981; }
.agent-tag { background: #eef2ff; color: #3b6fe0; border-radius: 999px; padding: 2px 10px; font-size: 12px; font-weight: 600; }
.model-select { margin-left: auto; padding: 6px; border: 1px solid #d1d5db; border-radius: 6px; }
.messages { flex: 1; overflow-y: auto; padding: 16px; display: flex; flex-direction: column; gap: 10px; }
.empty { color: #9ca3af; text-align: center; margin-top: 40px; }
.welcome { font-size: 22px; font-weight: 700; color: #1f2430; margin-bottom: 6px; }
.welcome-sub { margin-bottom: 20px; }
.chips { display: flex; gap: 8px; justify-content: center; flex-wrap: wrap; }
.chips button {
  padding: 8px 16px; border: 1px solid #d1d5db; border-radius: 999px; background: #fff;
  cursor: pointer; font-size: 13px;
}
.chips button:hover { border-color: #3b6fe0; color: #3b6fe0; }

.msg { display: flex; flex-direction: column; }
.msg.user { align-items: flex-end; }

/* ---- 助手消息：头像行 ---- */
.ai-row { display: flex; gap: 10px; align-items: flex-start; }
.ai-col { display: flex; flex-direction: column; align-items: flex-start; max-width: 72%; min-width: 0; }

.avatar {
  position: relative; flex: none; width: 42px; height: 42px; border-radius: 50%;
  background: linear-gradient(135deg, #eef2ff, #fdf4ff);
  border: 1px solid #e5e7eb;
  display: flex; align-items: center; justify-content: center;
  font-size: 22px; user-select: none;
}
.avatar .face { line-height: 1; }
.avatar .face.alt { position: absolute; opacity: 0; }
.avatar .ring {
  position: absolute; inset: -4px; border-radius: 50%;
  border: 3px solid transparent; pointer-events: none;
}

/* 思考中：靛蓝光环旋转 + 头像呼吸 */
.avatar.thinking .ring { border-color: #e0e7ff; border-top-color: #6366f1; animation: ring-spin 1.1s linear infinite; }
.avatar.thinking { animation: breathe 2.2s ease-in-out infinite; }

/* 调用工具：绿色光环反转 + 轻微摆动 */
.avatar.tooling .ring { border-color: #d1fae5; border-top-color: #10b981; animation: ring-spin 0.8s linear infinite reverse; }
.avatar.tooling { animation: wiggle 0.9s ease-in-out infinite; }

/* 正在回答：蓝光环呼吸发亮 + 表情切换 + 小幅弹跳 */
.avatar.speaking .ring { border-color: #bfdbfe; animation: glow 1.1s ease-in-out infinite; }
.avatar.speaking .face.base { animation: face-swap-base 0.5s steps(2) infinite; }
.avatar.speaking .face.alt { animation: face-swap-alt 0.5s steps(2) infinite; }
.avatar.speaking { animation: talk-bounce 0.5s ease-in-out infinite; }

@keyframes ring-spin { to { transform: rotate(360deg); } }
@keyframes breathe { 0%, 100% { transform: scale(1); } 50% { transform: scale(1.06); } }
@keyframes wiggle { 0%, 100% { transform: rotate(-5deg); } 50% { transform: rotate(5deg); } }
@keyframes glow {
  0%, 100% { box-shadow: 0 0 0 0 rgba(59, 111, 224, 0); border-color: #bfdbfe; }
  50% { box-shadow: 0 0 10px 2px rgba(59, 111, 224, 0.35); border-color: #3b6fe0; }
}
@keyframes face-swap-base { 0%, 49% { opacity: 1; } 50%, 100% { opacity: 0; } }
@keyframes face-swap-alt { 0%, 49% { opacity: 0; } 50%, 100% { opacity: 1; } }
@keyframes talk-bounce { 0%, 100% { transform: translateY(0); } 50% { transform: translateY(-3px); } }

/* ---- 等待气泡：跳动圆点 + 流光文字 ---- */
.bubble {
  padding: 10px 14px; border-radius: 12px; line-height: 1.6;
  white-space: pre-wrap; word-break: break-word;
}
.msg.user .bubble { background: #3b6fe0; color: #fff; border-bottom-right-radius: 4px; }
.msg.assistant .bubble { background: #fff; border: 1px solid #e5e7eb; border-bottom-left-radius: 4px; }
.bubble.waiting { display: inline-flex; align-items: center; gap: 10px; }
.s-dots { display: inline-flex; gap: 4px; }
.s-dots i {
  width: 6px; height: 6px; border-radius: 50%; background: #6366f1;
  display: inline-block; animation: dot-bounce 1.2s ease-in-out infinite;
}
.s-dots i:nth-child(2) { animation-delay: 0.15s; }
.s-dots i:nth-child(3) { animation-delay: 0.3s; }
@keyframes dot-bounce {
  0%, 60%, 100% { transform: translateY(0); opacity: 0.45; }
  30% { transform: translateY(-5px); opacity: 1; }
}
.s-text {
  font-size: 13px; font-weight: 600;
  background: linear-gradient(90deg, #9ca3af 25%, #6366f1 50%, #9ca3af 75%);
  background-size: 200% 100%;
  -webkit-background-clip: text; background-clip: text; color: transparent;
  animation: shimmer 1.8s linear infinite;
}
@keyframes shimmer { to { background-position: -200% 0; } }

/* 正在生成的回答：末尾闪烁光标 */
.bubble.streaming::after {
  content: '▍'; color: #3b6fe0; margin-left: 2px;
  animation: cursor-blink 1s steps(2) infinite;
}
@keyframes cursor-blink { 0%, 49% { opacity: 1; } 50%, 100% { opacity: 0; } }

/* 回答气泡浮现：淡入 + 上滑 */
.bubble.appear { animation: bubble-in 0.35s cubic-bezier(0.22, 1, 0.36, 1); }
@keyframes bubble-in {
  from { opacity: 0; transform: translateY(8px) scale(0.98); }
  to { opacity: 1; transform: translateY(0) scale(1); }
}

/* ---- 思考折叠 / 工具调用 ---- */
.thinking-wrap { width: 100%; margin-bottom: 6px; }
.thinking-toggle {
  display: inline-flex; align-items: center; gap: 6px;
  border: 1px dashed #c7d2fe; background: #f5f7ff; color: #6366f1;
  border-radius: 8px; padding: 4px 12px; font-size: 12px; cursor: pointer;
}
.chevron { display: inline-block; transition: transform .15s; }
.chevron.open { transform: rotate(90deg); }
.thinking-body {
  margin-top: 6px; padding: 10px 12px; background: #f5f7ff;
  border: 1px solid #e0e7ff; border-radius: 8px; border-left: 3px solid #6366f1;
  font-size: 13px; color: #4b5563; line-height: 1.6;
  white-space: pre-wrap; word-break: break-word; max-height: 300px; overflow-y: auto;
}
.tool-call {
  display: inline-flex; align-items: center; gap: 6px;
  margin-bottom: 4px; padding: 4px 10px;
  background: #ecfdf5; color: #059669; border: 1px solid #a7f3d0;
  border-radius: 6px; font-size: 12px; font-family: monospace;
  overflow: hidden; text-overflow: ellipsis; white-space: nowrap;
}
.tool-done { color: #10b981; font-weight: 700; }
.spin {
  width: 10px; height: 10px; border-radius: 50%; flex: none;
  border: 2px solid #a7f3d0; border-top-color: #059669;
  animation: ring-spin 0.7s linear infinite;
}

/* 弱化动效偏好：关闭所有动画 */
@media (prefers-reduced-motion: reduce) {
  .avatar, .avatar .ring, .s-dots i, .s-text, .bubble.streaming::after, .spin, .bubble.appear {
    animation: none !important;
  }
}

.input-bar {
  display: flex; gap: 8px; padding: 12px 16px; background: #fff; border-top: 1px solid #e5e7eb;
}
.input-bar input { flex: 1; padding: 10px 14px; border: 1px solid #d1d5db; border-radius: 8px; }
.input-bar button { padding: 10px 18px; border: 1px solid #d1d5db; border-radius: 8px; background: #fff; cursor: pointer; }
.input-bar button[disabled] { opacity: 0.5; cursor: not-allowed; }
</style>
