<script setup>
import { ref, computed, watch, onMounted } from 'vue'
import AppIcon from '../components/AppIcon.vue'
import { api } from '../api'
import { typeColor } from '../theme/types'

defineEmits(['select'])

const roster = ref([])
const atk = ref(null), def = ref(null), moves = ref([]), selMoves = ref([])
const atkLv = ref(50), defLv = ref(50)
const weather = ref(''), terrain = ref(''), item = ref(''), ability = ref(''), nature = ref('')
const defItem = ref(''), defAbility = ref(''), defNature = ref('')
const atkHp = ref(100), defHp = ref(100)
const atkBoost = ref(0), spaBoost = ref(0), defBoost = ref(0), spdBoost = ref(0)
const burned = ref(false), crit = ref(false)
const moveQuery = ref(''), moveCatFilter = ref('')
const combatOptions = ref({ abilities: [], items: [], natures: [], weathers: [], terrains: [] })

const EV_NAMES = [['hp', 'HP'], ['atk', '攻击'], ['def', '防御'], ['spa', '特攻'], ['spd', '特防'], ['spe', '速度']]
const SP_MAX = 32, SP_BUDGET = 66
const atkEvs = ref({ hp: 2, atk: 32, def: 0, spa: 0, spd: 0, spe: 32 })
const defEvs = ref({ hp: 32, atk: 0, def: 17, spa: 0, spd: 17, spe: 0 })
const evTotal = e => Object.values(e).reduce((a, v) => a + (isNaN(+v) ? 0 : Math.max(0, +v)), 0)
const atkSpTotal = computed(() => evTotal(atkEvs.value))
const defSpTotal = computed(() => evTotal(defEvs.value))
const spOver = computed(() => atkSpTotal.value > SP_BUDGET || defSpTotal.value > SP_BUDGET)
function clampSp(e, k) {
  const v = Math.round(+e[k] || 0)
  e[k] = Math.min(SP_MAX, Math.max(0, v))
}

const results = ref([]), loading = ref(false), calcError = ref('')
const tab = ref('damage')
const teamText = ref(''), teamResult = ref(null), teamErr = ref(''), teamBusy = ref(false)

const moveKey = m => m.moveNo > 0 ? 'n:' + m.moveNo : 'name:' + m.name
const filteredMoves = computed(() => {
  const q = moveQuery.value.trim()
  return moves.value.filter(m =>
    (!q || m.name.includes(q) || (m.type || '').includes(q) || (m.description || '').includes(q))
    && (!moveCatFilter.value || m.category === moveCatFilter.value)
  ).sort((a, b) => (b.isDamaging ? 1 : 0) - (a.isDamaging ? 1 : 0) || (b.powerValue || 0) - (a.powerValue || 0))
})
const BOOSTS = Array.from({ length: 13 }, (_, i) => i - 6)

async function load() {
  try {
    const r = await api.roster()
    roster.value = r.items || []
  } catch { roster.value = [] }
  try {
    combatOptions.value = await api.combatOptions()
  } catch { /* fall back to static select options */ }
}

let pickSeq = 0
async function pickAtk(s) {
  if (!s) return
  const seq = ++pickSeq
  atk.value = s
  moves.value = []
  selMoves.value = []
  results.value = []
  calcError.value = ''
  loading.value = false
  ability.value = ''
  item.value = ''
  nature.value = ''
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
    moves.value = list
    let picks = []
    try {
      const g = await api.opggUsage(s.no)
      if (seq !== pickSeq) return
      if (g && g.found) {
        const u = g.data
        picks = (u.moves || []).slice(0, 4).map(t => list.find(m => m.name === t.name)).filter(Boolean).map(moveKey)
        const ab = (u.abilities || [])[0]
        const optAb = ab && combatOptions.value.abilities.find(x => x.label === ab.name)
        if (optAb) ability.value = optAb.key
        const it = (u.items || [])[0]
        const optItem = it && combatOptions.value.items.find(x => x.label === it.name)
        if (optItem) item.value = optItem.key
        const na = (u.natures || [])[0]
        const optNat = na && combatOptions.value.natures.find(x => x.label.startsWith(na.name))
        if (optNat) nature.value = optNat.key
      }
    } catch { /* usage is optional */ }
    if (!picks.length) picks = list.filter(m => m.isDamaging).slice(0, 4).map(moveKey)
    selMoves.value = picks.slice(0, 4)
    applyDefaultSp(list, selMoves.value)
    calc()
  } catch {
    if (seq === pickSeq) moves.value = []
  }
}

function applyDefaultSp(list, keys) {
  const damaging = keys
    .map(k => list.find(m => moveKey(m) === k))
    .filter(m => m && m.isDamaging)
  const strongest = damaging.reduce((best, m) => (!best || (m.powerValue || 0) > (best.powerValue || 0) ? m : best), null)
  const spa = strongest?.category === '特殊'
  atkEvs.value = { hp: 2, atk: spa ? 0 : 32, def: 0, spa: spa ? 32 : 0, spd: 0, spe: 32 }
}

function pickDef(s) {
  def.value = s
  results.value = []
  calcError.value = ''
}

