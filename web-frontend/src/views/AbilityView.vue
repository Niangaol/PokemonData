<script setup>
import { ref, onMounted } from 'vue'
const items = ref([])
const status = ref('加载中...')
async function load() {
  try {
    const r = await fetch('http://127.0.0.1:5000/api/battle/abilities').then(x=>x.json())
    items.value = r.items || []
    status.value = ''
  } catch(e) { status.value = '加载失败' }
}
onMounted(load)
</script>

<template>
  <div class="ability-page">
    <h2>✨ 特性一览 ({{ items.length }})</h2>
    <div class="table-wrap">
      <table>
        <thead><tr><th>编号</th><th>中文名</th><th>英文</th><th>世代</th><th>效果</th></tr></thead>
        <tbody>
          <tr v-for="a in items" :key="a.id">
            <td class="id">{{ a.id }}</td>
            <td class="zh">{{ a.nameZh }}</td>
            <td class="en">{{ a.nameEn }}</td>
            <td class="gen">{{ a.generation }}</td>
            <td class="desc">{{ a.description }}</td>
          </tr>
        </tbody>
      </table>
    </div>
  </div>
</template>

<style scoped>
.ability-page { padding: 20px; max-width: 1100px; margin: 0 auto; }
.table-wrap { background: #fff; border: 1px solid #e5e7eb; border-radius: 12px; overflow: auto; max-height: calc(100vh - 130px); }
table { width: 100%; border-collapse: collapse; font-size: 13px; }
th { position: sticky; top: 0; background: #f8f9fb; padding: 8px 12px; text-align: left; border-bottom: 1px solid #e5e7eb; }
td { padding: 7px 12px; border-bottom: 1px solid #f3f4f6; }
.id { color: #9ca3af; width: 60px; }
.zh { font-weight: 700; width: 120px; }
.en { color: #6b7280; width: 150px; }
.gen { color: #9ca3af; width: 60px; }
.desc { color: #374151; }
tr:hover { background: #f5f7ff; }
</style>
