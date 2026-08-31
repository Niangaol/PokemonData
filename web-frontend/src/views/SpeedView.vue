<script setup>
import { ref, computed, onMounted } from 'vue'
const emit = defineEmits(['select'])
const rows = ref([])
const normalOnly = ref(false)
const status = ref('')
const shown = computed(() => normalOnly.value ? rows.value.filter(r => !/翻倍|围巾|0速/.test(r.form)) : rows.value)
function imgSrc(r) { return r.image && r.image.startsWith('http') ? r.image : 'http://localhost:5000' + r.image }
function parse(f) {
  const kind = f.includes('0速') ? 'zero' : f.includes('极速') ? 'max' : 'full'
  const mod = f.includes('特性翻倍') ? '特性翻倍' : f.includes('讲究围巾') ? '讲究围巾' : ''
  const form = f.replace(/0速|满速|极速|·|特性翻倍|讲究围巾/g, '').trim()
  return { kind, mod, form }
}
const KIND = { zero: { label: '0速', cls: 'k-zero' }, full: { label: '满速', cls: 'k-full' }, max: { label: '极速', cls: 'k-max' } }
const MODCLS = { '特性翻倍': 'm-boost', '讲究围巾': 'm-scarf' }
const TC = { '一般':'#9fa19f','火':'#e8622c','水':'#2f80ed','电':'#f4d23c','草':'#3fa129','冰':'#3fd8ff','格斗':'#bf5548','毒':'#9141cb','地面':'#d97845','飞行':'#8fa8dd','超能力':'#ef4179','虫':'#8cb230','岩石':'#b6a136','幽灵':'#6a5d9c','龙':'#4f60e2','恶':'#5a5465','钢':'#6fa8b8','妖精':'#ef8fb0' }
const tc = t => TC[t] || '#9ca3af'
const typesOf = s => (s || '').split(',').filter(Boolean)
async function load() {
  try { rows.value = await fetch('http://localhost:5000/api/battle/speed').then(x=>x.json()) }
  catch { status.value = '加载失败' }
}
function rankOf(speed) {
  const arr = [...new Set(shown.value.map(r => r.speed))].sort((a,b)=>b-a)
  return arr.indexOf(speed) + 1
}
const medal = ['🥇','🥈','🥉']
onMounted(load)
</script>
<template>
  <div class="page">
    <div class="toolbar">
      <h2>⚡ 速度线</h2>
      <div class="legend">
        <span class="lg k-zero">0速</span><span class="lg k-full">满速</span><span class="lg k-max">极速</span>
        <span class="lg m-boost">特性翻倍</span><span class="lg m-scarf">讲究围巾</span>
      </div>
      <label class="toggle"><input type="checkbox" v-model="normalOnly"/><span>只看常态</span></label>
    </div>
    <div v-if="status" class="status">{{ status }}</div>
    <div class="list">
      <div v-for="(r, i) in shown" :key="r.no + '-' + r.form" class="row" @click="emit('select', r.no)">
        <div class="rank" :class="'r' + (i < 3 ? i : 3)">{{ i < 3 ? medal[i] : rankOf(r.speed) }}</div>
        <img class="avatar" :src="imgSrc(r)" loading="lazy"/>
        <div class="mid">
          <div class="nm">{{ r.nameZh }}</div>
          <div class="chips">
            <span v-for="t in typesOf(r.types)" :key="t" class="tchip" :style="{background: tc(t)}">{{ t }}</span>
            <span class="fchip" v-if="parse(r.form).form">{{ parse(r.form).form }}</span>
          </div>
        </div>
        <div class="badges">
          <span class="lg" :class="KIND[parse(r.form).kind].cls">{{ KIND[parse(r.form).kind].label }}</span>
          <span v-if="parse(r.form).mod" class="lg" :class="MODCLS[parse(r.form).mod]">{{ parse(r.form).mod }}</span>
        </div>
        <div class="bar"><div class="fill" :class="parse(r.form).kind" :style="{width: Math.min(100, r.speed/600*100)+'%'}"></div></div>
        <div class="val" :class="'v-' + parse(r.form).kind">{{ r.speed }}</div>
      </div>
    </div>
  </div>
</template>
<style scoped>
.page { padding: 18px; max-width: 960px; margin: 0 auto; }
.toolbar { display: flex; align-items: center; gap: 14px; flex-wrap: wrap; margin-bottom: 12px; }
.toolbar h2 { margin: 0; }
.legend { display: flex; gap: 6px; }
.toggle { display: flex; gap: 6px; align-items: center; font-size: 13px; color: #4b5563; background: #f3f4f6; padding: 6px 12px; border-radius: 999px; cursor: pointer; }
.status { color: #9ca3af; text-align: center; padding: 30px; }
.list { background: #fff; border-radius: 16px; overflow: hidden; box-shadow: 0 1px 4px rgba(0,0,0,.06); }
.row { display: grid; grid-template-columns: 46px 56px 1fr auto minmax(80px,1fr) 60px; gap: 10px; align-items: center; padding: 8px 14px; border-bottom: 1px solid #f3f4f6; cursor: pointer; transition: background .1s; }
.row:hover { background: #eef4ff; }
.rank { font-weight: 800; font-size: 15px; color: #6b7280; text-align: center; }
.rank.r0 { font-size: 22px; } .rank.r1 { font-size: 21px; } .rank.r2 { font-size: 20px; }
.avatar { width: 48px; height: 48px; object-fit: contain; background: #f6f8fb; border-radius: 10px; }
.nm { font-weight: 700; font-size: 14px; }
.chips { display: flex; gap: 4px; margin-top: 3px; }
.tchip { color: #fff; font-size: 10px; padding: 1px 8px; border-radius: 999px; }
.fchip { background: #eef2ff; color: #4f60e2; font-size: 10px; padding: 1px 7px; border-radius: 999px; font-weight: 600; }
.badges { display: flex; flex-direction: column; gap: 3px; align-items: stretch; }
.lg { font-size: 10px; font-weight: 700; color: #fff; padding: 2px 9px; border-radius: 999px; text-align: center; }
.k-zero { background: #64748b; } .k-full { background: #3b82f6; } .k-max { background: #ef4444; }
.m-boost { background: #8b5cf6; } .m-scarf { background: #f59e0b; }
.bar { background: #eef1f5; border-radius: 4px; height: 10px; overflow: hidden; }
.fill { height: 100%; border-radius: 4px; }
.fill.zero { background: linear-gradient(90deg,#94a3b8,#64748b); }
.fill.full { background: linear-gradient(90deg,#60a5fa,#3b82f6); }
.fill.max { background: linear-gradient(90deg,#f87171,#ef4444); }
.val { font-weight: 800; font-size: 16px; text-align: right; }
.v-zero { color: #64748b; } .v-full { color: #1d4ed8; } .v-max { color: #b91c1c; }
</style>