const canCalc = computed(() => atk.value && def.value && selMoves.value.length)
let calcSeq = 0
let calcAbort = null

async function calc() {
  if (!canCalc.value) { results.value = []; calcError.value = ''; return }
  if (spOver.value) {
    results.value = []
    calcError.value = `SP 超出 ${SP_BUDGET} 点预算：攻方 ${atkSpTotal.value}，守方 ${defSpTotal.value}。`
    return
  }
  const seq = ++calcSeq
  calcAbort?.abort()
  calcAbort = new AbortController()
  loading.value = true
  calcError.value = ''
  const base = {
    attackerNo: atk.value.no, attackerForm: atk.value.formIdx || 0,
    defenderNo: def.value.no, defenderForm: def.value.formIdx || 0,
    level: +atkLv.value, defenderLevel: +defLv.value,
    weather: weather.value || null, terrain: terrain.value || null,
    item: item.value || null, ability: ability.value || null, nature: nature.value || null,
    defenderItem: defItem.value || null, defenderAbility: defAbility.value || null, defenderNature: defNature.value || null,
    atkBoost: +atkBoost.value, spaBoost: +spaBoost.value, defBoost: +defBoost.value, spdBoost: +spdBoost.value,
    attackerBurned: burned.value, crit: crit.value,
    attackerHpPercent: Math.min(100, Math.max(1, +atkHp.value || 100)),
    defenderHpPercent: Math.min(100, Math.max(1, +defHp.value || 100)),
    atkSp: { ...atkEvs.value }, defSp: { ...defEvs.value },
  }
  try {
    const chosen = selMoves.value
      .slice(0, 4)
      .map(k => moves.value.find(m => moveKey(m) === k))
      .filter(Boolean)
    const resolved = chosen.map(m => m.moveNo).filter(no => no > 0)
    const outs = await Promise.all(
      resolved.map(no => api.damage({ ...base, moveNo: no }, calcAbort.signal).catch(() => null))
    )
    if (seq !== calcSeq) return
    results.value = outs.filter(Boolean)
    if (!results.value.length) calcError.value = '所选招式无法计算（可能为变化招式或不存在的编号）。'
  } catch (e) {
    if (seq === calcSeq) calcError.value = e.message || '计算失败'
  } finally {
    if (seq === calcSeq) loading.value = false
  }
}

watch(selMoves, v => { if (v.length > 4) selMoves.value = v.slice(0, 4) })
watch(
  [atk, def, selMoves, atkLv, defLv, weather, terrain, item, ability, nature, defItem, defAbility, defNature,
   atkHp, defHp, atkBoost, spaBoost, defBoost, spdBoost, burned, crit, atkEvs, defEvs],
  calc,
  { deep: true }
)
onMounted(load)

async function importTeam() {
  teamErr.value = ''
  teamResult.value = null
  teamBusy.value = true
  try {
    teamResult.value = await api.teamImport(teamText.value)
  } catch (e) {
    teamErr.value = e.message || '导入失败'
  } finally {
    teamBusy.value = false
  }
}

function useTeamMember(m) {
  const entry = roster.value.find(x => x.no === m.no && (x.formIdx || 0) === 0)
  if (!entry) return
  tab.value = 'damage'
  pickAtk(entry)
}

function verdictOf(r) {
  if (!r) return null
  if (r.guaranteedKo) return { t: '必定击倒', k: 'fatal' }
  if (r.possibleKo) return { t: '有概率击倒', k: 'hot' }
  if (r.hpPercentMax >= 50) return { t: '两击可倒', k: 'mid' }
  if (r.hpPercentMax >= 34) return { t: '三击可倒', k: 'low' }
  return { t: '难以击倒', k: 'safe' }
}

const atkImg = computed(() => atk.value ? api.imageUrl(atk.value.no) : '')
const defImg = computed(() => def.value ? api.imageUrl(def.value.no) : '')
const atkTypes = computed(() => (atk.value?.types || '').split(',').filter(Boolean))
const defTypes = computed(() => (def.value?.types || '').split(',').filter(Boolean))
const bestResult = computed(() => results.value.reduce((best, r) => (!best || r.maxDamage > best.maxDamage ? r : best), null))
</script>

