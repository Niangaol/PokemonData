<script setup>
import { ref, computed, onMounted } from 'vue'
import { api } from '../api'
import AppIcon from '../components/AppIcon.vue'

defineEmits(['select'])

const status = ref('')
const dataStatus = ref('')
const dataOk = ref(false)
const count = ref(0)
const sourceSha = ref('')
const lastUpdated = ref('')
const coverageCache = ref(0)

const updateStages = ref([])
const updating = ref(false)

const aiKey = ref('')
const aiBaseUrl = ref('')
const aiModel = ref('')
const aiHasSavedKey = ref(false)
const aiSaving = ref(false)
const aiMsg = ref('')
const serviceLine = ref('未配置')

async function loadStatus() {
  try {
    const s = await api.status()
    count.value = s.pokemonCount || 0
    sourceSha.value = s.sourceSha || ''
    lastUpdated.value = s.lastUpdated || ''
    coverageCache.value = s.coverageCacheCount || 0
    aiHasSavedKey.value = !!s.aiKeyConfigured
    dataStatus.value = `已导入 ${count.value} 只宝可梦`
    dataOk.value = true
    serviceLine.value = s.aiKeyConfigured
      ? (s.aiModel || 'step-3.7-flash') + (s.aiBaseUrl ? ' @ ' + s.aiBaseUrl : '')
      : '未配置 API Key'
  } catch (e) {
    dataStatus.value = '状态获取失败'
    dataOk.value = false
    serviceLine.value = '服务未连接'
  }
}

async function loadAiConfig() {
  try {
    const c = await api.getAiConfig()
    aiBaseUrl.value = c.baseUrl || ''
    aiModel.value = c.model || ''
    aiHasSavedKey.value = !!c.hasKey
  } catch { /* keep current values */ }
}

async function saveAi() {
  aiSaving.value = true
  aiMsg.value = ''
  try {
    await api.saveAiConfig({ apiKey: aiKey.value, baseUrl: aiBaseUrl.value, model: aiModel.value })
    if (aiKey.value) aiKey.value = ''
    await loadAiConfig()
    await loadStatus()
    aiMsg.value = '已保存，AI 助手立即生效'
  } catch (e) {
    aiMsg.value = '保存失败：' + e.message
  } finally {
    aiSaving.value = false
  }
}

async function importData() {
  status.value = '导入中…'
  try {
    const r = await api.importData()
    status.value = r.imported ? '导入完成' : '数据已是最新'
    await loadStatus()
  } catch (e) {
    status.value = '导入失败：' + e.message
  }
}

async function updateAll(skipDownload = false) {
  updating.value = true
  updateStages.value = [{ stage: '...', ok: true, message: skipDownload ? '重算派生数据…' : '检查远端更新并下载…' }]
  try {
    const r = await api.updateAll(skipDownload)
    updateStages.value = r.stages || []
  } catch (e) {
    updateStages.value = [{ stage: 'error', ok: false, message: '更新失败：' + e.message }]
  } finally {
    updating.value = false
    await loadStatus()
  }
}

const stageLabel = { download: '数据集', import: '导入', derive: '派生数据' }
const statusBad = computed(() => status.value.includes('失败'))
const aiMsgBad = computed(() => aiMsg.value.includes('失败'))
const shortSha = computed(() => sourceSha.value ? sourceSha.value.slice(0, 10) : '—')
const lastUpdatedLabel = computed(() => {
  if (!lastUpdated.value) return '—'
  const d = new Date(lastUpdated.value)
  if (isNaN(d)) return lastUpdated.value
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')} ${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`
})

onMounted(() => { loadStatus(); loadAiConfig() })
</script>

