<script setup>
import { ref, computed, onMounted } from 'vue'
import { api } from '../api'
import AppIcon from '../components/AppIcon.vue'

const status = ref('')
const dataStatus = ref('')
const serviceLine = ref('未配置')
const checkResult = ref('')

const updateStages = ref([])
const updating = ref(false)

const aiKey = ref('')
const aiBaseUrl = ref('')
const aiModel = ref('')
const aiHasSavedKey = ref(false)
const aiSaving = ref(false)
const aiMsg = ref('')

async function loadStatus() {
  try {
    const s = await api.status()
    dataStatus.value = `已导入 ${s.pokemonCount} 只宝可梦`
    aiHasSavedKey.value = !!s.aiKeyConfigured
    serviceLine.value = s.aiKeyConfigured
      ? (s.aiModel || 'step-3.7-flash') + (s.aiBaseUrl ? ' @ ' + s.aiBaseUrl : '')
      : '未配置 API Key'
  } catch (e) {
    dataStatus.value = '状态获取失败'
  }
}

async function loadAiConfig() {
  try {
    const c = await api.getAiConfig()
    aiBaseUrl.value = c.baseUrl || ''
    aiModel.value = c.model || ''
    aiHasSavedKey.value = !!c.hasKey
  } catch (e) { /* 忽略 */ }
}

async function saveAi() {
  aiSaving.value = true
  aiMsg.value = ''
  try {
    await api.saveAiConfig({
      apiKey: aiKey.value,           // 空串=清除；null 语义由后端区分，这里始终提交输入框内容
      baseUrl: aiBaseUrl.value,
      model: aiModel.value,
    })
    if (aiKey.value) aiKey.value = ''
    await loadAiConfig()
    aiMsg.value = '已保存，AI 助手立即生效'
  } catch (e) {
    aiMsg.value = '保存失败: ' + e.message
  } finally {
    aiSaving.value = false
  }
}

async function importData() {
  status.value = '导入中...'
  try {
    const r = await api.importData()
    status.value = r.imported ? '导入完成' : '数据已是最新'
    await loadStatus()
  } catch (e) {
    status.value = '导入失败: ' + e.message
  }
}

async function updateAll(skipDownload = false) {
  updating.value = true
  updateStages.value = [{ stage: '...', ok: true, message: skipDownload ? '重算派生数据...' : '检查远端更新并下载...' }]
  try {
    const r = await api.updateAll(skipDownload)
    updateStages.value = r.stages || []
  } catch (e) {
    updateStages.value = [{ stage: 'error', ok: false, message: '更新失败: ' + e.message }]
  } finally {
    updating.value = false
    await loadStatus()
  }
}

const stageLabel = { download: '① 数据集', import: '② 导入', derive: '③ 派生数据' }

/* —— 纯展示用的派生状态 —— */
const dataOk = computed(() => !!dataStatus.value && dataStatus.value !== '状态获取失败')
const statusBad = computed(() => status.value.includes('失败'))
const aiMsgBad = computed(() => aiMsg.value.includes('失败'))

onMounted(() => { loadStatus(); loadAiConfig() })
</script>

