<script setup>
import { ref, computed, watch, onMounted } from 'vue'
import AppIcon from '../components/AppIcon.vue'
import { api } from '../api'
import { typeColor } from '../theme/types'

const emit = defineEmits(['select'])
const roster = ref([])
const attacker = ref(null), allMoves = ref([]), selMoves = ref([])
const atkPreset = ref('max'), defPreset = ref('bulky'), weather = ref(''), terrain = ref('')
const atkBoost = ref(0), spaBoost = ref(0)
const atkAbility = ref(''), atkItem = ref(''), defAbility = ref(''), defItem = ref('')
const combatOptions = ref({ abilities: [], items: [], weathers: [], terrains: [], natures: [] })
const atkNature = ref(''), customOn = ref(false)
const evText = ref({ hp: '', atk: '', def: '', spa: '', spd: '', spe: '' })
const baseText = ref({ hp: '', atk: '', def: '', spa: '', spd: '', spe: '' })
const EV_NAMES = [['hp', 'HP'], ['atk', '攻击'], ['def', '防御'], ['spa', '特攻'], ['spd', '特防'], ['spe', '速度']]
const NATURES = [
  ['', '无性格修正'], ['adamant', '固执 攻↑ 特攻↓'], ['modest', '内敛 特攻↑ 攻↓'],
  ['jolly', '爽朗 速↑ 特攻↓'], ['timid', '胆小 速↑ 攻↓'], ['bold', '大胆 防↑ 攻↓'],
  ['impish', '淘气 防↑ 特攻↓'], ['calm', '温和 特防↑ 攻↓'], ['careful', '慎重 特防↑ 攻↓'],
  ['naive', '天真 速↑ 特防↓'], ['hasty', '急躁 速↑ 防↓'],
]
const res = ref(null), tab = ref('not'), loading = ref(false), error = ref('')
const targetQuery = ref(''), moveQuery = ref(''), dirty = ref(false)
const moveKey = m => m.moveNo > 0 ? 'n:' + m.moveNo : 'name:' + m.name

function numDict(d) {
  const out = {}
  let any = false
  for (const [k, v] of Object.entries(d)) if (v !== '' && v !== null && !isNaN(+v)) { out[k] = +v; any = true }
  return any ? out : null
}
const customSpTotal = computed(() => {
  const d = numDict(evText.value)
  return d ? Object.values(d).reduce((a, v) => a + Math.max(0, Math.min(32, v)), 0) : 0
})
const customSpOver = computed(() => customOn.value && customSpTotal.value > 66)
const filteredMoves = computed(() => {
  const q = moveQuery.value.trim()
  return allMoves.value.filter(m =>
    (!q || m.name.includes(q) || (m.type || '').includes(q) || (m.description || '').includes(q))
  ).sort((a, b) => (b.isDamaging ? 1 : 0) - (a.isDamaging ? 1 : 0) || (b.powerValue || 0) - (a.powerValue || 0))
})

async function load() {
  try {
    const r = await api.roster()
    roster.value = r.items || []
  } catch { roster.value = [] }
  try {
    combatOptions.value = await api.combatOptions()
  } catch { /* keep static fallback */ }
  if (!res.value && attacker.value) run()
}

let pickSeq = 0
async function pick(s) {
  if (!s) return
  const seq = ++pickSeq
  attacker.value = s
  allMoves.value = []
  selMoves.value = []
  res.value = null
  error.value = ''
  dirty.value = false
  atkAbility.value = ''
  atkItem.value = ''
  atkNature.value = ''
  try {
    const d = await api.detail(s.no)
    if (seq !== pickSeq) return
    const map = new Map()
    for (const k of ['learnableMoves', 'machineMoves', 'eggMoves'])
      for (const m of (d[k] || [])) {
        const prev = map.get(m.name)
        if (!prev) { map.set(m.name, { ...m, sources: [...(m.sources || [])] }); continue }
        prev.sources = [...new Set([...(prev.sources || []), ...(m.sources || [])])]
      }
    const list = [...map.values()]
    allMoves.value = list
    let picks = []
    try {
      const g = await api.opggUsage(s.no)
      if (seq !== pickSeq) return
      if (g && g.found) {
        picks = (g.data.moves || []).slice(0, 4).map(t => list.find(m => m.name === t.name)).filter(Boolean).map(moveKey)
        const ab = (g.data.abilities || [])[0]
        const oa = ab && combatOptions.value.abilities.find(x => x.label === ab.name)
        if (oa) atkAbility.value = oa.key
        const it = (g.data.items || [])[0]
        const oi = it && combatOptions.value.items.find(x => x.label === it.name)
        if (oi) atkItem.value = oi.key
      }
    } catch { /* fall back to STAB */ }
    if (!picks.length) {
      picks = list.filter(m => m.isDamaging).slice(0, 4).map(moveKey)
    }
    selMoves.value = picks.slice(0, 4)
  } catch { if (seq === pickSeq) allMoves.value = [] }
}