<template>
  <div class="settings page">
    <header class="page-head">
      <div class="ph-tx">
        <h1 class="page-title">设置</h1>
        <p class="page-sub">本机自托管 · 图鉴数据与模型配置</p>
      </div>
      <div class="page-actions">
        <span class="status-pill" :class="{ bad: !dataOk }">
          <i></i>
          {{ dataStatus || '正在检查服务' }}
        </span>
      </div>
    </header>

    <div class="settings-grid">
      <div class="settings-main">
        <section class="panel">
          <div class="panel-hd"><span class="dot"></span>本地图鉴<span class="hd-note">DATA / LOCAL</span></div>
          <div class="panel-bd">
            <div class="kv-grid">
              <div class="kv-cell">
                <span class="data-label">宝可梦数量</span>
                <b class="num">{{ count }}</b>
              </div>
              <div class="kv-cell">
                <span class="data-label">数据源 SHA</span>
                <b class="num kv-sha">{{ shortSha }}</b>
              </div>
              <div class="kv-cell">
                <span class="data-label">最后更新</span>
                <b class="num kv-date">{{ lastUpdatedLabel }}</b>
              </div>
              <div class="kv-cell">
                <span class="data-label">打击面缓存</span>
                <b class="num">{{ coverageCache }}<small> 条</small></b>
              </div>
            </div>
            <div class="actions">
              <button class="btn" @click="importData">
                <AppIcon name="refresh" :size="14" /> 重新导入本地数据
              </button>
              <span v-if="status" class="msg" :class="{ bad: statusBad }">{{ status }}</span>
            </div>
          </div>
        </section>

        <section class="panel">
          <div class="panel-hd"><span class="dot gold"></span>数据更新<span class="hd-note">SYNC / UPSTREAM</span></div>
          <div class="panel-bd">
            <p class="hint">
              从 GitHub 数据集检查更新 → 下载替换 → 重新导入 → 重算相克矩阵 → 清空打击面缓存。
              任一步失败会自动回滚，现有数据不受影响。
            </p>
            <div class="actions">
              <button class="btn primary" :disabled="updating" @click="updateAll(false)">
                <span v-if="updating" class="spinner tiny"></span>
                <AppIcon v-else name="refresh" :size="14" />
                {{ updating ? '更新中，请耐心等待…' : '一键更新全部数据' }}
              </button>
              <button class="btn" :disabled="updating" @click="updateAll(true)">仅重算派生数据</button>
            </div>

            <ol v-if="updateStages.length" class="timeline">
              <li v-for="(s, i) in updateStages" :key="i" :class="s.ok ? 'ok' : 'bad'">
                <span class="tl-index num">{{ String(i + 1).padStart(2, '0') }}</span>
                <span class="tl-dot"><AppIcon :name="s.ok ? 'check' : 'close'" :size="9" :stroke="3.2" /></span>
                <p><b>{{ stageLabel[s.stage] || s.stage }}</b>{{ s.message }}</p>
              </li>
            </ol>
          </div>
        </section>
      </div>

      <div class="settings-side">
        <section class="panel">
          <div class="panel-hd"><span class="dot signal"></span>AI 助手<span class="hd-note">MODEL / OPENAI</span></div>
          <div class="panel-bd">
            <div class="service-line">
              <span class="data-label">当前服务</span>
              <b>{{ serviceLine }}</b>
            </div>
            <p class="hint">走 OpenAI 兼容的 function calling 协议。保存后立即生效，无需重启服务。</p>

            <div class="ai-form">
              <label class="field">
                <span>API Key {{ aiHasSavedKey ? '（已保存，留空不修改）' : '' }}</span>
                <input v-model="aiKey" type="password" autocomplete="off" placeholder="在模型服务商控制台获取" />
              </label>
              <label class="field">
                <span>模型（可选，默认 step-3.7-flash）</span>
                <input v-model="aiModel" type="text" placeholder="step-3.7-flash" />
              </label>
              <label class="field">
                <span>接口地址（可选）</span>
                <input v-model="aiBaseUrl" type="text" placeholder="https://api.stepfun.com/step_plan/v1" />
              </label>
            </div>

            <div class="actions">
              <button class="btn primary" :disabled="aiSaving" @click="saveAi">
                <span v-if="aiSaving" class="spinner tiny"></span>
                <AppIcon v-else name="check" :size="14" />
                {{ aiSaving ? '保存中…' : '保存 AI 配置' }}
              </button>
            </div>
            <p v-if="aiMsg" class="msg" :class="{ bad: aiMsgBad }">{{ aiMsg }}</p>
            <p class="hint foot-note">
              API Key 以明文保存在本机 SQLite。服务只监听本机地址，请勿将端口暴露到局域网或公网。
            </p>
          </div>
        </section>

        <section class="panel">
          <div class="panel-hd"><span class="dot data"></span>服务状态<span class="hd-note">RUNTIME</span></div>
          <div class="panel-bd">
            <ul class="service-list">
              <li>
                <span class="svc-name"><AppIcon name="database" :size="14" />本地数据服务</span>
                <span class="svc-val" :class="dataOk ? 'ok' : 'bad'">{{ dataOk ? '运行中' : '未连接' }}</span>
              </li>
              <li>
                <span class="svc-name"><AppIcon name="book" :size="14" />图鉴记录</span>
                <span class="svc-val num">{{ count }} 只</span>
              </li>
              <li>
                <span class="svc-name"><AppIcon name="agent" :size="14" />AI 模型</span>
                <span class="svc-val" :class="aiHasSavedKey ? 'ok' : ''">{{ aiHasSavedKey ? '已配置' : '未配置' }}</span>
              </li>
              <li>
                <span class="svc-name"><AppIcon name="layers" :size="14" />前端接口基址</span>
                <span class="svc-val mono">{{ api.base || '同源 /api' }}</span>
              </li>
            </ul>
          </div>
        </section>
      </div>
    </div>
  </div>
</template>

