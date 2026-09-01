<script setup>
import { ref, computed, watch, onMounted } from 'vue'
const emit = defineEmits(['select'])
const roster = ref([])
const attacker = ref(null), allMoves = ref([]), selMoves = ref([])
const atkPreset = ref('max'), defPreset = ref('bulky'), weather = ref('')
const atkBoost = ref(0)
const atkNature = ref(''), customOn = ref(false)
const evText = ref({ hp: '', atk: '', def: '', spa: '', spd: '', spe: '' })
const baseText = ref({ hp: '', atk: '', def: '', spa: '', spd: '', spe: '' })
const EV_NAMES = [['hp', 'HP'], ['atk', '攻击'], ['def', '防御'], ['spa', '特攻'], ['spd', '特防'], ['spe', '速度']]
const NATURES = [
  ['', '无性格修正'], ['adamant', '固执(攻↑特攻↓)'], ['modest', '内敛(特攻↑攻↓)'],
  ['jolly', '爽朗(速↑特攻↓)'], ['timid', '胆小(速↑攻↓)'], ['bold', '大胆(防↑攻↓)'],
  ['impish', '淘气(防↑特攻↓)'], ['calm', '温和(特防↑攻↓)'], ['careful', '慎重(特防↑特攻↓)'],
  ['naive', '天真(速↑特防↓)'], ['hasty', '急躁(速↑防↓)'],
]
function numDict(d) {
  const out = {}
  let any = false
  for (const [k, v] of Object.entries(d)) if (v !== '' && v !== null && !isNaN(+v)) { out[k] = +v; any = true }
  return any ? out : null
}
const res = ref(null), tab = ref('not'), loading = ref(false)
const TC = { '一般':'#9fa19f','火':'#e8622c','水':'#2f80ed','电':'#f4d23c','草':'#3fa129','冰':'#3fd8ff','格斗':'#bf5548','毒':'#9141cb','地面':'#d97845','飞行':'#8fa8dd','超能力':'#ef4179','虫':'#8cb230','岩石':'#b6a136','幽灵':'#6a5d9c','龙':'#4f60e2','恶':'#5a5465','钢':'#6fa8b8','妖精':'#ef8fb0' }
const tc = t => TC[t] || '#9ca3af'
async function load() {
  roster.value = (await fetch('http://localhost:5000/api/battle/roster').then(x => x.json())).items || []
}
async function pick(s) {
  attacker.value = s
  const d = await fetch(`http://localhost:5000/api/pokemon/${s.no}`).then(x => x.json())
  const seen = new Set(), list = []
  for (const k of ['learnableMoves', 'machineMoves', 'eggMoves'])
    for (const m of (d[k] || [])) {
      const pw = parseInt(m.power)
      if (pw > 0 && !seen.has(m.name)) { seen.add(m.name); list.push(m) }
    }
  // 默认选 op.gg 最常用 4 招，没有则本系高威力
  allMoves.value = list.slice(0, 24)
  let defNos = []
  try {
    const g = await fetch(`http://localhost:5000/api/battle/opgg-usage?no=${s.no}`).then(x => x.json())
    if (g && g.found) {
      const top = (g.data.moves || []).slice(0, 4)
      defNos = top.map(t => list.find(m => m.name === t.name)).filter(Boolean).map(m => m.moveNo)
    }
  } catch {}
  if (!defNos.length) {
    const types = (s.types || '').split(',')
    list.sort((a, b) => (types.includes(b.type) ? 1 : 0) - (types.includes(a.type) ? 1 : 0) || (parseInt(b.power) - parseInt(a.power)))
    defNos = list.slice(0, 4).map(m => m.moveNo)
  }
  selMoves.value = defNos.slice(0, 4)
}
async function run() {
  if (!attacker.value) return
  loading.value = true
  try {
    const body = {
      attackerNo: attacker.value.no, attackerForm: attacker.value.formIdx || 0,
      moveNos: selMoves.value, level: 50, atkPreset: atkPreset.value, defPreset: defPreset.value,
      weather: weather.value || null, atkBoost: +atkBoost.value,
    }
    if (customOn.value) {
      const evs = numDict(evText.value), base = numDict(baseText.value)
      if (evs) body.atkEvs = evs
      if (atkNature.value) body.atkNature = atkNature.value
      if (base) body.atkBase = base
    }
    const d = await fetch('http://localhost:5000/api/battle/coverage-duel', {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body)
    }).then(x => x.json())
    res.value = d
  } catch {}
  loading.value = false
}
const koList = computed(() => (res.value?.targets || []).filter(t => t.win))
const notList = computed(() => (res.value?.targets || []).filter(t => !t.win))
const imgSrc = no => `http://localhost:5000/img/dex/${no}.png`
watch(selMoves, v => { if (v.length > 4) selMoves.value = v.slice(0, 4) })
onMounted(load)
</script>

