<script setup>
import { ref, onMounted } from 'vue'
const emit = defineEmits(['select'])
const itemsS = ref([]), itemsD = ref([]), status = ref(''), loading = ref(false), refreshing = ref(false)
async function load() {
  loading.value = true; status.value = ''
  try {
    const [s, d] = await Promise.all([
      fetch('http://localhost:5000/api/battle/opgg-rank?format=single').then(x => x.json()),
      fetch('http://localhost:5000/api/battle/opgg-double').then(x => x.json())
    ])
    itemsS.value = s.items || []; itemsD.value = d.items || []
    if (!itemsS.value.length && !itemsD.value.length) status.value = '暂无数据，点击更新拉取'
  } catch { status.value = '加载失败' }
  loading.value = false
}
async function refresh() {
  refreshing.value = true
  try { await fetch('http://localhost:5000/api/battle/refresh', { method: 'POST' }); await load() }
  catch {}
  refreshing.value = false
}
onMounted(load)
const TC = { '一般':'#9fa19f','火':'#e8622c','水':'#2f80ed','电':'#f4d23c','草':'#3fa129','冰':'#3fd8ff','格斗':'#bf5548','毒':'#9141cb','地面':'#d97845','飞行':'#8fa8dd','超能力':'#ef4179','虫':'#8cb230','岩石':'#b6a136','幽灵':'#6a5d9c','龙':'#4f60e2','恶':'#5a5465','钢':'#6fa8b8','妖精':'#ef8fb0' }
const tc = t => TC[t] || '#9ca3af'
const typesOf = s => (s || '').split(',').filter(Boolean)
const medal = ['🥇','🥈','🥉']
const imgSrc = r => r.image && r.image.startsWith('http') ? r.image : 'http://localhost:5000' + r.image
</script>
<template>
  <div class="page">
    <div class="toolbar">
      <h2>🏆 冠军排行榜</h2>
      <button class="go" :disabled="refreshing" @click="refresh()">{{ refreshing ? '更新中…' : '🔄 更新数据' }}</button>
      <span v-if="loading" class="spin"></span>
    </div>
    <div v-if="status" class="status">{{ status }}</div>
    <div class="cols">
      <div class="col">
        <div class="col-title">🅰️ 单打</div>
        <div class="list">
          <div v-for="(i, idx) in itemsS" :key="i.rank" class="row" @click="i.no && emit('select', i.no)">
            <div class="rk" :class="'r' + (idx < 3 ? idx : 4)">{{ idx < 3 ? medal[idx] : i.rank }}</div>
            <img class="avatar" :src="imgSrc(i)" loading="lazy"/>
            <div class="mid">
              <div class="nm">{{ i.nameZh }} <span v-if="i.delta && i.delta !== '='" class="del" :class="{up: /^\d+$/.test(i.delta) && +i.delta > 0}">{{ i.delta === '新' ? '新' : 'Δ' + i.delta }}</span></div>
              <div class="chips"><span v-for="tt in typesOf(i.types)" :key="tt" class="tchip" :style="{background: tc(tt)}">{{ tt }}</span></div>
            </div>
          </div>
        </div>
      </div>
      <div class="col">
        <div class="col-title">🅱️ 双打 <small style="color:#9ca3af;font-weight:400">op.gg</small></div>
        <div class="list">
          <div v-for="(i, idx) in itemsD" :key="i.rank" class="row" @click="i.no && emit('select', i.no)">
            <div class="rk" :class="'r' + (idx < 3 ? idx : 4)">{{ idx < 3 ? medal[idx] : i.rank }}</div>
            <img class="avatar" :src="imgSrc(i)" loading="lazy"/>
            <div class="mid">
              <div class="nm">{{ i.nameZh }} <span v-if="i.usage" class="u2">{{ i.usage }}%</span></div>
              <div class="chips"><span v-for="tt in typesOf(i.types)" :key="tt" class="tchip" :style="{background: tc(tt)}">{{ tt }}</span></div>
            </div>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>
<style scoped>
.page { padding: 18px; max-width: 820px; margin: 0 auto; }
.toolbar { display: flex; align-items: center; gap: 10px; margin-bottom: 14px; }
.toolbar h2 { margin: 0; }
.cols { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; align-items: start; }
.col { min-width: 0; }
.col-title { font-weight: 800; margin-bottom: 8px; font-size: 15px; }
select { padding: 7px 12px; border: 1px solid #d1d5db; border-radius: 10px; background: #fff; font-size: 13px; }
.spin { width: 16px; height: 16px; border: 2px solid #dbeafe; border-top-color: #3b6fe0; border-radius: 50%; animation: sp 0.8s linear infinite; }
@keyframes sp { to { transform: rotate(360deg); } }
.status { color: #9ca3af; text-align: center; padding: 30px; }
.list { background: #fff; border-radius: 16px; overflow: hidden; box-shadow: 0 1px 4px rgba(0,0,0,.06); }
.row { display: grid; grid-template-columns: 46px 56px 1fr; gap: 12px; align-items: center; padding: 9px 16px; border-bottom: 1px solid #f3f4f6; cursor: pointer; transition: background .1s; }
.row:hover { background: #eef4ff; }
.rk { font-weight: 800; font-size: 15px; color: #9ca3af; text-align: center; }
.rk.r0 { font-size: 22px; } .rk.r1 { font-size: 21px; } .rk.r2 { font-size: 20px; }
.avatar { width: 50px; height: 50px; object-fit: contain; background: #f6f8fb; border-radius: 12px; }
.nm { font-weight: 700; font-size: 14px; display: flex; gap: 6px; align-items: center; }
.uchip { background: #fef3c7; color: #b45309; font-size: 10px; padding: 1px 7px; border-radius: 999px; font-weight: 600; }
.fchip { background: #eef2ff; color: #4f60e2; font-size: 10px; padding: 1px 7px; border-radius: 999px; font-weight: 600; }
.chips { display: flex; gap: 4px; margin-top: 3px; }
.tchip { color: #fff; font-size: 10px; padding: 1px 8px; border-radius: 999px; }
</style>