<template>
  <div class="settings-page">
    <header class="page-hd">
      <div class="ph-tx">
        <div class="kicker">LOCAL SERVICE</div>
        <h1>设置</h1>
        <p class="sub">本机自托管 · 数据与模型配置</p>
      </div>
      <div class="ph-act">
        <span class="stat-bar" :class="{ bad: !dataOk }">
          <i class="s-dot"></i>
          <span class="s-tx">{{ dataStatus }}</span>
        </span>
      </div>
    </header>

    <!-- ============ 数据管理 ============ -->
    <section class="panel">
      <div class="panel-hd">
        <span class="dot brand"></span>数据管理
        <span class="hd-en">DATA</span>
      </div>
      <div class="panel-bd">
        <div class="kv">
          <span class="k">本地图鉴</span>
          <span class="v">{{ dataStatus }}</span>
        </div>
        <div class="actions">
          <button class="btn" @click="importData">
            <AppIcon name="refresh" :size="14" />
            重新导入数据
          </button>
          <span v-if="status" class="msg" :class="{ bad: statusBad }">{{ status }}</span>
        </div>
      </div>
    </section>

    <!-- ============ 数据更新 ============ -->
    <section class="panel">
      <div class="panel-hd">
        <span class="dot gold"></span>数据更新（一键全部）
        <span class="hd-en">SYNC</span>
      </div>
      <div class="panel-bd">
        <p class="hint">
          检查远端数据集 → 下载替换 → 重新导入 → 重算相克矩阵 → 清空打击面缓存（下次查询自动按新数据重算）
        </p>
        <div class="actions">
          <button class="btn primary" :disabled="updating" @click="updateAll(false)">
            <AppIcon name="refresh" :size="14" />
            {{ updating ? '更新中，请耐心等待...' : '一键更新全部数据' }}
          </button>
          <button class="btn" :disabled="updating" @click="updateAll(true)">仅重算派生数据</button>
        </div>

        <ul v-if="updateStages.length" class="timeline">
          <li v-for="(s, i) in updateStages" :key="i" :class="s.ok ? 'ok' : 'bad'">
            <span class="tl-dot"><AppIcon :name="s.ok ? 'check' : 'close'" :size="9" :stroke="3.4" /></span>
            <p class="tl-tx"><b>{{ stageLabel[s.stage] || s.stage }}</b>：{{ s.message }}</p>
          </li>
        </ul>
      </div>
    </section>

    <!-- ============ AI 助手 ============ -->
    <section class="panel">
      <div class="panel-hd">
        <span class="dot teal"></span>AI 助手
        <span class="hd-en">MODEL</span>
      </div>
      <div class="panel-bd">
        <div class="kv">
          <span class="k">当前服务</span>
          <span class="v mono">{{ serviceLine }}</span>
        </div>
        <p class="hint">对话走 OpenAI 兼容的 function calling 协议；保存后立即生效，无需重启。</p>

        <div class="ai-form">
          <label class="fld">
            <span class="lb">API Key {{ aiHasSavedKey ? '（已保存，留空则不修改）' : '' }}</span>
            <input v-model="aiKey" type="password" placeholder="在 platform.stepfun.com/interface-key 获取" />
          </label>
          <label class="fld">
            <span class="lb">模型（可选，默认 step-3.7-flash）</span>
            <input v-model="aiModel" type="text" placeholder="step-3.7-flash" />
          </label>
          <label class="fld">
            <span class="lb">接口地址（可选）</span>
            <input v-model="aiBaseUrl" type="text" placeholder="https://api.stepfun.com/step_plan/v1" />
          </label>
        </div>

        <div class="actions">
          <button class="btn primary" :disabled="aiSaving" @click="saveAi">
            <AppIcon name="check" :size="14" />
            {{ aiSaving ? '保存中...' : '保存 AI 配置' }}
          </button>
          <span v-if="aiMsg" class="msg" :class="{ bad: aiMsgBad }">{{ aiMsg }}</span>
        </div>
        <p class="hint foot">保存后立即生效，无需重启；对话页的模型列表会随提供者自动切换。</p>
      </div>
    </section>
  </div>
</template>

<style scoped>
.settings-page { padding: 0 26px 40px; max-width: 940px; margin: 0 auto; }

/* ---------- 页头 ---------- */
.page-hd {
  display: flex; align-items: flex-end; gap: 16px; flex-wrap: wrap;
  padding: 24px 0 16px;
}
.kicker {
  font-family: var(--font-disp); font-size: 10.5px; font-weight: 700;
  letter-spacing: .3em; color: var(--brand); margin-bottom: 3px;
}
.page-hd h1 { font-size: 26px; letter-spacing: -.02em; }
.sub { margin: 3px 0 0; font-size: 12.5px; color: var(--ink-3); }
.ph-act { margin-left: auto; display: flex; align-items: center; gap: 8px; }