<template>
  <div class="page" style="color:#1f2430 !important;color-scheme:light;background:#eef1f6;">
    <div style="display:flex;align-items:center;justify-content:space-between;margin-bottom:14px;">
      <h2 class="title">🎯 打击面计算器</h2>
      <button class="go" :disabled="loading || !attacker" @click="run()" style="color:#fff;">{{ loading ? '计算中…' : '计算打击面' }}</button>
    </div>
    <div class="layout">
      <div class="cfg">
        <div class="card">
          <div class="card-hd">攻击方</div>
          <select v-model="attacker" @change="pick(attacker)" style="color:#1f2430 !important;background:#fff;">
            <option :value="null" disabled>选择宝可梦（含形态）</option>
            <option v-for="s in roster" :key="s.no + '-' + s.formIdx" :value="s">{{ s.name }}</option>
          </select>
          <div v-if="attacker" class="atk-info">
            <span class="chip" v-for="t in (attacker.types || '').split(',').filter(Boolean)" :key="t" :style="{ background: tc(t) }">{{ t }}</span>
          </div>
        </div>
        <div class="card">
          <div class="card-hd">招式（最多选4个）</div>
          <div class="moves-chips" v-if="allMoves.length">
            <label v-for="m in allMoves" :key="m.moveNo" class="mc" :class="{ on: selMoves.includes(m.moveNo) }">
              <input type="checkbox" :value="m.moveNo" v-model="selMoves" style="display:none"/>
              <span class="mch" :style="{ borderColor: tc(m.type) }">
                <b>{{ m.name }}</b>
                <small :style="{ color: tc(m.type) }">{{ m.type }} {{ m.power }}</small>
              </span>
            </label>
          </div>
        </div>
        <div class="card">
          <div class="card-hd">参数</div>
          <div class="row2">
            <label>攻方配置 <select v-model="atkPreset" style="color:#1f2430 !important;background:#fff;"><option value="max">满攻(252+10%)</option><option value="none">无努力</option></select></label>
            <label>防守方 <select v-model="defPreset" style="color:#1f2430 !important;background:#fff;"><option value="bulky">常见配置(H252+双防)</option><option value="hp252">H252</option>
                <option value="physwall">物盾(H252+物防252)</option><option value="spcwall">特盾(H252+特防252)</option>
                <option value="physical">物攻(H252+物攻252)</option><option value="special">特攻(H252+特攻252)</option>
                <option value="speedy">速攻(H252+速度252)</option><option value="none">无努力</option></select></label>
          </div>
          <div class="row2">
            <label>天气 <select v-model="weather" style="color:#1f2430 !important;background:#fff;"><option value="">无</option><option value="sun">晴天</option><option value="rain">下雨</option></select></label>
            <label>强化 <select v-model="atkBoost" style="color:#1f2430 !important;background:#fff;"><option :value="0">无</option><option :value="1">+1</option><option :value="2">+2</option></select></label>
          </div>
          <label class="custom-toggle">
            <input type="checkbox" v-model="customOn" />
            自定义努力值 / 性格 / 种族值
          </label>
          <div v-if="customOn" class="custom-box">
            <label>性格
              <select v-model="atkNature" style="color:#1f2430 !important;background:#fff;">
                <option v-for="[v, label] in NATURES" :key="v" :value="v">{{ label }}</option>
              </select>
            </label>
            <div class="mini-grid">
              <span class="mini-hd">努力值(0-252)</span>
              <label v-for="[k, label] in EV_NAMES" :key="'ev-' + k">
                {{ label }}<input v-model="evText[k]" type="number" min="0" max="252" placeholder="0" />
              </label>
            </div>
            <div class="mini-grid">
              <span class="mini-hd">种族值覆盖(留空=用图鉴值)</span>
              <label v-for="[k, label] in EV_NAMES" :key="'bs-' + k">
                {{ label }}<input v-model="baseText[k]" type="number" min="1" max="255" placeholder="-" />
              </label>
            </div>
            <p class="mini-hint">规则：两回合内打不赢的对手都算「打不过」</p>
          </div>
        </div>
      </div>

      <div class="result">
        <div class="summary">
          <span class="sc">环境 <b>{{ res?.targets?.length || 0 }}</b> 只</span>
          <span class="ok">✅ 能打过 <b>{{ koList.length }}</b></span>
          <span class="bad">❌ 打不过 <b>{{ notList.length }}</b></span>
          <div class="tabs">
            <button :class="{ on: tab === 'not' }" @click="tab = 'not'">打不过</button>
            <button :class="{ on: tab === 'ko' }" @click="tab = 'ko'">打得过</button>
          </div>
        </div>
        <div v-if="!res" class="empty">选择攻击方和招式后点击计算</div>
        <div class="list" v-else>
          <div v-for="(t, idx) in (tab === 'ko' ? koList : notList)" :key="t.no + '-' + (t.formIdx || 0)" class="row" @click="emit('select', t.no)" style="color:#1f2430 !important;">
            <span class="rank">{{ idx + 1 }}</span>
            <img class="img" :src="imgSrc(t.no)" loading="lazy" @error="e => e.target.style.display='none'"/>
            <div class="mid">
              <div class="nm">{{ t.nameZh }}</div>
              <div class="chips">
                <span v-for="ty in (t.types || '').split(',').filter(Boolean)" :key="ty" class="chip" :style="{ background: tc(ty) }">{{ ty }}</span>
              </div>
            </div>
            <span class="mv">{{ t.bestMove }}</span>
            <div class="bar"><div :style="{ width: Math.min(100, t.myHpPct) + '%' }"></div></div>
            <span class="pct">{{ t.turns }}回合</span>
            <span class="hits" :class="{ bad: !t.win }">{{ t.win ? '赢·剩' + Math.round(t.myHpPct) + '%' : '打不过' }}</span>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.page { padding: 18px; max-width: 1280px; margin: 0 auto; min-height: 100vh; }
