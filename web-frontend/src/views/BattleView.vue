<script setup>
import { ref, computed, watch, onMounted } from 'vue'
const roster = ref([])
const atk = ref(null), def = ref(null), moves = ref([]), selMoves = ref([])
const atkLv = ref(50), defLv = ref(50)
const weather = ref(''), terrain = ref(''), item = ref(''), ability = ref(''), nature = ref('')
const atkBoost = ref(0), spaBoost = ref(0), defBoost = ref(0), spdBoost = ref(0)
const burned = ref(false), crit = ref(false)
// 努力值分配（常显；默认为最常用的竞赛配置：攻方 H4/A252/S252，守方 H252+双防平分）
const EV_NAMES = [['hp', 'HP'], ['atk', '攻击'], ['def', '防御'], ['spa', '特攻'], ['spd', '特防'], ['spe', '速度']]
const atkEvs = ref({ hp: 4, atk: 252, def: 0, spa: 0, spd: 0, spe: 252 })
const defEvs = ref({ hp: 252, atk: 0, def: 128, spa: 0, spd: 128, spe: 0 })
const evTotal = e => Object.values(e).reduce((a, v) => a + (isNaN(+v) ? 0 : Math.max(0, +v)), 0)
const results = ref([]), loading = ref(false)
const tab = ref('damage')
const teamText = ref(''), teamResult = ref(null), teamErr = ref('')

const ABIL_MAP = { '猛火':'blaze','茂盛':'overgrow','激流':'torrent','虫之预感':'swarm','适应力':'adaptability','毅力':'guts','太阳之力':'solar-power','大力士':'huge-power','有色眼镜':'tinted-lens' }
const ITEM_MAP = { '讲究头带':'choice-band','讲究眼镜':'choice-specs','生命宝珠':'life-orb','达人带':'expert-belt','力量头带':'muscle-band','博学眼镜':'wise-glasses','讲究围巾':'choice-scarf','文柚果':'sitrus-berry' }
const NAT_MAP = { '固执':'adamant','内敛':'modest','爽朗':'jolly','胆小':'timid','天真':'naive','急躁':'hasty' }

async function load() {
  roster.value = (await fetch('http://localhost:5000/api/battle/roster').then(x => x.json())).items || []
}
async function pickAtk(s) {
  atk.value = s
  const d = await fetch(`http://localhost:5000/api/pokemon/${s.no}`).then(x => x.json())
  const seen = new Set(), list = []
  for (const k of ['learnableMoves', 'machineMoves', 'eggMoves'])
    for (const m of (d[k] || []))
      if (parseInt(m.power) > 0 && !seen.has(m.name)) { seen.add(m.name); list.push(m) }
  moves.value = list
  let defNos = []
  try {
    const g = await fetch(`http://localhost:5000/api/battle/opgg-usage?no=${s.no}`).then(x => x.json())
    if (g && g.found) {
      const u = g.data
      defNos = (u.moves || []).slice(0, 4).map(t => list.find(m => m.name === t.name)).filter(Boolean).map(m => m.moveNo)
      const ab = (u.abilities || [])[0]; if (ab && ABIL_MAP[ab.name]) ability.value = ABIL_MAP[ab.name]
      const it = (u.items || [])[0]; if (it && ITEM_MAP[it.name]) item.value = ITEM_MAP[it.name]
      const na = (u.natures || [])[0]; if (na && NAT_MAP[na.name]) nature.value = NAT_MAP[na.name]
    }
  } catch {}
  if (!defNos.length) defNos = list.slice(0, 4).map(m => m.moveNo)
  selMoves.value = defNos.slice(0, 4)
  calc()
}
const canCalc = computed(() => atk.value && def.value && selMoves.value.length)
let calcSeq = 0
async function calc() {
  if (!canCalc.value) return
  const seq = ++calcSeq
  loading.value = true
  const base = {
    attackerNo: atk.value.no, attackerForm: atk.value.formIdx || 0,
    defenderNo: def.value.no, defenderForm: def.value.formIdx || 0,
    level: +atkLv.value, defenderLevel: +defLv.value,
    weather: weather.value || null, terrain: terrain.value || null,
    item: item.value || null, ability: ability.value || null, nature: nature.value || null,
    atkBoost: +atkBoost.value, spaBoost: +spaBoost.value, defBoost: +defBoost.value, spdBoost: +spdBoost.value,
    attackerBurned: burned.value, crit: crit.value,
    atkEvs: { ...atkEvs.value }, defEvs: { ...defEvs.value }
  }
  const outs = []
  for (const m of selMoves.value.slice(0, 4)) {
    try {
      const r = await fetch('http://localhost:5000/api/battle/damage', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ ...base, moveNo: m }) }).then(x => x.json())
      outs.push(r)
    } catch {}
  }
  if (seq !== calcSeq) return
  results.value = outs
  loading.value = false
}
watch(selMoves, v => { if (v.length > 4) selMoves.value = v.slice(0, 4) })
watch([atk, def, selMoves, atkLv, defLv, weather, terrain, item, ability, nature, atkBoost, spaBoost, defBoost, spdBoost, burned, crit, atkEvs, defEvs], calc, { deep: true })
onMounted(load)
async function importTeam() {
  teamErr.value = ''
  try {
    teamResult.value = await fetch('http://localhost:5000/api/battle/team/import', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ text: teamText.value }) }).then(x => x.json())
  } catch (e) { teamErr.value = '导入失败' }
}
function verdictOf(r) {
  if (!r) return null
  return r.guaranteedKo ? { t: '必定一击必杀', c: '#dc2626' } : r.possibleKo ? { t: '有概率一击必杀', c: '#ea580c' } : r.hpPercentMax >= 50 ? { t: '2 回合内击杀', c: '#d97706' } : r.hpPercentMax >= 34 ? { t: '3 回合内击杀', c: '#ca8a04' } : { t: '难以击杀', c: '#16a34a' }
}
const TC = { '一般':'#9fa19f','火':'#e8622c','水':'#2f80ed','电':'#f4d23c','草':'#3fa129','冰':'#3fd8ff','格斗':'#bf5548','毒':'#9141cb','地面':'#d97845','飞行':'#8fa8dd','超能力':'#ef4179','虫':'#8cb230','岩石':'#b6a136','幽灵':'#6a5d9c','龙':'#4f60e2','恶':'#5a5465','钢':'#6fa8b8','妖精':'#ef8fb0' }
const tc = t => TC[t] || '#9ca3af'
</script>

