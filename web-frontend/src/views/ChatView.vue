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

const quickQueries = [
  { label: '⚡ 谁速度最快', text: '速度种族值最高的宝可梦是哪些？' },
  { label: '🆚 电系打水系', text: '计算：皮卡丘(25) 用十万伏特(85) 打 喷火龙(6)，50级伤害多少？' },
  { label: '🔥 喷火龙资料', text: '喷火龙的种族值和能学的强力招式？' },
  { label: '💧 水系克制谁', text: '水系攻击打哪些属性效果拔群？' },
]

async function init() {
  try {
    const history = await api.getChatHistory()
    messages.value = history || []
    messages.value.forEach((m, i) => { expandedThinking.value[i] = false })
    const m = await api.chatModels()
    models.value = m
    if (m.length) model.value = m[0].name
    const s = await api.chatStatus()
    status.value = s.available ? '已连接' : 'Ollama 未运行'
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

  const assistant = { role: 'assistant', content: '', thinking: '', tools: [] }
  messages.value.push(assistant)
  const idx = messages.value.length - 1
  expandedThinking.value[idx] = true
  scrollToBottom()

  try {
    await api.chatStream(
      messages.value.filter(m => m.content).slice(0, -1),
      model.value,
      (ev) => {
        if (ev.type === 'thinking') assistant.thinking += ev.text
        else if (ev.type === 'content') assistant.content += ev.text
        else if (ev.type === 'tool') assistant.tools.push({ name: ev.name, args: ev.args })
        else if (ev.type === 'clear_content') assistant.content = ''
        scrollToBottom()
      }
    )
  } catch (e) {
    assistant.content += '\n[错误] ' + e.message
  } finally {
    sending.value = false
    await persist()
    scrollToBottom()
  }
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

      <div v-for="(m, i) in messages" :key="i" class="msg" :class="m.role">
        <div v-if="m.role === 'assistant' && m.thinking" class="thinking-wrap">
          <button class="thinking-toggle" @click="toggleThinking(i)">
            <span class="chevron" :class="{ open: expandedThinking[i] }">▸</span>
            <span v-if="m.thinking && !m.content">🤔 思考中...</span>
            <span v-else>💭 已思考</span>
          </button>
          <div v-if="expandedThinking[i]" class="thinking-body">{{ m.thinking }}</div>
        </div>

        <!-- 工具调用过程 -->
        <div v-for="(t, ti) in m.tools" :key="'t'+ti" class="tool-call">
          🔍 {{ t.name }} {{ JSON.stringify(t.args) }}
        </div>

        <div class="bubble">{{ m.content || '...' }}</div>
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
.msg.assistant { align-items: flex-start; }
.bubble {
  max-width: 72%; padding: 10px 14px; border-radius: 12px; line-height: 1.6;
  white-space: pre-wrap; word-break: break-word;
}
.msg.user .bubble { background: #3b6fe0; color: #fff; border-bottom-right-radius: 4px; }
.msg.assistant .bubble { background: #fff; border: 1px solid #e5e7eb; border-bottom-left-radius: 4px; }
.thinking-wrap { max-width: 72%; margin-bottom: 6px; }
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
  max-width: 72%; margin-bottom: 4px; padding: 4px 10px;
  background: #ecfdf5; color: #059669; border: 1px solid #a7f3d0;
  border-radius: 6px; font-size: 12px; font-family: monospace;
  overflow: hidden; text-overflow: ellipsis; white-space: nowrap;
}
.input-bar {
  display: flex; gap: 8px; padding: 12px 16px; background: #fff; border-top: 1px solid #e5e7eb;
}
.input-bar input { flex: 1; padding: 10px 14px; border: 1px solid #d1d5db; border-radius: 8px; }
.input-bar button { padding: 10px 18px; border: 1px solid #d1d5db; border-radius: 8px; background: #fff; cursor: pointer; }
.input-bar button[disabled] { opacity: 0.5; cursor: not-allowed; }
</style>