let runSeq = 0
let runAbort = null
async function run() {
  if (!attacker.value) return
  if (customSpOver.value) {
    error.value = `自定义 SP 超出 66 点预算（当前 ${customSpTotal.value}）。`
    return
  }
  const seq = ++runSeq
  runAbort?.abort()
  runAbort = new AbortController()
  loading.value = true
  error.value = ''
  try {
    const chosen = selMoves.value
      .map(k => allMoves.value.find(m => moveKey(m) === k))
      .filter(Boolean)
    const moveNos = chosen.map(m => m.moveNo).filter(no => no > 0)
    if (!moveNos.length) throw new Error('所选招式无法解析编号，请重新选择。')
    const body = {
      attackerNo: attacker.value.no,
      attackerForm: attacker.value.formIdx || 0,
      attackerFormKey: attacker.value.formKey || null,
      moveNos,
      level: 50,
      atkPreset: atkPreset.value,
      defPreset: defPreset.value,
      weather: weather.value || null,
      terrain: terrain.value || null,
      atkBoost: +atkBoost.value,
      spaBoost: +spaBoost.value,
      attackerAbility: atkAbility.value || null,
      attackerItem: atkItem.value || null,
      defenderAbility: defAbility.value || null,
      defenderItem: defItem.value || null,
    }
    if (customOn.value) {
      const evs = numDict(evText.value), base = numDict(baseText.value)
      if (evs) body.atkSp = Object.fromEntries(Object.entries(evs).map(([k, v]) => [k, Math.min(32, Math.max(0, v))]))
      if (atkNature.value) body.atkNature = atkNature.value
      if (base) body.atkBase = base
    }
    const out = await api.coverageDuel(body, runAbort.signal)
    if (seq !== runSeq) return
    res.value = out
    dirty.value = false
  } catch (e) {
    if (seq !== runSeq) return
    res.value = null
    error.value = e.name === 'AbortError' ? '' : (e.message || '计算失败')
  } finally {
    if (seq === runSeq) loading.value = false
  }
}

const koList = computed(() => (res.value?.targets || []).filter(t => t.win))
const notList = computed(() => (res.value?.targets || []).filter(t => !t.win))
const currentList = computed(() => {
  const base = tab.value === 'ko' ? koList.value : tab.value === 'not' ? notList.value : (res.value?.targets || [])
  const q = targetQuery.value.trim()
  return q ? base.filter(t => (t.nameZh || '').includes(q) || (t.types || '').includes(q)) : base
})
const currentLabel = computed(() => tab.value === 'ko' ? '打得过' : tab.value === 'not' ? '打不过' : '全部目标')
const winRate = computed(() => {
  const n = res.value?.targets?.length || 0
  return n ? Math.round(koList.value.length / n * 100) : 0
})

const imgSrc = no => api.imageUrl(no)
const atkTypes = computed(() => (attacker.value?.types || '').split(',').filter(Boolean))

watch(selMoves, v => {
  if (v.length > 4) selMoves.value = v.slice(0, 4)
  if (res.value) dirty.value = true
})
watch([atkPreset, defPreset, weather, terrain, atkBoost, spaBoost, atkAbility, atkItem, defAbility, defItem, atkNature, customOn, evText, baseText], () => {
  if (res.value) dirty.value = true
}, { deep: true })
onMounted(load)
</script>