<template>
  <div class="page" style="color:#1f2430;color-scheme:light;background:#eef1f6;">
    <div class="tabs">
      <button :class="{ on: tab === 'damage' }" @click="tab = 'damage'">⚔️ 伤害计算</button>
      <button :class="{ on: tab === 'team' }" @click="tab = 'team'">👥 配队工具</button>
    </div>
    <h2 class="title">⚔️ 伤害计算器</h2>

    <div v-if="tab === 'team'" class="team-panel">
      <textarea v-model="teamText" placeholder="粘贴 Showdown 队伍格式：&#10;Charizard @ Choice Scarf&#10;Ability: Blaze&#10;- Flamethrower&#10;- Air Slash" style="color:#1f2430;background:#fff;"></textarea>
      <button class="go" @click="importTeam()">导入队伍</button>
      <div v-if="teamErr" class="team-err">{{ teamErr }}</div>
      <div v-if="teamResult" class="team-result">
        <div v-for="m in (teamResult.parsed || [])" :key="m.no + m.name" class="team-mon">{{ m.nameZh }} 等级{{ m.level || 50 }}</div>
        <div v-if="teamResult.errors && teamResult.errors.length" class="team-err">{{ teamResult.errors.join('; ') }}</div>
      </div>
    </div>

    <div v-if="tab === 'damage'" class="layout">
      <div class="cfg">
        <div class="card">
          <div class="card-hd">🟥 攻击方</div>
          <select v-model="atk" @change="pickAtk(atk)" style="color:#1f2430 !important;background:#fff;">
            <option :value="null" disabled>选择宝可梦</option>
            <option v-for="s in roster" :key="s.no + '-' + s.formIdx" :value="s">{{ s.name }}</option>
          </select>
          <div class="moves-chips" v-if="moves.length">
            <label v-for="m in moves" :key="m.moveNo" class="mc" :class="{ on: selMoves.includes(m.moveNo) }">
              <input type="checkbox" :value="m.moveNo" v-model="selMoves" style="display:none"/>
              <span class="mch" :style="{ borderColor: tc(m.type) }">
                <b>{{ m.name }}</b>
                <small :style="{ color: tc(m.type) }">{{ m.type }} {{ m.power }}</small>
              </span>
            </label>
          </div>
          <div class="row2">
            <label>等级 <input type="number" v-model.number="atkLv" min="1" max="100" style="color:#1f2430;background:#fff;"/></label>
            <label><input type="checkbox" v-model="crit"/> 会心</label>
            <label><input type="checkbox" v-model="burned"/> 灼伤</label>
          </div>
          <div class="row2">
            <label>物攻 <select v-model.number="atkBoost" style="color:#1f2430 !important;background:#fff;"><option v-for="b in [-6,-5,-4,-3,-2,-1,0,1,2,3,4,5,6]" :key="b" :value="b">{{ b > 0 ? '+' : '' }}{{ b }}</option></select></label>
            <label>特攻 <select v-model.number="spaBoost" style="color:#1f2430 !important;background:#fff;"><option v-for="b in [-6,-5,-4,-3,-2,-1,0,1,2,3,4,5,6]" :key="b" :value="b">{{ b > 0 ? '+' : '' }}{{ b }}</option></select></label>
          </div>
          <div class="row2">
            <label>天气 <select v-model="weather" style="color:#1f2430 !important;background:#fff;"><option value="">无</option><option value="sun">晴天</option><option value="rain">下雨</option><option value="sand">沙暴</option><option value="hail">冰雹</option></select></label>
            <label>场地 <select v-model="terrain" style="color:#1f2430 !important;background:#fff;"><option value="">无</option><option value="electric">电气</option><option value="grassy">青草</option><option value="psychic">精神</option><option value="misty">薄雾</option></select></label>
          </div>
          <div class="row2">
            <label>道具 <select v-model="item" style="color:#1f2430 !important;background:#fff;"><option value="">无</option><option value="choice-band">讲究头带</option><option value="choice-specs">讲究眼镜</option><option value="life-orb">生命宝珠</option><option value="expert-belt">达人带</option><option value="muscle-band">力量头带</option><option value="wise-glasses">博学眼镜</option></select></label>
            <label>特性 <select v-model="ability" style="color:#1f2430 !important;background:#fff;"><option value="">无</option><option value="blaze">猛火</option><option value="overgrow">茂盛</option><option value="torrent">激流</option><option value="swarm">虫之预感</option><option value="adaptability">适应力</option><option value="guts">毅力</option><option value="solar-power">太阳之力</option><option value="huge-power">大力士</option><option value="tinted-lens">有色眼镜</option></select></label>
          </div>
          <div class="row2">
            <label>性格 <select v-model="nature" style="color:#1f2430 !important;background:#fff;"><option value="">无修正</option><option value="adamant">固执 +攻-特攻</option><option value="modest">内敛 +特攻-攻</option><option value="jolly">爽朗 +速-特攻</option><option value="timid">胆小 +速-攻</option></select></label>
          </div>
          <div class="ev-block">
            <div class="ev-hd">努力值分配（已按最常用配置预填，可修改）
              <span class="ev-total" :class="{ over: evTotal(atkEvs) > 508 }">合计 {{ evTotal(atkEvs) }}/508</span>
            </div>
            <div class="ev-grid">
              <label v-for="[k, label] in EV_NAMES" :key="'ae' + k">{{ label }}
                <input type="number" v-model.number="atkEvs[k]" min="0" max="252" step="4" />
              </label>
            </div>
          </div>
          <div class="row2">
            <label>物防 <select v-model.number="defBoost" style="color:#1f2430 !important;background:#fff;"><option v-for="b in [-6,-5,-4,-3,-2,-1,0,1,2,3,4,5,6]" :key="'d'+b" :value="b">{{ b > 0 ? '+' : '' }}{{ b }}</option></select></label>
            <label>特防 <select v-model.number="spdBoost" style="color:#1f2430 !important;background:#fff;"><option v-for="b in [-6,-5,-4,-3,-2,-1,0,1,2,3,4,5,6]" :key="'spd'+b" :value="b">{{ b > 0 ? '+' : '' }}{{ b }}</option></select></label>
          </div>
        </div>

        <div class="card">
          <div class="card-hd">🟦 防守方</div>
          <select v-model="def" style="color:#1f2430 !important;background:#fff;">
            <option :value="null" disabled>选择宝可梦</option>
            <option v-for="s in roster" :key="s.no + '-' + s.formIdx" :value="s">{{ s.name }}</option>
          </select>
          <div class="row2">
            <label>等级 <input type="number" v-model.number="defLv" min="1" max="100" style="color:#1f2430;background:#fff;"/></label>
          </div>
          <div v-if="def" class="def-info">
            <span v-for="t in (def.types || '').split(',').filter(Boolean)" :key="t" class="chip" :style="{ background: tc(t) }">{{ t }}</span>
          </div>
          <div v-if="def" class="ev-block">
            <div class="ev-hd">努力值分配（已按常见耐久配置预填）
              <span class="ev-total" :class="{ over: evTotal(defEvs) > 508 }">合计 {{ evTotal(defEvs) }}/508</span>
            </div>
            <div class="ev-grid">
              <label v-for="[k, label] in EV_NAMES" :key="'de' + k">{{ label }}
                <input type="number" v-model.number="defEvs[k]" min="0" max="252" step="4" />
              </label>
            </div>
          </div>
          <div class="hint" v-if="!def">选择防守方开始计算</div>
        </div>
      </div>

      <div class="result-pane">
        <div v-if="results.length" class="results">
          <div v-for="r in results" :key="r.move" class="result">
            <div class="res-top">
              <span class="mv">{{ r.move }}</span>
              <span class="tp" :style="{ background: tc(r.moveType) }">{{ r.moveType }}</span>
              <span class="cat">{{ r.category }}</span>
              <span class="eff" :class="{ resist: r.effectiveness < 1, super: r.effectiveness > 1 }">{{ r.effectivenessText }} x{{ r.effectiveness }}</span>
              <span class="verdict" v-if="verdictOf(r)" :style="{ background: verdictOf(r).c }">{{ verdictOf(r).t }}</span>
            </div>
            <div class="dmg-range">
              <span class="big">{{ r.minDamage }} ~ {{ r.maxDamage }}</span>
              <span class="pct">{{ r.hpPercentMin }}% ~ {{ r.hpPercentMax }}%</span>
              <span class="hp">对方 HP {{ r.defenderMaxHp }}</span>
              <span class="hp">攻方输出 {{ r.atkUsed }} · 守方防御 {{ r.defUsed }}</span>
            </div>
            <div class="bar-row">
              <div class="track big"><div class="fill" :class="{ ko: r.maxDamage >= r.defenderMaxHp }" :style="{ width: Math.min(100, r.maxDamage / r.defenderMaxHp * 100) + '%' }"></div></div>
              <span class="bar-label">最高 {{ r.maxDamage }} / HP {{ r.defenderMaxHp }}</span>
            </div>
            <div class="mods" v-if="r.mods">
              <span v-for="(v, k) in r.mods" :key="k" class="m">{{ v }}</span>
            </div>
          </div>
        </div>
        <div v-else-if="loading" class="loading">计算中…</div>
        <div v-else class="empty">选择攻击方/招式/防守方后自动计算</div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.page { padding: 18px; max-width: 1200px; margin: 0 auto; min-height: 100vh; }