/* ---------- 顶部状态条 ---------- */
.stat-bar {
  display: inline-flex; align-items: center; gap: 8px;
  padding: 6px 13px 6px 11px; border-radius: 99px;
  background: var(--card); border: 1px solid var(--line);
  box-shadow: var(--sh-1);
  font-size: 12px; font-weight: 650; color: var(--ink-2);
}
.stat-bar .s-dot {
  width: 7px; height: 7px; flex: none; border-radius: 50%;
  background: var(--ok); box-shadow: 0 0 0 3px var(--ok-soft);
}
.stat-bar.bad { color: var(--ink-3); }
.stat-bar.bad .s-dot { background: var(--bad); box-shadow: 0 0 0 3px var(--bad-soft); }

/* ---------- 卡片 ---------- */
.panel { margin-bottom: 14px; }
.panel-hd .dot.brand { background: var(--brand); }
.panel-hd .dot.gold { background: var(--gold); }
.panel-hd .dot.teal { background: var(--teal); }
.panel-hd .hd-en {
  margin-left: auto; font-family: var(--font-disp); font-size: 10px;
  font-weight: 700; letter-spacing: .18em; color: var(--ink-4);
}
.panel-bd { padding: 14px 15px 15px; }

.kv { display: flex; align-items: baseline; gap: 10px; margin-bottom: 12px; }
.kv .k { flex: none; font-size: 12px; font-weight: 650; color: var(--ink-3); }
.kv .v { font-size: 13.5px; font-weight: 650; color: var(--ink); }
.kv .v.mono { font-family: var(--font-mono); font-size: 12px; font-weight: 500; color: var(--ink-2); }

.hint { margin: 0; font-size: 12px; line-height: 1.6; color: var(--ink-3); }
.panel-bd > .hint { margin-bottom: 12px; }
.hint.foot { margin-top: 12px; }

.actions { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }
.msg { font-size: 12px; color: var(--ink-3); }
.msg.bad { color: var(--bad); }

/* ---------- 更新阶段时间线 ---------- */
.timeline { list-style: none; margin: 15px 0 0; padding: 0; }
.timeline li { position: relative; padding: 0 0 14px 24px; }
.timeline li:last-child { padding-bottom: 0; }
.timeline li::before {
  content: ""; position: absolute; left: 6px; top: 17px; bottom: -1px;
  width: 2px; border-radius: 2px; background: var(--line-2);
}
.timeline li:last-child::before { display: none; }
.tl-dot {
  position: absolute; left: 0; top: 2px;
  width: 14px; height: 14px; border-radius: 50%;
  display: flex; align-items: center; justify-content: center; color: #fff;
}
.timeline li.ok .tl-dot { background: var(--ok); box-shadow: 0 0 0 3px var(--ok-soft); }
.timeline li.bad .tl-dot { background: var(--bad); box-shadow: 0 0 0 3px var(--bad-soft); }
.tl-tx { margin: 0; font-size: 13px; line-height: 1.5; color: var(--ink-2); }
.tl-tx b { font-weight: 700; }
.timeline li.ok .tl-tx b { color: var(--ok); }
.timeline li.bad .tl-tx b { color: var(--bad); }

/* ---------- AI 表单 ---------- */
.ai-form {
  display: grid; grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 12px 14px; margin-bottom: 14px;
}
.fld { display: flex; flex-direction: column; gap: 5px; min-width: 0; }
.fld .lb { font-size: 12px; font-weight: 650; color: var(--ink-3); }
.fld input, .fld select { width: 100%; }

@media (max-width: 760px) {
  .settings-page { padding: 0 14px 32px; }
  .ph-act { margin-left: 0; }
  .ai-form { grid-template-columns: minmax(0, 1fr); }
}
</style>