<template>
  <div class="coverage page">
    <header class="page-head">
      <div class="ph-tx">
        <h1 class="page-title">打击面</h1>
        <p class="page-sub">冠军双打环境 · 两回合胜负规则 · 逐只计算最佳招式与剩余 HP</p>
      </div>
      <div class="page-actions">
        <button class="btn primary" :disabled="loading || !attacker || customSpOver" @click="run()">
          <span v-if="loading" class="spinner tiny"></span>
          <AppIcon v-else name="target" :size="15" />
          {{ loading ? '计算中…' : dirty ? '参数已变化 · 重算' : '计算打击面' }}
        </button>
      </div>
    </header>

    <div class="coverage-grid">
      <!-- configuration -->
      <div class="config">
        <section class="panel">
          <div class="panel-hd"><span class="dot"></span>攻击方<span class="hd-note">ATTACKER</span></div>
          <div class="panel-bd">
            <select v-model="attacker" @change="pick(attacker)" aria-label="选择攻击方">
              <option :value="null" disabled>选择宝可梦（含形态）</option>
              <option v-for="s in roster" :key="s.no + '-' + s.formIdx" :value="s">{{ s.name }}</option>
            </select>

            <div v-if="attacker" class="attacker-preview">
              <span class="ap-art"><img :src="imgSrc(attacker.no)" :alt="attacker.name" loading="lazy" @error="e => e.target.style.display = 'none'" /></span>
              <div class="ap-meta">
                <b>{{ attacker.name }}</b>
                <div class="ap-types">
                  <span v-for="t in atkTypes" :key="t" class="type-tag" :style="{ background: typeColor(t) }">{{ t }}</span>
                </div>
              </div>
              <span class="ap-code num">#{{ String(attacker.no).padStart(4, '0') }}</span>
            </div>
            <p v-else class="mini-hint">尚未选择攻击方。</p>
          </div>
        </section>

        <section class="panel">
          <div class="panel-hd"><span class="dot signal"></span>招式<span class="hd-note"><b>{{ selMoves.length }}</b> / 4 · {{ filteredMoves.length }}</span></div>
          <div class="panel-bd">
            <div v-if="allMoves.length" class="move-tools">
              <div class="search-box small">
                <AppIcon name="search" :size="13" />
                <input v-model="moveQuery" placeholder="搜索招式 / 属性 / 效果…" aria-label="搜索招式" />
              </div>
            </div>
            <div v-if="allMoves.length" class="move-picker">
              <label
                v-for="m in filteredMoves" :key="moveKey(m)"
                class="move-option" :class="{ on: selMoves.includes(moveKey(m)), status: !m.isDamaging }"
                :style="{ '--tc': typeColor(m.type) }"
              >
                <input type="checkbox" :value="moveKey(m)" v-model="selMoves" :disabled="!m.isDamaging" />
                <span class="mo-type"></span>
                <span class="mo-tx">
                  <b>{{ m.name }}</b>
                  <small><i :style="{ color: typeColor(m.type) }">{{ m.type }}</i> · {{ m.category }} · {{ m.powerText || '—' }}</small>
                  <small v-if="m.description" class="mo-desc">{{ m.description }}</small>
                </span>
                <span class="mo-check"><AppIcon name="check" :size="11" :stroke="3" /></span>
              </label>
            </div>
            <div v-else class="mini-hint">先选择攻击方，载入可用招式。</div>
          </div>
        </section>

        <section class="panel">
          <div class="panel-hd"><span class="dot data"></span>参数<span class="hd-note">RULES</span></div>
          <div class="panel-bd">
            <div class="field-grid">
              <label class="field"><span>攻方配置</span>
                <select v-model="atkPreset">
                  <option value="max">满攻 · HP2 双攻32</option>
                  <option value="physical">物攻 · HP2 攻32 速32</option>
                  <option value="special">特攻 · HP2 特攻32 速32</option>
                  <option value="none">无 SP</option>
                </select>
              </label>
              <label class="field"><span>防守方</span>
                <select v-model="defPreset">
                  <option value="bulky">耐久 · HP32 双防17</option>
                  <option value="hp32">HP32</option>
                  <option value="physwall">物盾 · HP32 防32</option>
                  <option value="spcwall">特盾 · HP32 特防32</option>
                  <option value="physical">物攻 · HP32 攻32</option>
                  <option value="special">特攻 · HP32 特攻32</option>
                  <option value="speedy">速攻 · HP32 速32</option>
                  <option value="none">无 SP</option>
                </select>
              </label>
              <label class="field"><span>天气</span>
                <select v-model="weather">
                  <option v-for="o in combatOptions.weathers" :key="'cow' + o.key" :value="o.key">{{ o.label }}</option>
                </select>
              </label>
              <label class="field"><span>场地</span>
                <select v-model="terrain">
                  <option v-for="o in combatOptions.terrains" :key="'cot' + o.key" :value="o.key">{{ o.label }}</option>
                </select>
              </label>
              <label class="field"><span>物攻强化</span>
                <select v-model="atkBoost"><option v-for="b in [-2,-1,0,1,2,3,4,5,6]" :key="'ab' + b" :value="b">{{ b > 0 ? '+' : '' }}{{ b }}</option></select>
              </label>
              <label class="field"><span>特攻强化</span>
                <select v-model="spaBoost"><option v-for="b in [-2,-1,0,1,2,3,4,5,6]" :key="'sb' + b" :value="b">{{ b > 0 ? '+' : '' }}{{ b }}</option></select>
              </label>
              <label class="field"><span>攻方特性</span>
                <select v-model="atkAbility"><option v-for="o in combatOptions.abilities" :key="'ca' + o.key" :value="o.key">{{ o.label }}</option></select>
              </label>
              <label class="field"><span>攻方道具</span>
                <select v-model="atkItem"><option v-for="o in combatOptions.items" :key="'ci' + o.key" :value="o.key">{{ o.label }}</option></select>
              </label>
              <label class="field"><span>守方特性</span>
                <select v-model="defAbility"><option v-for="o in combatOptions.abilities" :key="'cda' + o.key" :value="o.key">{{ o.label }}</option></select>
              </label>
              <label class="field"><span>守方道具</span>
                <select v-model="defItem"><option v-for="o in combatOptions.items" :key="'cdi' + o.key" :value="o.key">{{ o.label }}</option></select>
              </label>
            </div>

            <label class="custom-toggle">
              <input type="checkbox" v-model="customOn" />
              <span>自定义 SP / 性格 / 种族值</span>
              <AppIcon :name="customOn ? 'chev-up' : 'chev-down'" :size="13" />
            </label>

            <div v-if="customOn" class="custom-box">
              <label class="field"><span>性格</span>
                <select v-model="atkNature">
                  <option v-for="[v, label] in NATURES" :key="v" :value="v">{{ label }}</option>
                </select>
              </label>
              <div class="mini-title">SP（0–32）</div>
              <div class="mini-grid">
                <label v-for="[k, label] in EV_NAMES" :key="'ev-' + k">{{ label }}
                  <input v-model="evText[k]" type="number" min="0" max="32" placeholder="0" />
                </label>
              </div>
              <p class="mini-hint" :class="{ 'sp-bad': customSpOver }">
                SP 单项 0–32 · 总预算 66 · 当前 {{ customSpTotal }}<template v-if="customSpOver">（已超预算，计算将暂停）</template>
              </p>
              <div class="mini-title">种族值覆盖（留空用图鉴值）</div>
              <div class="mini-grid">
                <label v-for="[k, label] in EV_NAMES" :key="'bs-' + k">{{ label }}
                  <input v-model="baseText[k]" type="number" min="1" max="255" placeholder="—" />
                </label>
              </div>
              <p class="mini-hint">两回合内无法击倒的对手都计为「打不过」。变化招式不进入伤害列表。</p>
            </div>
          </div>
        </section>
      </div>

      <!-- results -->
      <div class="report">
        <section class="scoreboard">
          <div class="score-main">
            <span class="data-label">MATCHUP RECORD</span>
            <div class="record num">
              <b class="w">{{ koList.length }}</b><span>W</span>
              <i>/</i>
              <b class="l">{{ notList.length }}</b><span>L</span>
            </div>
            <p class="score-sub">
              {{ res?.targets?.length || 0 }} 只环境目标
              <template v-if="res"> · 胜率 {{ winRate }}%</template>
            </p>
          </div>

          <div class="score-side">
            <div class="winrate num">{{ winRate }}<small>%</small></div>
            <div class="meter" :title="'能打过 ' + koList.length + ' / ' + (res?.targets?.length || 0)">
              <span class="m-win" :style="{ width: winRate + '%' }"></span>
            </div>
          </div>

          <div class="score-tabs" role="tablist" aria-label="结果筛选">
            <button :class="{ on: tab === 'not' }" @click="tab = 'not'">打不过 <b class="num">{{ notList.length }}</b></button>
            <button :class="{ on: tab === 'ko' }" @click="tab = 'ko'">打得过 <b class="num">{{ koList.length }}</b></button>
            <button :class="{ on: tab === 'all' }" @click="tab = 'all'">全部 <b class="num">{{ res?.targets?.length || 0 }}</b></button>
          </div>
        </section>

        <section class="panel report-list">
          <div class="panel-hd">
            <span class="dot" :class="tab === 'ko' ? '' : tab === 'all' ? 'data' : 'signal'"></span>
            {{ currentLabel }}
            <span class="hd-note">{{ currentList.length }} 只</span>
            <div class="target-search">
              <AppIcon name="search" :size="12" />
              <input v-model="targetQuery" placeholder="筛选目标 / 属性…" aria-label="筛选目标" />
            </div>
          </div>

          <div v-if="dirty" class="dirty-note">参数或招式已变化，当前榜单是上一次计算的结果。<button class="btn signal sm" @click="run()">立即重算</button></div>
          <div v-if="res?.note" class="info-note">{{ res.note }}</div>
          <div v-if="res?.warnings?.length" class="warn-note">
            <span v-for="(w, i) in res.warnings" :key="i">{{ w }}</span>
          </div>

          <div v-if="error" class="empty-state">
            <div class="big">计算失败</div>
            <p class="hint">{{ error }}</p>
          </div>
          <div v-else-if="!res" class="empty-state">
            <div class="big">尚未计算打击面</div>
            <p class="hint">选择攻击方与最多 4 个招式，然后点击「计算打击面」。</p>
          </div>

          <div v-else-if="!currentList.length" class="empty-state">
            <div class="big">{{ targetQuery ? '没有匹配的目标' : (tab === 'ko' ? '没有能打过的对手' : tab === 'all' ? '没有可计算的目标' : '没有打不过的对手') }}</div>
            <p class="hint">{{ targetQuery ? '换个关键词。' : '换一组招式或调整参数再算一次。' }}</p>
          </div>

          <div v-else class="ledger">
            <div class="ledger-head" aria-hidden="true">
              <span></span>
              <span>宝可梦</span>
              <span>最佳招式</span>
              <span>剩余 HP</span>
              <span>回合</span>
              <span></span>
            </div>
            <div
              v-for="t in currentList" :key="t.no + '-' + (t.formIdx || 0)"
              class="ledger-row" :class="{ lose: !t.win }"
              :style="{ '--pa': typeColor((t.types || '').split(',')[0]) }"
              role="button" tabindex="0"
              @click="emit('select', t.no)"
              @keydown.enter.prevent="emit('select', t.no)"
            >
              <span class="row-art">
                <img :src="imgSrc(t.no)" :alt="t.nameZh" loading="lazy" @error="e => e.target.style.visibility = 'hidden'" />
              </span>
              <span class="row-who">
                <b>{{ t.nameZh }}</b>
                <span class="row-types">
                  <span v-for="ty in (t.types || '').split(',').filter(Boolean)" :key="ty" class="type-tag" :style="{ background: typeColor(ty) }">{{ ty }}</span>
                </span>
              </span>
              <span class="row-move">
                <small>最佳招式</small>
                <b>{{ t.bestMove }}</b>
              </span>
              <span class="row-hp">
                <span class="hp-track"><i :style="{ width: Math.min(100, t.myHpPct || 0) + '%' }"></i></span>
                <span class="hp-val num">{{ t.win ? Math.round(t.myHpPct) + '%' : '—' }}</span>
              </span>
              <span class="row-turns num">{{ t.turns }}<small>R</small></span>
              <span class="stamp" :class="t.win ? 'win' : 'lose'">{{ t.win ? 'WIN' : 'LOSE' }}</span>
            </div>
          </div>
        </section>
      </div>
    </div>
  </div>