<template>
  <div class="battle page">
    <header class="page-head">
      <div class="ph-tx">
        <h1 class="page-title">伤害计算</h1>
        <p class="page-sub">冠军双打环境 · 50 级 · SP 模型 · 自动估算伤害区间与击倒结论</p>
      </div>
      <div class="page-actions">
        <div class="seg" role="group" aria-label="工具切换">
          <button :class="{ on: tab === 'damage' }" @click="tab = 'damage'">
            <AppIcon name="sword" :size="14" /> 伤害计算
          </button>
          <button :class="{ on: tab === 'team' }" @click="tab = 'team'">
            <AppIcon name="users" :size="14" /> 配队工具
          </button>
        </div>
      </div>
    </header>

    <!-- team import -->
    <section v-if="tab === 'team'" class="panel team-panel">
      <div class="panel-hd"><span class="dot"></span>Showdown 队伍导入<span class="hd-note">TEXT / TEAM</span></div>
      <div class="panel-bd">
        <textarea
          v-model="teamText" class="team-input" spellcheck="false"
          placeholder="粘贴 Showdown 队伍格式：&#10;Charizard @ Choice Scarf&#10;Ability: Blaze&#10;- Flamethrower&#10;- Air Slash"
        ></textarea>
        <div class="team-actions">
          <button class="btn primary" :disabled="teamBusy" @click="importTeam()">
            <span v-if="teamBusy" class="spinner tiny"></span>
            <AppIcon v-else name="plus" :size="14" /> 解析队伍
          </button>
          <span class="team-hint">支持 Showdown 导出文本，未标注等级按 50 级处理</span>
        </div>

        <div v-if="teamErr" class="msg bad">{{ teamErr }}</div>

        <div v-if="teamResult" class="team-result">
          <div class="sec-title"><span class="dot"></span>解析结果<span class="hd-note">PARSED / {{ teamResult.parsed ?? 0 }}</span></div>
          <div v-if="(teamResult.team || []).length" class="team-cards">
            <article v-for="m in (teamResult.team || [])" :key="m.no + m.nameZh" class="team-card">
              <div class="tc-top">
                <b>{{ m.nameZh }}</b>
                <span class="num">Lv.{{ m.level || 50 }}</span>
              </div>
              <div class="tc-kv">
                <span v-if="m.item"><em>道具</em>{{ m.item }}<small v-if="m.itemEn && m.itemEn !== m.item"> · {{ m.itemEn }}</small></span>
                <span v-if="m.ability"><em>特性</em>{{ m.ability }}<small v-if="m.abilityEn && m.abilityEn !== m.ability"> · {{ m.abilityEn }}</small></span>
                <span v-if="m.tera"><em>Tera</em>{{ m.tera }}<small v-if="m.teraEn && m.teraEn !== m.tera"> · {{ m.teraEn }}</small></span>
              </div>
              <div v-if="m.moveItems?.length" class="tc-moves">
                <span v-for="mv in m.moveItems" :key="mv.no">{{ mv.name }}</span>
              </div>
              <div v-else-if="m.moves?.length" class="tc-moves">
                <span v-for="(mv, i) in m.moves" :key="i">{{ mv }}</span>
              </div>
              <button class="btn ghost sm tc-load" @click="useTeamMember(m)">作为攻击方载入</button>
            </article>
          </div>
          <div v-else class="msg">未识别到宝可梦，请检查格式。</div>
          <div v-if="teamResult.errors && teamResult.errors.length" class="msg bad">
            {{ teamResult.errors.join('；') }}
          </div>
        </div>
      </div>
    </section>

    <!-- calculator -->
    <template v-else>
      <section class="duel" :style="{ '--pa': atk ? typeColor(atkTypes[0]) : 'var(--pitch)', '--pb': def ? typeColor(defTypes[0]) : 'var(--signal)' }">
        <div class="fighter">
          <div class="fighter-label"><span>ATTACKER</span><span v-if="atk" class="num">#{{ String(atk.no).padStart(4, '0') }}</span></div>
          <div class="fighter-body">
            <div class="fighter-art">
              <img v-if="atk" :src="atkImg" :alt="atk.name" />
              <span v-else class="fighter-ghost"><AppIcon name="sword" :size="22" /></span>
            </div>
            <div class="fighter-meta">
              <select v-model="atk" @change="pickAtk(atk)" aria-label="选择攻击方">
                <option :value="null" disabled>选择攻击方</option>
                <option v-for="s in roster" :key="'a' + s.no + '-' + s.formIdx" :value="s">{{ s.name }}</option>
              </select>
              <div v-if="atk" class="fighter-tags">
                <span v-for="t in atkTypes" :key="t" class="type-tag" :style="{ background: typeColor(t) }">{{ t }}</span>
              </div>
              <div v-if="atk" class="fighter-stats num">
                <span>Lv.{{ atkLv }}</span>
                <span>SP {{ evTotal(atkEvs) }}/{{ SP_BUDGET }}</span>
              </div>
            </div>
          </div>
        </div>

        <div class="vs">
          <span class="vs-line"></span>
          <b>VS</b>
          <span class="vs-line"></span>
        </div>

        <div class="fighter away">
          <div class="fighter-label"><span>DEFENDER</span><span v-if="def" class="num">#{{ String(def.no).padStart(4, '0') }}</span></div>
          <div class="fighter-body">
            <div class="fighter-art">
              <img v-if="def" :src="defImg" :alt="def.name" />
              <span v-else class="fighter-ghost"><AppIcon name="shield" :size="22" /></span>
            </div>
            <div class="fighter-meta">
              <select v-model="def" @change="pickDef(def)" aria-label="选择防守方">
                <option :value="null" disabled>选择防守方</option>
                <option v-for="s in roster" :key="'d' + s.no + '-' + s.formIdx" :value="s">{{ s.name }}</option>
              </select>
              <div v-if="def" class="fighter-tags">
                <span v-for="t in defTypes" :key="t" class="type-tag" :style="{ background: typeColor(t) }">{{ t }}</span>
              </div>
              <div v-if="def" class="fighter-stats num">
                <span>Lv.{{ defLv }}</span>
                <span>SP {{ evTotal(defEvs) }}/{{ SP_BUDGET }}</span>
              </div>
            </div>
          </div>
        </div>
      </section>

      <div class="battle-grid">
        <div class="config">
          <section class="panel">
            <div class="panel-hd"><span class="dot"></span>招式<span class="hd-note"><b>{{ selMoves.length }}</b> / 4 · {{ filteredMoves.length }}</span></div>
            <div class="panel-bd">
              <div v-if="moves.length" class="move-tools">
                <div class="search-box small">
                  <AppIcon name="search" :size="13" />
                  <input v-model="moveQuery" placeholder="搜索招式…" aria-label="搜索招式" />
                </div>
                <select v-model="moveCatFilter" aria-label="招式类别">
                  <option value="">全部</option>
                  <option value="物理">物理</option>
                  <option value="特殊">特殊</option>
                  <option value="变化">变化</option>
                </select>
              </div>
              <div v-if="moves.length" class="move-picker">
                <label
                  v-for="m in filteredMoves" :key="moveKey(m)"
                  class="move-option" :class="{ on: selMoves.includes(moveKey(m)), status: !m.isDamaging }"
                  :style="{ '--tc': typeColor(m.type) }"
                >
                  <input type="checkbox" :value="moveKey(m)" v-model="selMoves" :disabled="!m.isDamaging" />
                  <span class="mo-type" :style="{ background: typeColor(m.type) }"></span>
                  <span class="mo-tx">
                    <b>{{ m.name }}</b>
                    <small>{{ m.type }} · {{ m.category }}<em class="num">{{ m.powerText || '—' }}</em><template v-if="m.accuracyText && m.accuracyText !== '—'"> · 中 {{ m.accuracyText }}</template></small>
                    <small v-if="m.description" class="mo-desc">{{ m.description }}</small>
                  </span>
                  <span class="mo-check"><AppIcon name="check" :size="11" :stroke="3" /></span>
                </label>
              </div>
              <div v-else-if="filteredMoves.length === 0 && moves.length" class="mini-empty">没有匹配的招式。</div>
              <div v-else class="mini-empty">选择攻击方后载入可学招式</div>
            </div>
          </section>

          <section class="panel">
            <div class="panel-hd"><span class="dot data"></span>环境与状态<span class="hd-note">ENV</span></div>
            <div class="panel-bd">
              <div class="field-grid">
                <label class="field"><span>等级</span>
                  <input class="num" type="number" v-model.number="atkLv" min="1" max="100" />
                </label>
                <label class="field"><span>防守等级</span>
                  <input class="num" type="number" v-model.number="defLv" min="1" max="100" />
                </label>
                <label class="field"><span>天气</span>
                  <select v-model="weather">
                    <option v-for="o in combatOptions.weathers" :key="'w' + o.key" :value="o.key">{{ o.label }}</option>
                  </select>
                </label>
                <label class="field"><span>场地</span>
                  <select v-model="terrain">
                    <option v-for="o in combatOptions.terrains" :key="'t' + o.key" :value="o.key">{{ o.label }}</option>
                  </select>
                </label>
                <label class="field"><span>攻方道具</span>
                  <select v-model="item">
                    <option v-for="o in combatOptions.items" :key="'i' + o.key" :value="o.key">{{ o.label }}</option>
                  </select>
                </label>
                <label class="field"><span>攻方特性</span>
                  <select v-model="ability">
                    <option v-for="o in combatOptions.abilities" :key="'a' + o.key" :value="o.key">{{ o.label }}</option>
                  </select>
                </label>
                <label class="field"><span>守方道具</span>
                  <select v-model="defItem">
                    <option v-for="o in combatOptions.items" :key="'di' + o.key" :value="o.key">{{ o.label }}</option>
                  </select>
                </label>
                <label class="field"><span>守方特性</span>
                  <select v-model="defAbility">
                    <option v-for="o in combatOptions.abilities" :key="'da' + o.key" :value="o.key">{{ o.label }}</option>
                  </select>
                </label>
                <label class="field"><span>攻方性格</span>
                  <select v-model="nature">
                    <option value="">无修正</option>
                    <option v-for="o in combatOptions.natures" :key="'n' + o.key" :value="o.key">{{ o.label }}</option>
                  </select>
                </label>
                <label class="field"><span>守方性格</span>
                  <select v-model="defNature">
                    <option value="">无修正</option>
                    <option v-for="o in combatOptions.natures" :key="'dn' + o.key" :value="o.key">{{ o.label }}</option>
                  </select>
                </label>
                <label class="field"><span>攻方 HP%</span>
                  <input class="num" type="number" v-model.number="atkHp" min="1" max="100" />
                </label>
                <label class="field"><span>守方 HP%</span>
                  <input class="num" type="number" v-model.number="defHp" min="1" max="100" />
                </label>
              </div>

              <div class="status-row">
                <label class="check"><input type="checkbox" v-model="crit" /> 会心</label>
                <label class="check"><input type="checkbox" v-model="burned" /> 攻方灼伤</label>
              </div>

              <div class="boost-grid">
                <label class="field"><span>物攻</span>
                  <select v-model.number="atkBoost"><option v-for="b in BOOSTS" :key="'ab'+b" :value="b">{{ b > 0 ? '+' : '' }}{{ b }}</option></select>
                </label>
                <label class="field"><span>特攻</span>
                  <select v-model.number="spaBoost"><option v-for="b in BOOSTS" :key="'sb'+b" :value="b">{{ b > 0 ? '+' : '' }}{{ b }}</option></select>
                </label>
                <label class="field"><span>物防</span>
                  <select v-model.number="defBoost"><option v-for="b in BOOSTS" :key="'db'+b" :value="b">{{ b > 0 ? '+' : '' }}{{ b }}</option></select>
                </label>
                <label class="field"><span>特防</span>
                  <select v-model.number="spdBoost"><option v-for="b in BOOSTS" :key="'pb'+b" :value="b">{{ b > 0 ? '+' : '' }}{{ b }}</option></select>
                </label>
              </div>
            </div>
          </section>

          <section class="panel">
            <div class="panel-hd"><span class="dot signal"></span>SP 分配<span class="hd-note">STAT POINTS</span></div>
            <div class="panel-bd">
              <div class="ev-block" :class="{ over: atkSpTotal > SP_BUDGET }">
                <div class="ev-head"><b>攻击方</b><span class="num">{{ atkSpTotal }} / {{ SP_BUDGET }}</span></div>
                <div class="ev-grid">
                  <label v-for="[k, label] in EV_NAMES" :key="'ae' + k" class="ev-cell">
                    <span>{{ label }}</span>
                    <input class="num" type="number" v-model.number="atkEvs[k]" min="0" :max="SP_MAX" step="1" @change="clampSp(atkEvs, k)" />
                  </label>
                </div>
              </div>
              <div class="ev-block" :class="{ over: defSpTotal > SP_BUDGET }">
                <div class="ev-head"><b>防守方</b><span class="num">{{ defSpTotal }} / {{ SP_BUDGET }}</span></div>
                <div class="ev-grid">
                  <label v-for="[k, label] in EV_NAMES" :key="'de' + k" class="ev-cell">
                    <span>{{ label }}</span>
                    <input class="num" type="number" v-model.number="defEvs[k]" min="0" :max="SP_MAX" step="1" @change="clampSp(defEvs, k)" />
                  </label>
                </div>
              </div>
              <p v-if="spOver" class="sp-warning">SP 超出 {{ SP_BUDGET }} 点预算，计算已暂停。单项上限 {{ SP_MAX }}，空值按 0 计。</p>
              <p v-else class="sp-hint">单项 {{ SP_MAX }} · 总预算 {{ SP_BUDGET }} · 空值按 0 计</p>
            </div>
          </section>
        </div>

        <div class="result-pane">
          <div class="result-head">
            <span class="data-label">DAMAGE READOUT</span>
            <span v-if="loading" class="calc-state"><span class="spinner tiny"></span> 计算中</span>
            <span v-else-if="results.length" class="calc-state ready">已更新</span>
            <span v-else class="calc-state">等待输入</span>
          </div>

          <div v-if="calcError" class="empty-state">
            <div class="big">计算失败</div>
            <p class="hint">{{ calcError }}</p>
          </div>

          <div v-else-if="results.length" class="results">
            <article
              v-for="r in results" :key="r.move"
              class="result-card" :class="{ best: bestResult && r.move === bestResult.move }"
              :style="{ '--accent': typeColor(r.moveType) }"
            >
              <div class="result-top">
                <span class="move-name">{{ r.move }}</span>
                <span class="type-tag" :style="{ background: typeColor(r.moveType) }">{{ r.moveType }}</span>
                <span class="move-cat">{{ r.category }}</span>
                <span v-if="verdictOf(r)" class="verdict" :class="verdictOf(r).k">{{ verdictOf(r).t }}</span>
              </div>

              <div class="damage-line">
                <span class="damage-range num">{{ r.minDamage }}<i>—</i>{{ r.maxDamage }}</span>
                <span class="damage-pct num">{{ r.hpPercentMin }}% – {{ r.hpPercentMax }}%</span>
              </div>

              <div class="damage-track">
                <span class="fill" :style="{ width: Math.min(100, r.maxDamage / r.defenderMaxHp * 100) + '%' }">
                  <i :style="{ width: Math.min(100, r.minDamage / (r.maxDamage || 1) * 100) + '%' }"></i>
                </span>
              </div>

              <div class="result-meta">
                <span>对方 HP <b class="num">{{ r.defenderMaxHp }}</b></span>
                <span>攻方数值 <b class="num">{{ r.atkUsed }}</b></span>
                <span>守方数值 <b class="num">{{ r.defUsed }}</b></span>
                <span class="eff" :class="{ resist: r.effectiveness < 1, super: r.effectiveness > 1 }">{{ r.effectivenessText }} ×{{ r.effectiveness }}</span>
                <span v-if="r.hits && r.hits.max > 1">连续 {{ r.hits.min }}–{{ r.hits.max }} 段（期望 {{ r.hits.expected }}）</span>
                <span v-if="r.accuracy > 0 && r.accuracy < 100">命中 {{ r.accuracy }}%（未计入随机）</span>
                <span v-if="r.hitsToKoMax && r.hitsToKoMax < 999">击倒需 {{ r.hitsToKoMin }}–{{ r.hitsToKoMax }} 次</span>
              </div>

              <div v-if="r.mods && r.mods.length" class="mods">
                <span v-for="(v, k) in r.mods" :key="k">{{ v }}</span>
              </div>
              <div v-if="r.warnings && r.warnings.length" class="result-warnings">
                <span v-for="(w, k) in r.warnings" :key="k">{{ w }}</span>
              </div>
            </article>
          </div>

          <div v-else class="empty-state result-empty">
            <div class="big">等待计算</div>
            <p class="hint">{{ atk ? (def ? '选择招式后自动计算。' : '继续选择防守方。') : '先选择攻击方与防守方。' }}</p>
            <div class="empty-diagram" aria-hidden="true">
              <span class="diagram-art"><AppIcon name="sword" :size="20" /></span>
              <span class="diagram-line"></span>
              <span class="diagram-art"><AppIcon name="shield" :size="20" /></span>
            </div>
          </div>
        </div>
      </div>
    </template>
  </div>