<style scoped>
.status-pill {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  padding: 6px 12px;
  border: 1px solid var(--line);
  background: var(--surface);
  font-size: 11.5px;
  font-weight: 650;
  color: var(--ink-2);
}
.status-pill i {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: var(--ok);
  box-shadow: 0 0 0 3px var(--ok-soft);
}
.status-pill.bad i { background: var(--bad); box-shadow: 0 0 0 3px var(--bad-soft); }

.settings-grid {
  display: grid;
  grid-template-columns: minmax(0, 1.3fr) minmax(330px, .85fr);
  gap: 14px;
  align-items: start;
}
.settings-main, .settings-side { display: flex; flex-direction: column; gap: 14px; }
.panel-bd { padding: 16px; }

.kv-grid {
  display: grid;
  grid-template-columns: repeat(4, 1fr);
  gap: 1px;
  border: 1px solid var(--line);
  background: var(--line);
  margin-bottom: 15px;
}
.kv-cell {
  display: flex;
  flex-direction: column;
  gap: 4px;
  padding: 11px 12px;
  background: var(--surface);
  min-width: 0;
}
.kv-cell b {
  font-family: var(--font-disp);
  font-size: 23px;
  font-weight: 700;
  line-height: 1.1;
  color: var(--ink);
}
.kv-cell b small { font-family: var(--font-mono); font-size: 9px; color: var(--ink-3); font-weight: 500; }
.kv-sha { font-size: 14px !important; letter-spacing: .02em; }
.kv-date { font-size: 12px !important; line-height: 1.5 !important; }

.hint { font-size: 12px; line-height: 1.65; color: var(--ink-3); }
.panel-bd > .hint { margin-bottom: 13px; }
.actions { display: flex; align-items: center; gap: 9px; flex-wrap: wrap; }
.msg { font-size: 11.5px; color: var(--ink-3); margin-top: 9px; }
.msg.bad { color: var(--bad); }

/* timeline */
.timeline { list-style: none; margin: 16px 0 0; padding: 0; border-top: 1px solid var(--line); }
.timeline li {
  position: relative;
  display: grid;
  grid-template-columns: 26px 18px minmax(0, 1fr);
  align-items: start;
  gap: 8px;
  padding: 9px 0;
  border-bottom: 1px solid var(--line);
}
.timeline li:last-child { border-bottom: 0; }
.tl-index { font-family: var(--font-mono); font-size: 9px; color: var(--ink-4); padding-top: 1px; }
.tl-dot {
  width: 16px;
  height: 16px;
  display: flex;
  align-items: center;
  justify-content: center;
  color: #fff;
}
.timeline li.ok .tl-dot { background: var(--ok); }
.timeline li.bad .tl-dot { background: var(--bad); }
.timeline p { font-size: 12px; line-height: 1.55; color: var(--ink-2); }
.timeline p b { margin-right: 7px; font-weight: 800; }
.timeline li.ok p b { color: var(--ok); }
.timeline li.bad p b { color: var(--bad); }

/* AI */
.service-line { display: flex; flex-direction: column; gap: 3px; margin-bottom: 9px; }
.service-line b { font-size: 12.5px; font-weight: 700; color: var(--ink); word-break: break-all; }
.ai-form { display: flex; flex-direction: column; gap: 10px; margin: 13px 0; }
.field { display: flex; flex-direction: column; gap: 4px; }
.field > span { font-family: var(--font-mono); font-size: 9px; font-weight: 600; color: var(--ink-3); }
.field input { width: 100%; height: 36px; }
.foot-note { margin-top: 12px; padding-top: 11px; border-top: 1px solid var(--line); font-size: 10.5px; }

/* runtime */
.service-list { list-style: none; margin: 0; padding: 0; }
.service-list li {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
  padding: 8px 0;
  border-bottom: 1px solid var(--line);
}
.service-list li:last-child { border-bottom: 0; }
.svc-name { display: inline-flex; align-items: center; gap: 7px; font-size: 11.5px; color: var(--ink-2); }
.svc-val { font-size: 11px; font-weight: 700; color: var(--ink-3); }
.svc-val.ok { color: var(--ok); }
.svc-val.bad { color: var(--bad); }
.svc-val.mono { font-family: var(--font-mono); font-size: 9.5px; font-weight: 500; max-width: 190px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }

@media (max-width: 1100px) {
  .settings-grid { grid-template-columns: minmax(0, 1fr) minmax(300px, .9fr); }
  .kv-grid { grid-template-columns: 1fr 1fr; }
}
@media (max-width: 860px) {
  .settings-grid { grid-template-columns: 1fr; }
  .kv-date { font-size: 11.5px !important; }
}
@media (max-width: 520px) {
  .kv-grid { grid-template-columns: 1fr 1fr; }
  .kv-cell b { font-size: 20px; }
}
</style>
