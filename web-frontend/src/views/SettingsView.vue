<script setup>
import { ref, onMounted } from 'vue'
import { api } from '../api'

const status = ref('')
const dataStatus = ref('')
const ollamaStatus = ref('')
const checkResult = ref('')

const updateStages = ref([])
const updating = ref(false)

const aiProvider = ref('ollama')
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
    ollamaStatus.value = `Ollama: ${s.ollamaUrl}`
    aiProvider.value = s.aiProvider || 'ollama'
    aiHasSavedKey.value = !!s.aiKeyConfigured
  } catch (e) {
    dataStatus.value = '状态获取失败'
  }
}

async function loadAiConfig() {
  try {
    const c = await api.getAiConfig()
    aiProvider.value = c.provider || 'ollama'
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
      provider: aiProvider.value,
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

onMounted(() => { loadStatus(); loadAiConfig() })
</script>

<template>
  <div class="settings-page">
    <h2>设置</h2>

    <div class="card">
      <h3>数据管理</h3>
      <p>{{ dataStatus }}</p>
      <div class="actions">
        <button @click="importData">重新导入数据</button>
      </div>
    </div>

    <div class="card">
      <h3>数据更新（一键全部）</h3>
      <p class="hint">检查远端数据集 → 下载替换 → 重新导入 → 重算相克矩阵 → 清空打击面缓存（下次查询自动按新数据重算）</p>
      <div class="actions">
        <button class="primary" :disabled="updating" @click="updateAll(false)">
          {{ updating ? '更新中，请耐心等待...' : '🔄 一键更新全部数据' }}
        </button>
        <button :disabled="updating" @click="updateAll(true)">仅重算派生数据</button>
      </div>
      <ul v-if="updateStages.length" class="stages">
        <li v-for="(s, i) in updateStages" :key="i" :class="s.ok ? 'ok' : 'bad'">
          <b>{{ stageLabel[s.stage] || s.stage }}</b>：{{ s.message }}
        </li>
      </ul>
    </div>

    <div class="card">
      <h3>AI 助手</h3>
      <p>{{ ollamaStatus }}</p>
      <div class="ai-form">
        <label>
          提供者
          <select v-model="aiProvider">
            <option value="ollama">本地 Ollama</option>
            <option value="stepfun">云端 StepFun（step-3.7-flash）</option>
          </select>
        </label>
        <template v-if="aiProvider === 'stepfun'">
          <label>
            API Key {{ aiHasSavedKey ? '（已保存，留空则不修改）' : '' }}
            <input v-model="aiKey" type="password" placeholder="在 platform.stepfun.com/interface-key 获取" />
          </label>
          <label>
            模型（可选，默认 step-3.7-flash）
            <input v-model="aiModel" type="text" placeholder="step-3.7-flash" />
          </label>
          <label>
            接口地址（可选）
            <input v-model="aiBaseUrl" type="text" placeholder="https://api.stepfun.com/step_plan/v1" />
          </label>
        </template>
        <div class="actions">
          <button class="primary" :disabled="aiSaving" @click="saveAi">{{ aiSaving ? '保存中...' : '保存 AI 配置' }}</button>
          <span v-if="aiMsg" class="hint">{{ aiMsg }}</span>
        </div>
        <p class="hint">保存后立即生效，无需重启；对话页的模型列表会随提供者自动切换。</p>
      </div>
    </div>

    <div class="status">{{ status }}</div>
  </div>
</template>

<style scoped>
.settings-page { padding: 24px; max-width: 700px; }
.settings-page h2 { margin-bottom: 20px; }
.card {
  background: #fff; border: 1px solid #e5e7eb; border-radius: 12px;
  padding: 20px; margin-bottom: 16px;
}
.card h3 { margin-bottom: 8px; }
.card p { color: #6b7280; margin-bottom: 12px; }
.hint { color: #9ca3af; font-size: 13px; }
.actions { display: flex; gap: 8px; align-items: center; flex-wrap: wrap; }
.actions button {
  padding: 8px 16px; border: 1px solid #d1d5db; background: #fff; border-radius: 6px; cursor: pointer;
}
.actions button.primary { background: #ef4444; color: #fff; border-color: #ef4444; }
.actions button:disabled { opacity: 0.6; cursor: wait; }
.stages { list-style: none; padding: 0; margin-top: 12px; font-size: 14px; }
.stages li { padding: 4px 0; }
.stages li.ok { color: #16a34a; }
.stages li.bad { color: #dc2626; }
.ai-form { display: flex; flex-direction: column; gap: 10px; }
.ai-form label { display: flex; flex-direction: column; gap: 4px; font-size: 14px; color: #374151; }
.ai-form input, .ai-form select {
  padding: 8px; border: 1px solid #d1d5db; border-radius: 6px; background: #fff; color: #1f2430;
}
.status { color: #6b7280; margin-top: 10px; }
</style>