.tabs { display: flex; gap: 8px; margin-bottom: 12px; }
.tabs button { border: 1px solid #d1d5db; background: #fff; border-radius: 999px; padding: 7px 18px; font-size: 13px; cursor: pointer; font-weight: 700; }
.tabs button.on { background: #3b6fe0; color: #fff; border-color: #3b6fe0; }
.title { margin: 0 0 14px; }
.layout { display: grid; grid-template-columns: 420px 1fr; gap: 14px; align-items: start; }
.cfg { display: flex; flex-direction: column; gap: 12px; }
.card { background: #fff; border-radius: 14px; padding: 14px; box-shadow: 0 1px 4px rgba(0,0,0,.07); }
.card-hd { font-weight: 800; margin-bottom: 10px; font-size: 14px; }
.card select, .card input[type="number"] { padding: 7px 10px; border: 1px solid #d1d5db; border-radius: 8px; margin-bottom: 8px; font-size: 13px; }
.row2 { display: flex; gap: 10px; flex-wrap: wrap; margin-bottom: 6px; }
.row2 label { font-size: 12px; color: #4b5563; display: flex; align-items: center; gap: 5px; }
.row2 select { width: auto !important; margin: 0 !important; }
.row2 input[type="number"] { width: 56px !important; margin: 0 !important; }
.moves-chips { display: flex; flex-wrap: wrap; gap: 6px; max-height: 300px; overflow: auto; margin-bottom: 8px; }
.mc { cursor: pointer; }
.mch { display: flex; flex-direction: column; background: #f8fafc; border: 2px solid; border-radius: 8px; padding: 5px 10px; font-size: 12px; min-width: 84px; }
.mch b { font-size: 13px; }
.mch small { font-size: 10px; }
.mc.on .mch { background: #dbeafe; box-shadow: 0 0 0 2px #3b6fe0; }
.def-info { display: flex; gap: 6px; margin-top: 6px; }
.chip { color: #fff; font-size: 11px; padding: 2px 10px; border-radius: 999px; }
.hint, .empty, .loading { color: #9ca3af; text-align: center; padding: 40px; font-size: 14px; }
.ev-block { margin: 8px 0 4px; padding: 10px; background: #f8fafc; border-radius: 8px; }
.ev-hd { font-size: 12px; font-weight: 700; color: #4b5563; margin-bottom: 8px; display: flex; justify-content: space-between; align-items: center; gap: 8px; }
.ev-total { font-weight: 700; color: #16a34a; }
.ev-total.over { color: #dc2626; }
.ev-grid { display: grid; grid-template-columns: repeat(6, 1fr); gap: 6px; }
.ev-grid label { font-size: 11px; color: #4b5563; display: flex; flex-direction: column; gap: 3px; align-items: center; }
.ev-grid input { width: 100%; padding: 5px 4px; border: 1px solid #d1d5db; border-radius: 6px; font-size: 12px; color: #1f2430 !important; background: #fff; text-align: center; }
.result-pane { display: flex; flex-direction: column; gap: 12px; }
.results { display: flex; flex-direction: column; gap: 10px; }
.result { background: #fff; border-radius: 14px; padding: 14px 16px; box-shadow: 0 1px 4px rgba(0,0,0,.07); }
.res-top { display: flex; gap: 8px; align-items: center; flex-wrap: wrap; }
.mv { font-weight: 800; font-size: 16px; }
.tp { color: #fff; font-size: 11px; padding: 2px 9px; border-radius: 999px; font-weight: 700; }
.cat { font-size: 12px; color: #6b7280; }
.eff { font-size: 12px; font-weight: 700; }
.eff.resist { color: #16a34a; }
.eff.super { color: #dc2626; }
.verdict { color: #fff; font-size: 12px; font-weight: 800; border-radius: 999px; padding: 4px 12px; }
.dmg-range { display: flex; gap: 16px; align-items: baseline; margin: 12px 0; }
.big { font-size: 26px; font-weight: 900; color: #111827; }
.pct { font-size: 14px; color: #3b6fe0; font-weight: 700; }
.hp { font-size: 12px; color: #9ca3af; }
.bar-row { display: flex; align-items: center; gap: 10px; margin: 10px 0; }
.track.big { flex: 1; background: #eef1f6; border-radius: 8px; height: 18px; overflow: hidden; }
.track.big .fill { height: 100%; background: linear-gradient(90deg,#69c0ff,#1890ff); border-radius: 8px; }
.track.big .fill.ko { background: linear-gradient(90deg,#ff7875,#d9363e); }
.bar-label { font-size: 13px; font-weight: 700; color: #6b7280; }
.mods { margin-top: 10px; font-size: 12px; color: #6b7280; display: flex; gap: 8px; flex-wrap: wrap; }
.m { background: #f3f4f6; border-radius: 999px; padding: 2px 10px; }
.team-panel { background: #fff; border-radius: 14px; padding: 16px; box-shadow: 0 1px 4px rgba(0,0,0,.07); }
.team-panel textarea { width: 100%; min-height: 140px; border: 1px solid #d1d5db; border-radius: 8px; padding: 10px; font-family: monospace; font-size: 13px; }
.go { margin-top: 8px; background: #3b6fe0; color: #fff; border: 0; border-radius: 8px; padding: 8px 18px; font-weight: 700; cursor: pointer; }
.team-err { color: #dc2626; margin-top: 6px; font-size: 13px; }
.team-result { margin-top: 10px; display: flex; flex-wrap: wrap; gap: 8px; }
.team-mon { background: #eef2ff; border-radius: 999px; padding: 5px 14px; font-size: 13px; font-weight: 600; }
</style>