.page * , .page option { color: #1f2430 !important; color-scheme: light; }
.title { margin: 0; }
.go { background: #3b6fe0; color: #fff !important; border: 0; border-radius: 8px; padding: 10px 20px; font-weight: 800; cursor: pointer; }
.go:disabled { opacity: .5; }
.layout { display: grid; grid-template-columns: 360px 1fr; gap: 14px; align-items: start; }
.cfg { display: flex; flex-direction: column; gap: 12px; }
.card { background: #fff; border-radius: 14px; padding: 14px; box-shadow: 0 1px 4px rgba(0,0,0,.07); }
.card-hd { font-weight: 800; margin-bottom: 10px; font-size: 14px; }
.card select { width: 100%; padding: 8px 10px; border: 1px solid #d1d5db; border-radius: 8px; font-size: 13px; }
.atk-info { display: flex; gap: 6px; margin-top: 8px; }
.chip { color: #fff !important; font-size: 11px; padding: 2px 10px; border-radius: 999px; font-weight: 700; }
.moves-chips { display: flex; flex-wrap: wrap; gap: 6px; max-height: 260px; overflow: auto; }
.mc { cursor: pointer; }
.mch { display: flex; flex-direction: column; background: #f8fafc; border: 2px solid; border-radius: 8px; padding: 5px 10px; font-size: 12px; min-width: 90px; }
.mch b { font-size: 13px; }
.mch small { font-size: 10px; }
.mc.on .mch { background: #dbeafe; box-shadow: 0 0 0 2px #3b6fe0; }
.row2 { display: flex; gap: 10px; flex-wrap: wrap; margin-bottom: 6px; }
.row2 label { font-size: 12px; color: #4b5563 !important; display: flex; align-items: center; gap: 5px; }
.row2 select { width: auto !important; margin: 0 !important; }
.result { background: #fff; border-radius: 14px; padding: 14px; box-shadow: 0 1px 4px rgba(0,0,0,.07); }
.summary { display: flex; gap: 14px; align-items: center; flex-wrap: wrap; margin-bottom: 10px; font-size: 14px; }
.sc b { color: #1f2430; }
.ok b { color: #16a34a; }
.bad b { color: #dc2626; }
.tabs { margin-left: auto; display: flex; gap: 6px; }
.tabs button { border: 1px solid #d1d5db; background: #fff; border-radius: 999px; padding: 5px 14px; cursor: pointer; font-size: 12px; font-weight: 700; }
.tabs button.on { background: #3b6fe0; color: #fff !important; border-color: #3b6fe0; }
.empty { color: #9ca3af !important; text-align: center; padding: 50px; }
.list { display: flex; flex-direction: column; }
.row { display: grid; grid-template-columns: 32px 40px 1fr 96px 1fr 90px 58px; gap: 8px; align-items: center; padding: 6px 10px; border-bottom: 1px solid #f3f4f6; font-size: 13px; cursor: pointer; }
.row:hover { background: #eef4ff; }
.rank { font-weight: 800; color: #9ca3af !important; text-align: center; }
.img { width: 36px; height: 36px; object-fit: contain; background: #f6f8fb; border-radius: 8px; }
.nm { font-weight: 700; }
.chips { display: flex; gap: 4px; margin-top: 2px; }
.mv { color: #6b7280 !important; font-size: 12px; }
.bar { background: #eef1f6; border-radius: 4px; height: 10px; overflow: hidden; }
.bar div { height: 100%; background: linear-gradient(90deg,#69c0ff,#1890ff); border-radius: 4px; }
.pct { font-size: 12px; color: #6b7280 !important; text-align: right; }
.hits { font-weight: 800; text-align: right; }
.hits.bad { color: #dc2626 !important; }
.custom-toggle { display: flex; align-items: center; gap: 6px; font-size: 13px; color: #3b6fe0 !important; font-weight: 700; cursor: pointer; margin-top: 4px; }
.custom-box { margin-top: 10px; padding: 10px; background: #f8fafc; border-radius: 8px; display: flex; flex-direction: column; gap: 10px; }
.mini-grid { display: grid; grid-template-columns: repeat(7, 1fr); gap: 6px; align-items: end; }
.mini-grid label { font-size: 11px; color: #4b5563 !important; display: flex; flex-direction: column; gap: 3px; }
.mini-grid input { width: 100%; padding: 5px 6px; border: 1px solid #d1d5db; border-radius: 6px; font-size: 12px; color: #1f2430 !important; background: #fff; }
.mini-hd { font-size: 11px; font-weight: 700; color: #6b7280 !important; }
.mini-hint { font-size: 11px; color: #9ca3af !important; margin: 0; }
</style>