</template>

<style scoped>
.coverage-grid {
  display: grid;
  grid-template-columns: minmax(0, 384px) minmax(0, 1fr);
  gap: 14px;
  align-items: start;
}
.config { display: flex; flex-direction: column; gap: 12px; }
.config .panel-bd { padding: 14px; }
.config select { width: 100%; }

.attacker-preview {
  display: flex;
  align-items: center;
  gap: 11px;
  margin-top: 11px;
  padding: 8px 10px;
  border: 1px solid var(--line);
  background: var(--surface-2);
}
.ap-art {
  width: 52px;
  height: 52px;
  flex: none;
  display: flex;
  align-items: center;
  justify-content: center;
  background: var(--surface);
  border: 1px solid var(--line);
}
.ap-art img { width: 48px; height: 48px; object-fit: contain; }
.ap-meta { flex: 1; min-width: 0; }
.ap-meta b { font-size: 13.5px; font-weight: 800; }
.ap-types { display: flex; gap: 4px; margin-top: 4px; flex-wrap: wrap; }
.ap-code { font-family: var(--font-mono); font-size: 9px; color: var(--ink-4); align-self: flex-start; }

.move-tools { margin-bottom: 7px; }
.move-tools .search-box.small { width: 100%; height: 30px; }
.move-tools .search-box.small input { font-size: 11px; }
.move-picker {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 5px;
  max-height: 292px;
  overflow-y: auto;
  padding-right: 2px;
}
.move-option {
  position: relative;
  display: flex;
  align-items: stretch;
  gap: 7px;
  min-width: 0;
  padding: 6px 22px 6px 6px;
  border: 1px solid var(--line);
  background: var(--surface);
  cursor: pointer;
  transition: border-color .14s, background .14s;
}
.move-option:hover { border-color: var(--line-strong); background: var(--surface-2); }
.move-option.on { border-color: var(--pitch); background: var(--pitch-wash); }
.move-option.status { opacity: .55; cursor: not-allowed; }
.move-option.status:hover { border-color: var(--line); background: var(--surface); }
.move-option input { display: none; }
.mo-type { width: 3px; flex: none; background: var(--tc); }
.mo-tx { display: flex; flex-direction: column; gap: 1px; min-width: 0; }
.mo-tx b { font-size: 11.5px; font-weight: 700; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.mo-tx small { font-size: 9.5px; color: var(--ink-3); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.mo-tx small.mo-desc { color: var(--ink-4); font-size: 9px; }
.mo-tx i { font-style: normal; font-weight: 700; }
.mo-check {
  position: absolute; right: 5px; top: 5px;
  color: var(--pitch); opacity: 0; transform: scale(.7);
  transition: opacity .14s, transform .14s;
}
.move-option.on .mo-check { opacity: 1; transform: none; }

.field-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 9px; }
.field { display: flex; flex-direction: column; gap: 4px; min-width: 0; }
.field > span { font-family: var(--font-mono); font-size: 9px; font-weight: 600; color: var(--ink-3); }
.field select { height: 34px; font-size: 12px; }

.custom-toggle {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-top: 12px;
  padding-top: 11px;
  border-top: 1px solid var(--line);
  font-size: 12px;
  font-weight: 650;
  color: var(--ink-2);
  cursor: pointer;
}
.custom-toggle .app-ico { margin-left: auto; color: var(--ink-3); }
.custom-box { margin-top: 10px; padding: 11px; border: 1px solid var(--line); background: var(--surface-2); animation: fade-up .18s ease both; }
.custom-box .field { margin-bottom: 9px; }
.mini-title { font-family: var(--font-mono); font-size: 8.5px; font-weight: 600; color: var(--ink-3); margin: 9px 0 5px; }
.mini-grid { display: grid; grid-template-columns: repeat(3, 1fr); gap: 6px; }
.mini-grid label { display: flex; flex-direction: column; gap: 3px; font-size: 10px; color: var(--ink-3); }
.mini-grid input { width: 100%; height: 27px; padding: 2px 6px; font-size: 11px; }
.mini-hint { margin-top: 9px; font-size: 10.5px; color: var(--ink-3); }
.mini-hint.sp-bad { color: var(--bad); font-weight: 650; }
.dirty-note {
  display: flex; align-items: center; gap: 10px; flex-wrap: wrap;
  padding: 7px 14px;
  border-bottom: 1px solid var(--line);
  background: var(--warn-soft);
  color: var(--warn); font-size: 11px;
}
.dirty-note .btn { margin-left: auto; }
.info-note { padding: 7px 14px; border-bottom: 1px solid var(--line); background: var(--data-soft); color: var(--data); font-size: 11px; }
.warn-note { display: flex; flex-direction: column; gap: 2px; padding: 7px 14px; border-bottom: 1px solid var(--line); background: var(--warn-soft); color: var(--warn); font-size: 10px; }
.warn-note span::before { content: "! "; font-family: var(--font-mono); }

/* ---------- scoreboard ---------- */
.report { min-width: 0; display: flex; flex-direction: column; gap: 12px; }
.scoreboard {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 190px;
  gap: 16px;
  padding: 16px 18px;
  background:
    radial-gradient(80% 120% at 100% 0%, rgba(237, 90, 44, .18), transparent 58%),
    var(--dark);
  border: 1px solid var(--dark-line);
  color: var(--dark-ink);
  clip-path: polygon(0 0, calc(100% - 18px) 0, 100% 18px, 100% 100%, 0 100%);
}
.score-main .data-label { color: rgba(255, 255, 255, .42); }
.record { display: flex; align-items: baseline; gap: 5px; margin-top: 3px; }
.record b { font-family: var(--font-disp); font-size: 42px; font-weight: 700; line-height: 1; letter-spacing: -.03em; }
.record b.w { color: #fff; }
.record b.l { color: rgba(255, 255, 255, .48); }
.record span { font-family: var(--font-mono); font-size: 10px; color: rgba(255, 255, 255, .42); margin-right: 8px; }
.record i { font-style: normal; font-family: var(--font-disp); font-size: 22px; color: rgba(255, 255, 255, .2); margin: 0 4px; }
.score-sub { margin-top: 5px; font-size: 11px; color: rgba(255, 255, 255, .48); }
.score-side { display: flex; flex-direction: column; justify-content: center; gap: 8px; }
.winrate { font-family: var(--font-disp); font-size: 36px; font-weight: 700; line-height: 1; text-align: right; }
.winrate small { font-size: 14px; color: var(--dark-muted); }
.meter { height: 8px; background: rgba(255, 255, 255, .12); overflow: hidden; }
.m-win { display: block; height: 100%; background: var(--signal); transition: width .3s ease; }
.score-tabs { grid-column: 1 / -1; display: flex; gap: 2px; padding-top: 8px; border-top: 1px solid var(--dark-line); }
.score-tabs button {
  display: inline-flex;
  align-items: center;
  gap: 7px;
  padding: 5px 12px;
  border: 0;
  background: transparent;
  color: var(--dark-muted);
  font-size: 11.5px;
  font-weight: 700;
  cursor: pointer;
}
.score-tabs button:hover { color: #fff; }
.score-tabs button.on { background: rgba(255, 255, 255, .08); color: #fff; }
.score-tabs b { font-family: var(--font-mono); font-size: 9.5px; font-weight: 600; color: var(--signal); }

/* ---------- list ---------- */
.report-list { overflow: hidden; }
.report-list .panel-hd { gap: 8px; }
.target-search {
  margin-left: auto;
  display: flex;
  align-items: center;
  gap: 5px;
  height: 27px;
  padding: 0 8px;
  border: 1px solid var(--line);
  background: var(--surface);
  color: var(--ink-3);
}
.target-search input { width: 110px; border: 0; background: transparent; outline: none; font-size: 11px; padding: 0; }
.ledger { width: 100%; }
.ledger-head {
  display: grid;
  grid-template-columns: 44px minmax(120px, 1fr) minmax(90px, .8fr) minmax(108px, 1fr) 52px 64px;
  gap: 10px;
  align-items: center;
  padding: 7px 14px;
  background: var(--surface-2);
  border-top: 1px solid var(--line);
  border-bottom: 1px solid var(--line);
  font-family: var(--font-mono);
  font-size: 8.5px;
  font-weight: 600;
  color: var(--ink-3);
  letter-spacing: .04em;
}
.ledger-row {
  position: relative;
  display: grid;
  grid-template-columns: 44px minmax(120px, 1fr) minmax(90px, .8fr) minmax(108px, 1fr) 52px 64px;
  gap: 10px;
  align-items: center;
  padding: 6px 14px;
  border-bottom: 1px solid var(--line);
  cursor: pointer;
  transition: background .13s;
}
.ledger-row:last-child { border-bottom: 0; }
.ledger-row::before {
  content: "";
  position: absolute;
  left: 0;
  top: 7px;
  bottom: 7px;
  width: 3px;
  background: var(--pa);
  opacity: 0;
  transition: opacity .13s;
}
.ledger-row:hover, .ledger-row:focus-visible { background: var(--surface-2); outline: none; }
.ledger-row:hover::before, .ledger-row:focus-visible::before { opacity: 1; }
.row-art { width: 38px; height: 38px; display: flex; align-items: center; justify-content: center; background: var(--surface-2); }
.row-art img { width: 38px; height: 38px; object-fit: contain; }
.row-who { display: flex; flex-direction: column; gap: 3px; min-width: 0; }
.row-who b { font-size: 13px; font-weight: 750; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.row-types { display: flex; gap: 3px; flex-wrap: wrap; }
.row-move { display: flex; flex-direction: column; min-width: 0; }
.row-move small { font-family: var(--font-mono); font-size: 8px; color: var(--ink-4); }
.row-move b { font-size: 11.5px; font-weight: 650; color: var(--ink-2); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.row-hp { display: flex; align-items: center; gap: 7px; }
.hp-track { flex: 1; height: 6px; background: rgba(17, 26, 21, .07); overflow: hidden; }
.hp-track i { display: block; height: 100%; background: var(--ok); transition: width .25s ease; }
.ledger-row.lose .hp-track i { background: var(--ink-4); }
.hp-val { min-width: 34px; text-align: right; font-family: var(--font-mono); font-size: 9.5px; color: var(--ink-3); }
.row-turns { text-align: center; font-family: var(--font-mono); font-size: 11px; color: var(--ink-2); }
.row-turns small { font-size: 8px; color: var(--ink-4); margin-left: 1px; }
.ledger-row .stamp { justify-self: end; font-size: 9px; padding: 1px 6px; }

@media (max-width: 1180px) {
  .coverage-grid { grid-template-columns: minmax(0, 340px) minmax(0, 1fr); }
  .ledger-head, .ledger-row { grid-template-columns: 38px minmax(110px, 1fr) minmax(82px, .8fr) 100px 48px 58px; gap: 8px; }
}
@media (max-width: 980px) {
  .coverage-grid { grid-template-columns: 1fr; }
  .scoreboard { grid-template-columns: minmax(0, 1fr) 160px; }
}
@media (max-width: 720px) {
  .scoreboard { grid-template-columns: 1fr; gap: 10px; }
  .score-side { flex-direction: row; align-items: center; gap: 12px; }
  .winrate { font-size: 28px; text-align: left; }
  .meter { flex: 1; }
  .ledger-head, .ledger-row { grid-template-columns: 36px minmax(0, 1fr) 52px 56px; gap: 8px; padding-left: 10px; padding-right: 10px; }
  .ledger-head > :nth-child(3), .ledger-head > :nth-child(4),
  .ledger-row > .row-move, .ledger-row > .row-hp { display: none; }
  .move-picker { grid-template-columns: 1fr 1fr; }
  .report-list .panel-hd { flex-wrap: wrap; }
  .target-search { display: flex; width: 100%; margin-left: 0; }
  .target-search input { width: 100%; }
}
</style>
