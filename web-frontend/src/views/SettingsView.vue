<script setup>
import { ref, onMounted } from 'vue'
import { api } from '../api'

const status = ref('')
const dataStatus = ref('')
const ollamaStatus = ref('')
const checkResult = ref('')

async function loadStatus() {
  try {
    const s = await api.status()
    dataStatus.value = `已导入 ${s.pokemonCount} 只宝可梦`
    ollamaStatus.value = `Ollama: ${s.ollamaUrl}`
  } catch (e) {
    dataStatus.value = '状态获取失败'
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

async function checkUpdate() {
  checkResult.value = '检查中...'
  try {
    const r = await api.checkUpdate()
    if (r.hasUpdate) checkResult.value = '发现新更新 (' + (r.remoteDate || '未知日期') + ')'
    else if (r.error) checkResult.value = '检查失败: ' + r.error
    else checkResult.value = '已是最新版本'
  } catch (e) {
    checkResult.value = '检查失败: ' + e.message
  }
}

async function applyUpdate() {
  status.value = '更新中...'
  try {
    const r = await api.applyUpdate()
    status.value = r.success ? '更新成功' : '更新失败: ' + r.error
  } catch (e) {
    status.value = '更新失败: ' + e.message
  }
}

onMounted(loadStatus)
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
      <h3>数据同步</h3>
      <p>{{ checkResult }}</p>
      <div class="actions">
        <button @click="checkUpdate">检查更新</button>
        <button @click="applyUpdate">应用更新</button>
      </div>
    </div>

    <div class="card">
      <h3>AI 助手</h3>
      <p>{{ ollamaStatus }}</p>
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
.actions { display: flex; gap: 8px; }
.actions button {
  padding: 8px 16px; border: 1px solid #d1d5db; background: #fff; border-radius: 6px; cursor: pointer;
}
.status { color: #6b7280; margin-top: 10px; }
</style>