</template>

<style scoped>
/* ---------- duel board ---------- */
.duel {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 64px minmax(0, 1fr);
  align-items: stretch;
  background:
    radial-gradient(80% 120% at 0% 0%, color-mix(in srgb, var(--pa) 24%, transparent), transparent 62%),
    radial-gradient(80% 120% at 100% 0%, color-mix(in srgb, var(--pb) 20%, transparent), transparent 62%),
    var(--dark);
  border: 1px solid var(--dark-line);
  color: var(--dark-ink);
  margin-bottom: 14px;
  clip-path: polygon(0 0, calc(100% - 20px) 0, 100% 20px, 100% 100%, 0 100%);
}

.fighter { min-width: 0; padding: 15px 18px 16px; }
.fighter.away { border-left: 1px solid var(--dark-line); }
.fighter-label {
  display: flex;
  justify-content: space-between;
  align-items: center;
  font-family: var(--font-mono);
  font-size: 9px;
  letter-spacing: .08em;
  color: rgba(255, 255, 255, .42);
}
.fighter-body { display: flex; align-items: center; gap: 14px; margin-top: 8px; }
.fighter-art {
  width: 84px;
  height: 84px;
  flex: none;
  display: flex;
  align-items: center;
  justify-content: center;
  background: rgba(255, 255, 255, .055);
  border: 1px solid rgba(255, 255, 255, .1);
}
.fighter-art img { width: 80px; height: 80px; object-fit: contain; filter: drop-shadow(0 8px 10px rgba(0, 0, 0, .35)); }
.fighter-ghost { color: rgba(255, 255, 255, .3); }
.fighter-meta { flex: 1; min-width: 0; }
.fighter-meta select {
  width: 100%;
  max-width: 300px;
  background: rgba(255, 255, 255, .06);
  border-color: rgba(255, 255, 255, .17);
  color: #fff;
  font-weight: 700;
}
.fighter-meta select option { background: var(--dark-2); color: #fff; }
.fighter-tags { display: flex; gap: 4px; flex-wrap: wrap; margin-top: 7px; }
.fighter-stats { display: flex; gap: 12px; margin-top: 6px; font-family: var(--font-mono); font-size: 9px; color: rgba(255, 255, 255, .45); }

.vs { display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 8px; }
.vs b { font-family: var(--font-disp); font-size: 17px; font-weight: 700; color: var(--signal); letter-spacing: .04em; }
.vs-line { width: 1px; flex: 1; background: rgba(255, 255, 255, .11); }

/* ---------- layout ---------- */
.battle-grid {
  display: grid;
  grid-template-columns: minmax(0, 420px) minmax(0, 1fr);
  gap: 14px;
  align-items: start;
}
.config { display: flex; flex-direction: column; gap: 12px; }
.config .panel-bd { padding: 14px; }

/* ---------- moves ---------- */
.move-tools { display: flex; gap: 7px; margin-bottom: 7px; }
.move-tools .search-box.small { flex: 1; height: 30px; }
.move-tools .search-box.small input { font-size: 11px; }
.move-tools select { height: 30px; min-width: 82px; font-size: 11px; }
.move-picker {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 5px;
  max-height: 304px;
  overflow-y: auto;
  padding-right: 2px;
}
.move-option {
  position: relative;
  display: flex;
  align-items: stretch;
  gap: 7px;
  min-width: 0;
  padding: 6px 24px 6px 6px;
  border: 1px solid var(--line);
  background: var(--surface);
  cursor: pointer;
  transition: border-color .14s, background .14s;
}
.move-option:hover { border-color: var(--line-strong); background: var(--surface-2); }
.move-option.on { border-color: var(--pitch); background: var(--pitch-wash); }
.move-option.status { opacity: .58; cursor: not-allowed; }
.move-option.status:hover { border-color: var(--line); background: var(--surface); }
.move-option input { display: none; }
.mo-type { width: 3px; flex: none; background: var(--tc); }
.mo-tx { display: flex; flex-direction: column; gap: 1px; min-width: 0; }
.mo-tx b {
  font-size: 11.5px;
  font-weight: 700;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
.mo-tx small { display: flex; gap: 5px; font-size: 9.5px; color: var(--ink-3); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.mo-tx em { font-family: var(--font-mono); font-style: normal; }
.mo-tx small.mo-desc { display: block; color: var(--ink-4); font-size: 9px; }
.mo-check {
  position: absolute;
  right: 6px;
  top: 6px;
  color: var(--pitch);
  opacity: 0;
  transform: scale(.7);
  transition: opacity .14s, transform .14s;
}
.move-option.on .mo-check { opacity: 1; transform: none; }

/* ---------- fields ---------- */
.field-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 9px; }
.field { display: flex; flex-direction: column; gap: 4px; min-width: 0; }
.field > span {
  font-family: var(--font-mono);
  font-size: 9px;
  font-weight: 600;
  letter-spacing: .04em;
  color: var(--ink-3);
}
.field input, .field select { width: 100%; height: 34px; font-size: 12px; }
.field.wide { grid-column: 1 / -1; }
.status-row { display: flex; gap: 16px; margin-top: 11px; padding-top: 10px; border-top: 1px solid var(--line); }
.check { display: flex; align-items: center; gap: 7px; font-size: 11.5px; color: var(--ink-2); cursor: pointer; }
.boost-grid { display: grid; grid-template-columns: repeat(4, 1fr); gap: 7px; margin-top: 11px; padding-top: 10px; border-top: 1px solid var(--line); }

/* ---------- SP ---------- */
.ev-block { padding: 10px 11px; border: 1px solid var(--line); background: var(--surface-2); }
.ev-block + .ev-block { margin-top: 7px; }
.ev-block.over { border-color: var(--bad); background: var(--bad-soft); }
.ev-head { display: flex; align-items: baseline; justify-content: space-between; margin-bottom: 8px; }
.ev-head b { font-size: 11px; font-weight: 800; }
.ev-head span { font-family: var(--font-mono); font-size: 10px; color: var(--ok); }
.ev-block.over .ev-head span { color: var(--bad); }
.ev-grid { display: grid; grid-template-columns: repeat(6, 1fr); gap: 4px; }
.ev-cell { display: flex; flex-direction: column; gap: 3px; min-width: 0; }
.ev-cell span { font-size: 9px; color: var(--ink-3); text-align: center; }
.ev-cell input { width: 100%; height: 28px; padding: 2px; text-align: center; font-size: 11px; }

/* ---------- results ---------- */
.result-pane { min-width: 0; position: sticky; top: 14px; }
.result-head {
  display: flex;
  align-items: center;
  gap: 10px;
  padding-bottom: 9px;
  border-bottom: 1px solid var(--line);
  margin-bottom: 10px;
}
.calc-state {
  margin-left: auto;
  display: inline-flex;
  align-items: center;
  gap: 6px;
  font-family: var(--font-mono);
  font-size: 9.5px;
  color: var(--ink-3);
}
.calc-state.ready { color: var(--ok); }
.results { display: flex; flex-direction: column; gap: 9px; }
.result-card {
  padding: 13px 15px 14px;
  background: var(--surface);
  border: 1px solid var(--line);
  border-left: 3px solid var(--accent);
  animation: fade-up .18s ease both;
}
.result-card.best { box-shadow: var(--shadow-print); border-color: var(--line-strong); }
.result-top { display: flex; align-items: center; flex-wrap: wrap; gap: 8px; }
.move-name { font-size: 15.5px; font-weight: 800; letter-spacing: -.03em; }
.move-cat { font-size: 10.5px; color: var(--ink-3); }
.verdict {
  margin-left: auto;
  padding: 2px 8px;
  border: 1.5px solid currentColor;
  font-family: var(--font-disp);
  font-size: 10.5px;
  font-weight: 800;
  letter-spacing: .02em;
}
.verdict.fatal { color: var(--bad); background: var(--bad-soft); }
.verdict.hot { color: var(--signal); background: var(--signal-soft); }
.verdict.mid { color: var(--warn); background: var(--warn-soft); }
.verdict.low { color: var(--gold); background: var(--gold-soft); }
.verdict.safe { color: var(--ok); background: var(--ok-soft); }

.damage-line { display: flex; align-items: baseline; gap: 12px; flex-wrap: wrap; margin: 9px 0 7px; }
.damage-range { font-family: var(--font-disp); font-size: 31px; font-weight: 700; line-height: 1; letter-spacing: -.02em; }
.damage-range i { font-style: normal; font-size: 17px; color: var(--ink-4); margin: 0 6px; }
.damage-pct { font-family: var(--font-mono); font-size: 13px; font-weight: 600; color: var(--signal); }
.damage-track { height: 10px; background: var(--surface-3); overflow: hidden; }
.damage-track .fill { display: block; height: 100%; background: color-mix(in srgb, var(--accent) 30%, transparent); transition: width .25s ease; }
.damage-track .fill i { display: block; height: 100%; background: var(--accent); }
.result-meta {
  display: flex;
  flex-wrap: wrap;
  gap: 12px;
  margin-top: 8px;
  font-size: 10.5px;
  color: var(--ink-3);
}
.result-meta b { font-family: var(--font-disp); color: var(--ink-2); font-size: 11.5px; }
.eff { margin-left: auto; font-weight: 700; color: var(--ink-2); }
.eff.resist { color: var(--ok); }
.eff.super { color: var(--bad); }
.mods { display: flex; flex-wrap: wrap; gap: 4px; margin-top: 9px; padding-top: 8px; border-top: 1px solid var(--line); }
.mods span { padding: 1px 6px; border: 1px solid var(--line); background: var(--surface-2); font-size: 9.5px; color: var(--ink-2); }
.result-warnings { display: flex; flex-direction: column; gap: 2px; margin-top: 6px; font-size: 9.5px; color: var(--warn); }
.result-warnings span::before { content: "! "; font-family: var(--font-mono); }
.sp-warning { margin-top: 7px; padding: 6px 8px; border-left: 3px solid var(--bad); background: var(--bad-soft); color: var(--bad); font-size: 10.5px; line-height: 1.5; }
.sp-hint { margin-top: 7px; font-size: 10px; color: var(--ink-3); }

.result-empty { padding: 50px 22px; }
.empty-diagram { display: flex; align-items: center; justify-content: center; gap: 10px; margin-top: 18px; color: var(--ink-4); }
.diagram-art { width: 38px; height: 38px; display: flex; align-items: center; justify-content: center; border: 1px dashed var(--line-strong); }
.diagram-line { width: 42px; height: 1px; background: var(--line-strong); }

/* ---------- team ---------- */
.team-panel { max-width: 840px; }
.team-input {
  width: 100%;
  min-height: 190px;
  resize: vertical;
  font-family: var(--font-mono);
  font-size: 12px;
  line-height: 1.65;
}
.team-actions { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; margin-top: 11px; }
.team-hint { font-size: 11.5px; color: var(--ink-3); }
.team-result { margin-top: 18px; }
.mon-row { display: flex; flex-wrap: wrap; gap: 6px; }
.mon-chip {
  display: inline-flex;
  align-items: baseline;
  gap: 8px;
  padding: 5px 11px;
  border: 1px solid var(--line);
  border-left: 3px solid var(--pitch);
  background: var(--surface-2);
  font-size: 12.5px;
  font-weight: 700;
}
.mon-chip em { font-family: var(--font-mono); font-style: normal; font-size: 10px; font-weight: 500; color: var(--ink-3); }
.team-cards { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 8px; }
.team-card { padding: 10px 12px; border: 1px solid var(--line); border-left: 3px solid var(--pitch); background: var(--surface-2); }
.tc-top { display: flex; align-items: baseline; justify-content: space-between; gap: 8px; }
.tc-top b { font-size: 13px; font-weight: 750; }
.tc-top span { font-family: var(--font-mono); font-size: 9.5px; color: var(--ink-3); }
.tc-kv { display: flex; flex-direction: column; gap: 2px; margin-top: 6px; font-size: 10.5px; color: var(--ink-2); }
.tc-kv em { display: inline-block; min-width: 34px; margin-right: 5px; font-family: var(--font-mono); font-size: 8.5px; font-style: normal; color: var(--ink-4); }
.tc-kv small { font-family: var(--font-mono); font-size: 8.5px; color: var(--ink-4); }
.tc-moves { display: flex; flex-wrap: wrap; gap: 3px; margin-top: 6px; }
.tc-moves span { padding: 1px 5px; border: 1px solid var(--line); background: var(--surface); font-size: 9.5px; color: var(--ink-2); }
.tc-load { margin-top: 7px; }
.msg { font-size: 12px; color: var(--ink-3); }
.msg.bad { color: var(--bad); }
.mini-empty { padding: 22px 10px; text-align: center; font-size: 12px; color: var(--ink-3); }

@media (max-width: 1180px) {
  .battle-grid { grid-template-columns: minmax(0, 380px) minmax(0, 1fr); }
  .boost-grid { grid-template-columns: repeat(2, 1fr); }
}

@media (max-width: 940px) {
  .battle-grid { grid-template-columns: 1fr; }
  .result-pane { position: static; }
}

@media (max-width: 720px) {
  .duel { grid-template-columns: 1fr; }
  .fighter.away { border-left: 0; border-top: 1px solid var(--dark-line); }
  .vs { flex-direction: row; padding: 6px 18px; }
  .vs-line { width: auto; height: 1px; }
  .fighter-body { gap: 11px; }
  .fighter-art { width: 70px; height: 70px; }
  .fighter-art img { width: 66px; height: 66px; }
  .move-picker { grid-template-columns: 1fr; max-height: 280px; }
  .field-grid { grid-template-columns: 1fr 1fr; }
  .damage-range { font-size: 27px; }
  .result-top { gap: 6px; }
}
</style>
