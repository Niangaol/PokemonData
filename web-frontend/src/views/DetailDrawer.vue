<script setup>
import { ref, computed, watch, onMounted, onUnmounted, nextTick } from 'vue'
import AppIcon from '../components/AppIcon.vue'
import { api } from '../api'
import { typeColor, rgba } from '../theme/types'
import { pokeTheme } from '../theme/pokemon'

const props = defineProps({ no: { type: Number, default: 0 } })
const emit = defineEmits(['close', 'select'])

const detail = ref(null)
const status = ref('加载中…')
const formIdx = ref(0)
const abilityDesc = ref({})
const abilityMeta = ref({})
const abilityDetail = ref(null)
const abilityDetailName = ref('')
const abilityDetailLoading = ref(false)
const usageData = ref(null)
const usageSource = ref('')
const expandedMove = ref('')
const moveQuery = ref('')
const moveSource = ref('')
const moveCat = ref('')
const moveType = ref('')
const tab = ref('overview')
const detailScroll = ref(null)
const closeRef = ref(null)
let prevOverflow = ''

async function loadAbilityDesc() {
  try {
    const map = {}
    const meta = {}
    for (let page = 1; page <= 2; page++) {
      const r = await api.referenceAbilities({ page, pageSize: 200 })
      for (const a of (r.items || [])) {
        map[a.nameZh] = a.shortEffect || a.description || ''
        meta[a.nameZh] = a
      }
      if ((r.items || []).length < 200) break
    }
    abilityDesc.value = map
    abilityMeta.value = meta
  } catch { /* descriptions are optional */ }
}

async function toggleAbility(name) {
  if (abilityDetailName.value === name) {
    abilityDetailName.value = ''
    abilityDetail.value = null
    return
  }
  const meta = abilityMeta.value[name]
  abilityDetailName.value = name
  abilityDetail.value = null
  if (!meta?.id) return
  abilityDetailLoading.value = true
  try {
    const r = await api.referenceAbility(meta.id)
    if (abilityDetailName.value === name) abilityDetail.value = r
  } catch { /* keep short description */ }
  finally { abilityDetailLoading.value = false }
}

const USAGE_SOURCES = [
  { run: no => api.usage(no), label: '双打' },
  { run: no => api.opggUsage(no), label: '单打（兜底）' },
]

async function loadUsage() {
  usageData.value = null
  usageSource.value = ''
  if (!detail.value) return
  const no = detail.value.summary.nationalNo
  for (const s of USAGE_SOURCES) {
    try {
      const r = await s.run(no)
      if (r && r.found) { usageData.value = r.data; usageSource.value = s.label; return }
    } catch { /* try the next source */ }
  }
}

const builds = ref(null)
const corePairs = ref([])

async function loadBuilds() {
  builds.value = null
  corePairs.value = []
  if (!props.no) return
  try {
    const r = await api.clabUsage(props.no)
    if (r && r.found) builds.value = r.data
  } catch { /* section is optional */ }
  try {
    const r = await api.clabCorePairs(props.no)
    if (r && (r.items || []).length) corePairs.value = r.items
  } catch { /* section is optional */ }
}

function gradeColor(g) {
  if (g === 'S') return '#a8811e'
  if (g === 'A') return '#2b5ed0'
  if (g === 'B') return '#0f7256'
  return '#66776d'
}
function spText(b) {
  if (!b || !b.sp) return ''
  const labels = [['hp', 'HP'], ['attack', '攻'], ['defense', '防'], ['spAttack', '特攻'], ['spDefense', '特防'], ['speed', '速']]
  return labels.map(([k, lab]) => (b.sp[k] > 0 ? lab + b.sp[k] : '')).filter(Boolean).join(' ')
}

async function load() {
  if (!props.no) { status.value = '请选择宝可梦'; return }
  loadAbilityDesc()
  status.value = '加载中…'
  tab.value = 'overview'
  try {
    detail.value = await api.detail(props.no)
    status.value = ''
    formIdx.value = 0
    loadUsage()
    loadBuilds()
  } catch (e) {
    status.value = '加载失败'
  }
}

watch(formIdx, () => loadUsage())
watch(tab, () => nextTick(() => detailScroll.value?.scrollTo({ top: 0 })))
watch(() => props.no, () => { formIdx.value = 0; moveQuery.value = ''; load() })

function onKeydown(e) {
  if (e.key === 'Escape') emit('close')
}

onMounted(() => {
  prevOverflow = document.body.style.overflow
  document.body.style.overflow = 'hidden'
  window.addEventListener('keydown', onKeydown)
  nextTick(() => closeRef.value?.focus())
  load()
})
onUnmounted(() => {
  document.body.style.overflow = prevOverflow
  window.removeEventListener('keydown', onKeydown)
})

const curForm = computed(() => detail.value?.forms?.[formIdx.value])
const curTypes = computed(() => {
  const t = curForm.value?.types || detail.value?.summary?.types || []
  return t.map(x => (typeof x === 'string' ? x : x.name))
})
const theme = computed(() => pokeTheme(props.no, formIdx.value, curTypes.value))
const statsData = computed(() => {
  const f = curForm.value
  if (f && (f.hp || f.attack || f.spAttack)) {
    return {
      hp: f.hp, atk: f.attack, def: f.defense, spa: f.spAttack, spd: f.spDefense, spe: f.speed,
      total: (f.hp || 0) + (f.attack || 0) + (f.defense || 0) + (f.spAttack || 0) + (f.spDefense || 0) + (f.speed || 0),
      source: f.statsSource,
    }
  }
  const s = detail.value?.stats?.[formIdx.value]
  if (!s) return null
  return {
    hp: s.hp, atk: s.atk, def: s.def, spa: s.spa, spd: s.spd, spe: s.spe,
    total: (s.hp || 0) + (s.atk || 0) + (s.def || 0) + (s.spa || 0) + (s.spd || 0) + (s.spe || 0),
    source: 'fallback',
  }
})
const STAT_ROWS = [
  { key: 'hp', short: 'HP', label: 'HP', color: '#d9675a' },
  { key: 'atk', short: 'AT', label: '攻击', color: '#d99045' },
  { key: 'def', short: 'DF', label: '防御', color: '#c5a83e' },
  { key: 'spa', short: 'SA', label: '特攻', color: '#5e8ee0' },
  { key: 'spd', short: 'SD', label: '特防', color: '#61b98c' },
  { key: 'spe', short: 'SP', label: '速度', color: '#a68bd8' },
]

const curAbilities = computed(() => {
  const f = curForm.value
  if (f && f.abilities?.length) return f.abilities.map(a => ({ name: a.name, hidden: !!a.isHidden }))
  return (detail.value?.summary?.abilities || []).map(a => ({ name: String(a).replace('（隐藏）', ''), hidden: String(a).includes('隐藏') }))
})

const allMoves = computed(() => {
  const d = detail.value
  if (!d) return []
  const map = new Map()
  for (const k of ['learnableMoves', 'machineMoves', 'eggMoves'])
    for (const m of (d[k] || [])) {
      const key = m.name
      const prev = map.get(key)
      if (!prev) { map.set(key, { ...m, sources: [...(m.sources || [])], parents: [...(m.parents || [])] }); continue }
      prev.sources = [...new Set([...(prev.sources || []), ...(m.sources || [])])]
      prev.parents = [...new Set([...(prev.parents || []), ...(m.parents || [])])]
      if (!prev.machine && m.machine) prev.machine = m.machine
      if (!prev.level && m.level) prev.level = m.level
    }
  return [...map.values()]
})

const moveSourceOptions = computed(() => {
  const labels = { 'level-up': '升级', machine: '学习器', egg: '遗传' }
  const set = new Set()
  for (const m of allMoves.value) for (const s of (m.sources || [])) set.add(s)
  return [...set].map(s => ({ key: s, label: labels[s] || s }))
})
const moveTypeOptions = computed(() => [...new Set(allMoves.value.map(m => m.type).filter(Boolean))])
const filteredMoves = computed(() => {
  const q = moveQuery.value.trim()
  return allMoves.value.filter(m =>
    (!q || m.name.includes(q) || (m.type || '').includes(q) || (m.description || '').includes(q))
    && (!moveSource.value || (m.sources || []).includes(moveSource.value))
    && (!moveCat.value || m.category === moveCat.value)
    && (!moveType.value || m.type === moveType.value)
  )
})
const statusMoveCount = computed(() => allMoves.value.filter(m => !m.isDamaging).length)
const fullDetailCount = computed(() => allMoves.value.filter(m => m.hasDetail).length)
function toggleMove(m) {
  const key = m.name
  expandedMove.value = expandedMove.value === key ? '' : key
}
function sourceLabel(s) {
  return ({ 'level-up': '升级', machine: '学习器', egg: '遗传' })[s] || s
}

const usageGroups = computed(() => {
  const u = usageData.value
  if (!u) return []
  return [
    { key: 'moves', title: '招式', rows: (u.moves || []).slice(0, 8) },
    { key: 'items', title: '道具', rows: (u.items || []).slice(0, 7) },
    { key: 'abilities', title: '特性', rows: (u.abilities || []).slice(0, 5) },
    { key: 'natures', title: '性格', rows: (u.natures || []).slice(0, 5) },
  ].filter(g => g.rows.length)
})

const CAT_COLOR = { '物理': '#b93a2b', '特殊': '#2b5ed0', '变化': '#66776d', '变化招式': '#66776d' }
const catColor = c => CAT_COLOR[c] || '#66776d'

function spriteSrc() {
  if (formIdx.value === 0 || !curForm.value?.image) return api.imageUrl(detail.value.summary.nationalNo)
  return api.asset(curForm.value.image)
}
function abilityText(name) { return abilityDesc.value[name] || '' }
function pct(v) { return Math.min(100, Number(v) || 0) }
function formLabel(f, i) { return f?.name || (i === 0 ? '原始形态' : '形态 ' + (i + 1)) }
function typeStyle(t) { return { background: typeColor(t) } }
function partnerImg(p) { return api.imageUrl(p.no) }
function usageVal(row) { return row.val ?? row.pct ?? 0 }

const teammates = computed(() => {
  const u = usageData.value
  if (!u) return []
  if (Array.isArray(u.partners) && u.partners.length) return u.partners.map(p => ({ name: p.name, no: p.no }))
  if (Array.isArray(u.teamZh) && u.teamZh.length) return u.teamZh.map(n => ({ name: n, no: null }))
  return []
})
</script>

<template>
  <div class="overlay" @click.self="emit('close')">
    <div
      class="drawer" role="dialog" aria-modal="true" aria-labelledby="detail-title"
      :style="{ '--pa': theme.a, '--pb': theme.b }"
    >
      <aside v-if="detail" class="identity">
        <button class="mobile-close" @click="emit('close')" aria-label="关闭详情">
          <AppIcon name="close" :size="17" />
        </button>
        <span class="watermark num" aria-hidden="true">{{ String(detail.summary.nationalNo).padStart(4, '0') }}</span>
        <div class="id-top">
          <span class="id-no num">#{{ String(detail.summary.nationalNo).padStart(4, '0') }}</span>
          <span class="id-code">CHAMPIONS / DEX</span>
        </div>

        <div class="sprite-wrap">
          <span class="sprite-glow" aria-hidden="true"></span>
          <img :src="spriteSrc()" :alt="detail.summary.nameZh" />
        </div>

        <div class="id-names">
          <h1 id="detail-title">{{ detail.summary.nameZh }}</h1>
          <p class="id-en">{{ detail.summary.nameEn }}</p>
          <div class="chips">
            <span v-for="t in curTypes" :key="t" class="type-tag" :style="typeStyle(t)">{{ t }}</span>
          </div>
        </div>

        <div class="facts">
          <span v-if="detail.summary.category"><b>分类</b>{{ detail.summary.category }}</span>
          <span v-if="detail.summary.heightCm"><b>身高</b>{{ (detail.summary.heightCm / 100).toFixed(1) }} m</span>
          <span v-if="detail.summary.weightKg"><b>体重</b>{{ detail.summary.weightKg }} kg</span>
          <span v-if="detail.summary.catchRate"><b>捕获率</b>{{ detail.summary.catchRate }}</span>
        </div>

        <div v-if="(detail.forms || []).length > 1" class="forms">
          <span class="data-label">形态</span>
          <div class="form-list">
            <button
              v-for="(f, fi) in detail.forms" :key="fi"
              class="form-chip" :class="{ on: formIdx === fi }"
              @click="formIdx = fi"
            >{{ formLabel(f, fi) }}</button>
          </div>
        </div>

        <div v-if="statsData" class="base-stats">
          <div class="stats-head">
            <span class="data-label">BASE STATS</span>
            <b class="num">{{ statsData.total }}</b>
          </div>
          <div v-for="r in STAT_ROWS" :key="r.key" class="stat-row">
            <span class="s-short">{{ r.short }}</span>
            <span class="s-label">{{ r.label }}</span>
            <span class="s-val num">{{ statsData[r.key] }}</span>
            <span class="s-track"><i :style="{ width: Math.min(100, (statsData[r.key] || 0) / 160 * 100) + '%', background: r.color }"></i></span>
          </div>
        </div>
      </aside>

      <section class="main">
        <div class="detail-bar">
          <div class="tabs" role="tablist" aria-label="详情分类">
            <button class="tab-btn" :class="{ on: tab === 'overview' }" role="tab" :aria-selected="tab === 'overview'" @click="tab = 'overview'">概览</button>
            <button class="tab-btn" :class="{ on: tab === 'usage' }" role="tab" :aria-selected="tab === 'usage'" @click="tab = 'usage'">
              对战数据
              <span v-if="usageData" class="tab-dot"></span>
            </button>
            <button class="tab-btn" :class="{ on: tab === 'moves' }" role="tab" :aria-selected="tab === 'moves'" @click="tab = 'moves'">
              招式 <span class="tab-count num">{{ allMoves.length }}</span>
            </button>
          </div>
          <button ref="closeRef" class="close-btn" @click="emit('close')" aria-label="关闭详情">
            <AppIcon name="close" :size="17" />
          </button>
        </div>

        <div v-if="detail" ref="detailScroll" class="detail-scroll">
          <!-- overview -->
          <div v-if="tab === 'overview'" class="tab-pane">
            <section v-if="curAbilities.length" class="section">
              <h3 class="sec-title"><span class="dot"></span>特性<span class="hd-note">{{ curAbilities.length }}</span></h3>
              <div class="ability-grid">
                <article
                  v-for="a in curAbilities" :key="a.name" class="ability"
                  :class="{ open: abilityDetailName === a.name }"
                  role="button" tabindex="0"
                  @click="toggleAbility(a.name)"
                  @keydown.enter.prevent="toggleAbility(a.name)"
                >
                  <div class="ability-top">
                    <b>{{ a.name }}</b>
                    <span v-if="a.hidden" class="hidden-tag">隐藏特性</span>
                    <span v-if="abilityMeta[a.name]" class="ability-count num">
                      {{ abilityMeta[a.name].pokemonCount }} 只
                      <template v-if="abilityMeta[a.name].hiddenCount"> · 隐藏 {{ abilityMeta[a.name].hiddenCount }}</template>
                    </span>
                    <AppIcon :name="abilityDetailName === a.name ? 'chev-up' : 'chev-down'" :size="12" class="ability-chev" />
                  </div>
                  <p>{{ abilityText(a.name) || '暂无描述' }}</p>
                  <div v-if="abilityDetailName === a.name" class="ability-full">
                    <div v-if="abilityDetailLoading" class="loading-row small"><span class="spinner tiny"></span>读取机制…</div>
                    <template v-else-if="abilityDetail">
                      <div v-if="abilityDetail.introduction" class="ability-line"><em>图鉴</em>{{ abilityDetail.introduction }}</div>
                      <div v-if="abilityDetail.effect" class="ability-line preserve"><em>机制</em>{{ abilityDetail.effect }}</div>
                      <div v-if="abilityDetail.basicInfo?.length" class="ability-flags">
                        <span v-for="b in abilityDetail.basicInfo" :key="b">{{ b }}</span>
                      </div>
                    </template>
                    <p v-else class="muted small">该特性暂无完整机制资料。</p>
                  </div>
                </article>
              </div>
            </section>

            <section v-if="builds && (builds.sets || []).length" class="section">
              <h3 class="sec-title">
                <span class="dot signal"></span>冠军推荐配置
                <span class="src-tag">championslab</span>
                <span class="hd-note">
                  <template v-if="builds.tier">分级 {{ builds.tier }}</template>
                  <template v-if="builds.usageRate != null"> · 使用率 {{ builds.usageRate }}%</template>
                </span>
              </h3>
              <div class="build-grid">
                <article v-for="(b, bi) in builds.sets" :key="bi" class="build">
                  <div class="build-head">
                    <span class="build-idx num">{{ String(bi + 1).padStart(2, '0') }}</span>
                    <b>{{ b.name }}</b>
                  </div>
                  <div class="build-kv">
                    <span v-if="b.nature"><em>性格</em>{{ b.nature }}</span>
                    <span v-if="b.ability"><em>特性</em>{{ b.ability }}<small v-if="b.preMegaAbility">（Mega 前 {{ b.preMegaAbility }}）</small></span>
                    <span v-if="b.item"><em>道具</em>{{ b.item }}</span>
                  </div>
                  <div class="build-moves">
                    <span v-for="(m, mi) in b.moves" :key="mi">{{ m }}</span>
                  </div>
                  <div v-if="spText(b)" class="build-sp"><em>SP</em>{{ spText(b) }}</div>
                  <p v-if="b.notes" class="build-note">{{ b.notes }}</p>
                </article>
              </div>
            </section>

            <section v-if="corePairs.length" class="section">
              <h3 class="sec-title"><span class="dot data"></span>核心搭档<span class="src-tag">championslab</span><span class="hd-note">{{ corePairs.length }}</span></h3>
              <div class="pair-grid">
                <article v-for="(p, pi) in corePairs" :key="pi" class="pair">
                  <b class="pair-grade" :style="{ background: gradeColor(p.grade) }">{{ p.grade || '-' }}</b>
                  <div class="pair-main">
                    <div class="pair-names">
                      <span :class="{ me: p.pairNos.includes(no) }">{{ p.pair[0] }}</span>
                      <i>+</i>
                      <span :class="{ me: p.pairNos.includes(no) }">{{ p.pair[1] }}</span>
                    </div>
                    <div class="pair-meta">
                      <span v-if="p.winRate != null" class="num">WR {{ p.winRate }}%</span>
                      <span v-if="p.usage != null" class="num">使用 {{ p.usage }}%</span>
                    </div>
                    <p v-if="p.note" class="pair-note">{{ p.note }}</p>
                  </div>
                </article>
              </div>
            </section>

            <div v-if="!(builds && builds.sets?.length) && !corePairs.length" class="overview-note">
              <span class="data-label">CHAMPION DATA</span>
              <p>暂无 championslab 推荐配置。切换到「对战数据」查看使用率样本，或用伤害与打击面工具自行验证。</p>
            </div>
          </div>

          <!-- usage -->
          <div v-else-if="tab === 'usage'" class="tab-pane">
            <template v-if="usageData">
              <div class="usage-head">
                <h3 class="sec-title"><span class="dot"></span>冠军双打使用数据</h3>
                <span class="src-tag">{{ usageSource }}</span>
              </div>

              <div class="usage-grid">
                <article v-for="g in usageGroups" :key="g.key" class="usage-card">
                  <div class="usage-title">{{ g.title }}</div>
                  <div v-for="m in g.rows" :key="m.name" class="usage-row">
                    <span class="u-name">{{ m.name }}</span>
                    <span class="u-track"><i :style="{ width: pct(usageVal(m)) + '%' }"></i></span>
                    <span class="u-val num">{{ usageVal(m) }}%</span>
                  </div>
                </article>
              </div>

              <section v-if="(usageData.evs || []).length" class="section sub-section">
                <h3 class="sec-title"><span class="dot signal"></span>常见 SP 配置</h3>
                <div class="ev-list">
                  <div v-for="(e, ei) in usageData.evs.slice(0, 3)" :key="ei" class="ev-row">
                    <span class="ev-pct num">{{ e.pct }}%</span>
                    <span v-for="(v, k) in e.spread" :key="k" class="ev-item"><b>{{ k }}</b>{{ v }}</span>
                  </div>
                </div>
              </section>

              <section v-if="teammates.length" class="section sub-section">
                <h3 class="sec-title"><span class="dot data"></span>常见队友<span class="hd-note">{{ teammates.length }}</span></h3>
                <div class="mate-grid">
                  <button
                    v-for="(p, ti) in teammates" :key="p.name + ti"
                    class="mate" :class="{ flat: !p.no }"
                    @click="p.no && emit('select', p.no)"
                  >
                    <span class="mate-rank num">{{ String(ti + 1).padStart(2, '0') }}</span>
                    <img v-if="p.no" :src="partnerImg(p)" :alt="p.name" loading="lazy" @error="e => e.target.style.visibility = 'hidden'" />
                    <span v-else class="mate-initial">{{ p.name.slice(0, 1) }}</span>
                    <span>{{ p.name }}</span>
                  </button>
                </div>
              </section>
            </template>
            <div v-else class="empty-state">
              <div class="big">暂无使用率样本</div>
              <p class="hint">该宝可梦不在当前双打使用率数据中，建议参考推荐配置。</p>
            </div>
          </div>

          <!-- moves -->
          <div v-else class="tab-pane">
            <div class="move-summary">
              <span><b class="num">{{ allMoves.length }}</b> 可学招式</span>
              <span><b class="num">{{ fullDetailCount }}</b> 完整机制</span>
              <span><b class="num">{{ statusMoveCount }}</b> 变化招式</span>
            </div>
            <div class="moves-toolbar">
              <div class="search-box">
                <AppIcon name="search" :size="14" />
                <input v-model="moveQuery" placeholder="搜索招式 / 属性 / 效果…" />
                <button v-if="moveQuery" class="search-clear" @click="moveQuery = ''" aria-label="清空">
                  <AppIcon name="close" :size="11" />
                </button>
              </div>
              <select v-model="moveSource" aria-label="学习来源">
                <option value="">全部来源</option>
                <option v-for="s in moveSourceOptions" :key="s.key" :value="s.key">{{ s.label }}</option>
              </select>
              <select v-model="moveCat" aria-label="招式类别">
                <option value="">全部类别</option>
                <option value="物理">物理</option>
                <option value="特殊">特殊</option>
                <option value="变化">变化</option>
              </select>
              <select v-model="moveType" aria-label="招式属性">
                <option value="">全部属性</option>
                <option v-for="t in moveTypeOptions" :key="t" :value="t">{{ t }}</option>
              </select>
              <span class="moves-count"><b class="num">{{ filteredMoves.length }}</b> / {{ allMoves.length }}</span>
            </div>
            <div v-if="filteredMoves.length" class="moves-grid">
              <article
                v-for="m in filteredMoves" :key="m.name"
                class="move" :class="{ open: expandedMove === m.name, status: !m.isDamaging }"
                :style="{ '--tc': typeColor(m.type) }"
                role="button" tabindex="0"
                @click="toggleMove(m)"
                @keydown.enter.prevent="toggleMove(m)"
              >
                <span class="move-type" :style="typeStyle(m.type)">{{ m.type }}</span>
                <div class="move-main">
                  <div class="move-top">
                    <b>{{ m.name }}</b>
                    <span class="move-cat" :style="{ background: catColor(m.category) }">{{ m.category }}</span>
                    <span v-if="m.level && m.level !== '0' && m.level !== '—'" class="move-lv num">{{ m.level === '进化' ? '进化' : 'Lv.' + m.level }}</span>
                    <span v-if="m.machine" class="move-machine num">{{ m.machine }}</span>
                    <span v-if="m.hasDetail" class="move-full-flag">完整</span>
                  </div>
                  <div class="move-stats">
                    <span class="move-power num" :style="{ color: typeColor(m.type) }">{{ m.powerText || m.power || '—' }}</span>
                    <span>命中 {{ m.accuracyText || m.accuracy || '—' }}</span>
                    <span>PP {{ m.ppValue ?? m.pp ?? m.ppText ?? '—' }}<template v-if="m.ppValue != null && m.ppMax"> / {{ m.ppMax }}</template></span>
                    <span v-if="m.range" class="move-range">{{ m.range }}</span>
                  </div>
                  <div v-if="m.flags && m.flags.length" class="move-tags">
                    <span v-for="tag in m.flags.slice(0, 4)" :key="tag" :style="{ background: typeColor(m.type) }">{{ tag }}</span>
                    <span v-if="m.flags.length > 4" class="more-tag">+{{ m.flags.length - 4 }}</span>
                  </div>
                  <p v-if="m.description" class="move-desc">{{ m.description }}</p>
                  <div v-if="expandedMove === m.name" class="move-full">
                    <div v-if="m.additionalEffect" class="move-line special"><em>追加效果</em><span>{{ m.additionalEffect }}</span></div>
                    <div v-if="m.details" class="move-line"><em>详细机制</em><span>{{ m.details }}</span></div>
                    <div v-if="m.moveChanges" class="move-line"><em>版本变化</em><span>{{ m.moveChanges }}</span></div>
                    <div v-if="m.flags?.length" class="move-line"><em>判定</em><span class="move-flags"><i v-for="f in m.flags" :key="f">{{ f }}</i></span></div>
                    <div class="move-line"><em>来源</em><span>{{ (m.sources || []).map(sourceLabel).join(' / ') || '—' }}<template v-if="m.machine"> · {{ m.machine }}</template></span></div>
                    <div v-if="m.parents?.length" class="move-line"><em>遗传自</em><span>{{ m.parents.join('、') }}</span></div>
                  </div>
                </div>
                <AppIcon :name="expandedMove === m.name ? 'chev-up' : 'chev-down'" :size="12" class="move-chev" />
              </article>
            </div>
            <div v-else class="empty-state">
              <div class="big">没有匹配的招式</div>
              <p class="hint">换个关键词或清空筛选。</p>
            </div>
          </div>
        </div>

        <div v-else class="detail-state">
          <span class="spinner"></span>
          <span>{{ status }}</span>
        </div>
      </section>
    </div>
  </div>
</template>

<style scoped>
.overlay {
  position: fixed;
  inset: 0;
  z-index: 100;
  display: flex;
  justify-content: flex-end;
  background: rgba(7, 16, 11, .58);
  backdrop-filter: blur(4px);
  animation: fade-in .15s ease both;
}

.drawer {
  width: min(1220px, 96vw);
  height: 100%;
  display: grid;
  grid-template-columns: 340px minmax(0, 1fr);
  overflow: hidden;
  background: var(--surface);
  border-left: 1px solid var(--dark-line);
  box-shadow: -30px 0 80px -50px rgba(0, 0, 0, .8);
  animation: slide-in .26s cubic-bezier(.2, .8, .3, 1) both;
}
@keyframes slide-in {
  from { transform: translateX(28px); opacity: .55; }
  to { transform: none; opacity: 1; }
}

/* ---------- identity ---------- */
.identity {
  position: relative;
  display: flex;
  flex-direction: column;
  min-height: 0;
  overflow-y: auto;
  padding: 24px 24px 26px;
  color: var(--dark-ink);
  background:
    radial-gradient(110% 62% at 24% 6%, color-mix(in srgb, var(--pa) 42%, transparent), transparent 62%),
    radial-gradient(80% 46% at 100% 100%, color-mix(in srgb, var(--pb) 22%, transparent), transparent 70%),
    var(--dark);
  border-right: 1px solid var(--dark-line);
}
.identity::after {
  content: "";
  position: absolute;
  inset: 0;
  pointer-events: none;
  opacity: .22;
  background-image:
    linear-gradient(rgba(255, 255, 255, .06) 1px, transparent 1px),
    linear-gradient(90deg, rgba(255, 255, 255, .06) 1px, transparent 1px);
  background-size: 28px 28px;
}
.mobile-close {
  display: none;
  position: absolute;
  top: 12px;
  right: 12px;
  z-index: 3;
  width: 34px;
  height: 34px;
  align-items: center;
  justify-content: center;
  padding: 0;
  border: 1px solid rgba(255, 255, 255, .22);
  background: rgba(13, 23, 18, .55);
  color: #fff;
  cursor: pointer;
  backdrop-filter: blur(4px);
}
.watermark {
  position: absolute;
  right: -8px;
  bottom: -24px;
  font-size: 150px;
  font-weight: 700;
  line-height: .8;
  color: rgba(255, 255, 255, .045);
  pointer-events: none;
  letter-spacing: -.08em;
}
.id-top {
  position: relative;
  z-index: 1;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
}
.id-no { font-family: var(--font-mono); font-size: 11px; font-weight: 600; color: rgba(255, 255, 255, .72); }
.id-code { font-family: var(--font-mono); font-size: 9px; letter-spacing: .08em; color: rgba(255, 255, 255, .42); }

.sprite-wrap {
  position: relative;
  z-index: 1;
  height: 214px;
  margin: 8px 0 2px;
  display: flex;
  align-items: center;
  justify-content: center;
}
.sprite-glow {
  position: absolute;
  inset: 8% 4%;
  border-radius: 50%;
  background: radial-gradient(circle at 50% 52%, color-mix(in srgb, var(--pa) 55%, transparent), transparent 66%);
}
.sprite-wrap img {
  position: relative;
  width: 214px;
  height: 214px;
  object-fit: contain;
  filter: drop-shadow(0 18px 22px rgba(0, 0, 0, .4));
}

.id-names { position: relative; z-index: 1; }
.id-names h1 { font-size: 34px; font-weight: 800; letter-spacing: -.05em; line-height: 1.05; color: #fff; }
.id-en {
  margin-top: 3px;
  font-family: var(--font-mono);
  font-size: 10.5px;
  letter-spacing: .08em;
  color: rgba(255, 255, 255, .55);
  text-transform: uppercase;
}
.chips { display: flex; flex-wrap: wrap; gap: 5px; margin-top: 11px; }

.facts {
  position: relative;
  z-index: 1;
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 7px 12px;
  margin-top: 17px;
  padding-top: 15px;
  border-top: 1px solid rgba(255, 255, 255, .12);
}
.facts span {
  display: flex;
  flex-direction: column;
  gap: 1px;
  font-family: var(--font-disp);
  font-size: 12.5px;
  font-weight: 600;
  color: rgba(255, 255, 255, .82);
}
.facts b {
  font-family: var(--font-mono);
  font-size: 9px;
  font-weight: 500;
  letter-spacing: .06em;
  color: rgba(255, 255, 255, .4);
}

.forms { position: relative; z-index: 1; margin-top: 17px; }
.form-list { display: flex; flex-wrap: wrap; gap: 4px; margin-top: 6px; }
.form-chip {
  padding: 4px 9px;
  border: 1px solid rgba(255, 255, 255, .16);
  border-radius: var(--r-xs);
  background: transparent;
  color: rgba(255, 255, 255, .65);
  font-size: 10.5px;
  font-weight: 650;
  cursor: pointer;
}
.form-chip:hover { color: #fff; border-color: rgba(255, 255, 255, .38); }
.form-chip.on { background: #fff; border-color: #fff; color: var(--ink); }

.base-stats {
  position: relative;
  z-index: 1;
  margin-top: 20px;
  padding-top: 18px;
  border-top: 1px solid rgba(255, 255, 255, .12);
}
.stats-head {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  padding-bottom: 9px;
  margin-bottom: 8px;
  border-bottom: 1px solid rgba(255, 255, 255, .12);
}
.stats-head .data-label { color: rgba(255, 255, 255, .42); }
.stats-head b { font-size: 24px; font-weight: 700; color: #fff; line-height: 1; }
.stat-row {
  display: grid;
  grid-template-columns: 24px 34px 30px minmax(0, 1fr);
  align-items: center;
  gap: 7px;
  padding: 3.5px 0;
}
.s-short { font-family: var(--font-mono); font-size: 8.5px; color: rgba(255, 255, 255, .38); }
.s-label { font-size: 10.5px; color: rgba(255, 255, 255, .62); }
.s-val { font-size: 12.5px; font-weight: 700; color: #fff; text-align: right; }
.s-track { height: 5px; background: rgba(255, 255, 255, .1); overflow: hidden; }
.s-track i { display: block; height: 100%; }

/* ---------- main ---------- */
.main { display: flex; flex-direction: column; min-width: 0; min-height: 0; background: var(--surface); }
.detail-bar {
  flex: none;
  display: flex;
  align-items: stretch;
  justify-content: space-between;
  min-height: 55px;
  padding: 0 18px;
  border-bottom: 1px solid var(--line);
  background: var(--surface);
}
.tabs { display: flex; align-items: stretch; gap: 2px; }
.tab-btn {
  position: relative;
  display: inline-flex;
  align-items: center;
  gap: 7px;
  padding: 0 14px;
  border: 0;
  background: transparent;
  color: var(--ink-3);
  font-size: 13px;
  font-weight: 750;
  cursor: pointer;
}
.tab-btn:hover { color: var(--ink); }
.tab-btn.on { color: var(--ink); }
.tab-btn.on::after {
  content: "";
  position: absolute;
  left: 14px;
  right: 14px;
  bottom: 0;
  height: 2px;
  background: var(--signal);
}
.tab-dot { width: 5px; height: 5px; border-radius: 50%; background: var(--signal); }
.tab-count {
  min-width: 18px;
  padding: 0 5px;
  border-radius: var(--r-xs);
  background: var(--surface-2);
  font-size: 10px;
  color: var(--ink-3);
}
.close-btn {
  align-self: center;
  width: 34px;
  height: 34px;
  display: flex;
  align-items: center;
  justify-content: center;
  border: 1px solid var(--line);
  background: var(--surface);
  color: var(--ink-2);
  cursor: pointer;
}
.close-btn:hover { background: var(--surface-2); color: var(--ink); }

.detail-scroll { flex: 1; overflow-y: auto; padding: 22px 24px 36px; }
.tab-pane { animation: fade-up .2s ease both; }
.section { margin-bottom: 26px; }
.sub-section { margin-top: 22px; }
.sec-title .src-tag {
  font-family: var(--font-mono);
  font-size: 9px;
  font-weight: 600;
  color: var(--pitch);
  background: var(--pitch-soft);
  padding: 1px 6px;
  letter-spacing: .02em;
}

/* abilities */
.ability-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(240px, 1fr)); gap: 8px; }
.ability {
  padding: 11px 13px;
  border: 1px solid var(--line);
  border-left: 3px solid var(--pa);
  background: var(--surface);
  cursor: pointer;
  transition: border-color .14s, background .14s;
}
.ability:hover { border-color: var(--line-strong); background: var(--surface-2); }
.ability.open { border-color: var(--pitch); background: var(--pitch-wash); }
.ability-top { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
.ability-top b { font-size: 13.5px; font-weight: 750; }
.ability-count { margin-left: auto; font-family: var(--font-mono); font-size: 8.5px; color: var(--ink-4); }
.ability-chev { color: var(--ink-4); }
.hidden-tag {
  font-family: var(--font-mono);
  font-size: 8.5px;
  color: var(--gold);
  background: var(--gold-soft);
  padding: 1px 5px;
}
.ability p { margin-top: 4px; font-size: 12px; line-height: 1.6; color: var(--ink-2); }
.ability-full { margin-top: 7px; padding-top: 7px; border-top: 1px dashed var(--line-strong); cursor: default; }
.ability-line { font-size: 11px; line-height: 1.55; color: var(--ink-2); margin-top: 4px; }
.ability-line em {
  display: inline-block; margin-right: 6px; padding: 0 4px;
  border: 1px solid var(--line); background: var(--surface);
  font-family: var(--font-mono); font-size: 8px; font-style: normal; color: var(--ink-3);
}
.ability-line.preserve { white-space: pre-line; }
.ability-flags { display: flex; flex-wrap: wrap; gap: 4px; margin-top: 6px; }
.ability-flags span { padding: 1px 5px; border: 1px solid var(--line); background: var(--surface); font-size: 9px; color: var(--ink-2); }
.loading-row.small { min-height: 30px; padding: 0; justify-content: flex-start; font-size: 10px; }
.small { font-size: 10.5px; }

.overview-note {
  padding: 14px 16px;
  border: 1px dashed var(--line-strong);
  background: var(--surface-2);
}
.overview-note p { margin-top: 6px; font-size: 12px; line-height: 1.65; color: var(--ink-3); }

/* builds */
.build-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(290px, 1fr)); gap: 9px; }
.build {
  position: relative;
  padding: 12px 14px;
  background: var(--surface);
  border: 1px solid var(--line);
  clip-path: polygon(0 0, calc(100% - 14px) 0, 100% 14px, 100% 100%, 0 100%);
}
.build-head { display: flex; align-items: baseline; gap: 8px; margin-bottom: 8px; }
.build-idx { font-family: var(--font-mono); font-size: 9px; color: var(--ink-4); }
.build-head b { font-size: 13.5px; font-weight: 800; }
.build-kv { display: flex; flex-direction: column; gap: 3px; }
.build-kv span { font-size: 12px; color: var(--ink-2); }
.build-kv em { font-style: normal; font-family: var(--font-mono); font-size: 9px; color: var(--ink-4); margin-right: 7px; }
.build-kv small { color: var(--ink-4); font-size: 10px; }
.build-moves { display: flex; flex-wrap: wrap; gap: 4px; margin-top: 9px; }
.build-moves span {
  padding: 2px 7px;
  border: 1px solid var(--line);
  background: var(--surface-2);
  font-size: 10.5px;
  font-weight: 650;
  color: var(--ink-2);
}
.build-sp { margin-top: 8px; font-family: var(--font-mono); font-size: 10.5px; color: var(--ink-2); }
.build-sp em { font-style: normal; color: var(--ink-4); margin-right: 6px; }
.build-note { margin-top: 6px; font-size: 10.5px; line-height: 1.5; color: var(--ink-3); }

/* core pairs */
.pair-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(280px, 1fr)); gap: 8px; }
.pair {
  display: flex;
  gap: 10px;
  padding: 11px 13px;
  border: 1px solid var(--line);
  background: var(--surface);
}
.pair-grade {
  flex: none;
  width: 23px;
  height: 23px;
  display: flex;
  align-items: center;
  justify-content: center;
  color: #fff;
  font-family: var(--font-disp);
  font-size: 11px;
  font-weight: 800;
}
.pair-main { min-width: 0; }
.pair-names { display: flex; flex-wrap: wrap; align-items: center; gap: 5px; font-size: 13px; font-weight: 750; }
.pair-names i { font-style: normal; color: var(--ink-4); }
.pair-names .me { border-bottom: 2px solid var(--signal); }
.pair-meta { display: flex; gap: 10px; margin-top: 3px; font-family: var(--font-mono); font-size: 9.5px; color: var(--ink-3); }
.pair-note { margin-top: 4px; font-size: 10.5px; color: var(--ink-3); }

/* usage */
.usage-head { display: flex; align-items: flex-start; gap: 10px; }
.usage-head .sec-title { flex: 1; }
.usage-head .src-tag {
  font-family: var(--font-mono);
  font-size: 9px;
  color: var(--pitch);
  background: var(--pitch-soft);
  padding: 1px 6px;
  margin-top: 2px;
}
.usage-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(230px, 1fr)); gap: 8px; }
.usage-card { padding: 11px 13px; border: 1px solid var(--line); background: var(--surface); }
.usage-title {
  margin-bottom: 9px;
  padding-bottom: 7px;
  border-bottom: 1px solid var(--line);
  font-size: 11px;
  font-weight: 800;
}
.usage-row {
  display: grid;
  grid-template-columns: 92px minmax(0, 1fr) 42px;
  align-items: center;
  gap: 8px;
  margin-bottom: 5px;
  font-size: 11px;
}
.u-name { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; color: var(--ink-2); }
.u-track { height: 6px; background: rgba(17, 26, 21, .07); overflow: hidden; }
.u-track i { display: block; height: 100%; background: var(--pa); opacity: .85; }
.u-val { text-align: right; font-family: var(--font-mono); font-size: 9.5px; font-weight: 600; color: var(--ink-3); }

.ev-list { display: flex; flex-direction: column; gap: 6px; }
.ev-row {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 10px;
  padding: 8px 12px;
  border: 1px solid var(--line);
  background: var(--surface);
}
.ev-pct {
  padding: 1px 7px;
  background: var(--pitch);
  color: #fff;
  font-family: var(--font-mono);
  font-size: 9.5px;
}
.ev-item { font-family: var(--font-mono); font-size: 10.5px; color: var(--ink-2); }
.ev-item b { margin-right: 3px; font-weight: 600; color: var(--ink-4); }

.mate-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(150px, 1fr)); gap: 6px; }
.mate {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 6px 9px;
  border: 1px solid var(--line);
  background: var(--surface);
  color: var(--ink);
  text-align: left;
  font-size: 12px;
  font-weight: 650;
  cursor: pointer;
}
.mate:hover { border-color: var(--pa); background: var(--surface-2); }
.mate-rank { font-family: var(--font-mono); font-size: 9px; color: var(--ink-4); }
.mate img { width: 30px; height: 30px; object-fit: contain; }
.mate-initial {
  width: 30px;
  height: 30px;
  display: flex;
  align-items: center;
  justify-content: center;
  background: var(--surface-2);
  color: var(--ink-3);
  font-weight: 700;
}
.mate.flat { cursor: default; }
.mate.flat:hover { border-color: var(--line); background: var(--surface); }

/* moves */
.move-summary { display: flex; gap: 14px; flex-wrap: wrap; margin-bottom: 9px; font-size: 10.5px; color: var(--ink-3); }
.move-summary b { color: var(--ink); font-size: 13px; margin-right: 2px; }
.moves-toolbar { display: flex; align-items: center; gap: 8px; margin-bottom: 12px; flex-wrap: wrap; }
.moves-toolbar .search-box { flex: 1; min-width: 180px; max-width: 380px; height: 34px; }
.moves-toolbar select { height: 34px; min-width: 92px; font-size: 11px; }
.moves-count { margin-left: auto; font-size: 11.5px; color: var(--ink-3); }
.moves-count b { color: var(--ink); font-size: 13px; }
.moves-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; align-items: start; }
.move {
  display: flex;
  gap: 9px;
  padding: 10px 12px;
  border: 1px solid var(--line);
  border-left: 3px solid var(--tc);
  background: var(--surface);
  cursor: pointer;
  transition: border-color .13s, background .13s;
}
.move:hover { border-color: var(--line-strong); background: var(--surface-2); }
.move.open { border-color: var(--tc); background: var(--surface-2); }
.move.status { border-left-style: dashed; }
.move-type {
  flex: none;
  align-self: flex-start;
  min-width: 32px;
  padding: 3px 6px;
  text-align: center;
  font-size: 10px;
  font-weight: 750;
  color: #fff;
  text-shadow: 0 1px 1px rgba(0, 0, 0, .2);
}
.move-main { min-width: 0; flex: 1; }
.move-top { display: flex; align-items: center; flex-wrap: wrap; gap: 6px; }
.move-top b { font-size: 13px; font-weight: 750; }
.move-cat {
  padding: 1px 6px;
  color: #fff;
  font-size: 9px;
  font-weight: 700;
}
.move-lv, .move-machine { font-family: var(--font-mono); font-size: 8.5px; color: var(--ink-4); }
.move-full-flag {
  padding: 0 4px;
  border: 1px solid var(--pitch);
  color: var(--pitch);
  font-family: var(--font-mono);
  font-size: 7.5px;
  line-height: 13px;
}
.move-stats { display: flex; align-items: baseline; gap: 9px; margin-top: 5px; font-size: 10.5px; color: var(--ink-3); flex-wrap: wrap; }
.move-power { font-size: 17px; font-weight: 700; line-height: 1; }
.move-range { font-size: 9px; color: var(--ink-4); }
.move-tags { display: flex; flex-wrap: wrap; gap: 4px; margin-top: 5px; }
.move-tags span { padding: 1px 6px; color: #fff; font-size: 9px; font-weight: 600; opacity: .9; }
.move-tags .more-tag { background: var(--surface-2) !important; color: var(--ink-3); border: 1px dashed var(--line-strong); opacity: 1; }
.move-desc { margin-top: 5px; font-size: 11px; line-height: 1.5; color: var(--ink-2); }
.move-chev { flex: none; align-self: flex-start; margin-top: 2px; color: var(--ink-4); }
.move-full { margin-top: 8px; padding-top: 8px; border-top: 1px dashed var(--line-strong); cursor: default; }
.move-line { display: flex; gap: 7px; font-size: 10.5px; line-height: 1.55; color: var(--ink-2); margin-top: 5px; }
.move-line em {
  flex: none; align-self: flex-start; min-width: 40px;
  padding: 0 4px;
  border: 1px solid var(--line); background: var(--surface);
  font-family: var(--font-mono); font-size: 8px; font-style: normal; color: var(--ink-3);
  text-align: center;
}
.move-line.special em { border-color: var(--signal); color: var(--signal); background: var(--signal-soft); }
.move-line span { white-space: pre-line; }
.move-flags { display: flex; flex-wrap: wrap; gap: 3px; }
.move-flags i { font-style: normal; padding: 0 4px; border: 1px solid var(--line); font-size: 9px; }

.detail-state {
  flex: 1;
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 10px;
  color: var(--ink-3);
  font-size: 13px;
}

/* ---------- responsive ---------- */
@media (max-width: 980px) {
  .drawer { grid-template-columns: 280px minmax(0, 1fr); }
  .identity { padding: 20px 18px 22px; }
  .sprite-wrap { height: 176px; }
  .sprite-wrap img { width: 176px; height: 176px; }
  .id-names h1 { font-size: 28px; }
  .moves-grid { grid-template-columns: 1fr; }
}

@media (max-width: 780px) {
  .drawer { display: block; overflow-y: auto; width: 100%; }
  .mobile-close { display: flex; }
  .identity {
    min-height: 0;
    overflow: visible;
    padding: 18px 18px 20px;
    border-right: 0;
    border-bottom: 1px solid var(--dark-line);
  }
  .identity::after { opacity: .12; }
  .id-top { margin-bottom: 2px; }
  .sprite-wrap { height: 148px; margin: 4px 0 0; }
  .sprite-wrap img { width: 148px; height: 148px; }
  .id-names h1 { font-size: 27px; }
  .facts { grid-template-columns: repeat(2, 1fr); }
  .base-stats { margin-top: 16px; padding-top: 14px; border-top: 1px solid rgba(255,255,255,.12); }
  .base-stats .stat-row { grid-template-columns: 24px 38px 34px minmax(0, 1fr); }
  .watermark { font-size: 100px; bottom: 40%; }
  .main { display: block; }
  .detail-bar { position: sticky; top: 0; z-index: 6; }
  .detail-scroll { overflow: visible; padding: 16px 15px 30px; }
  .build-grid, .pair-grid { grid-template-columns: 1fr; }
  .tab-btn { padding: 0 10px; font-size: 12.5px; }
  .tab-btn.on::after { left: 10px; right: 10px; }
  .tab-count { display: none; }
  .moves-toolbar .search-box { max-width: none; }
}

@media (max-width: 460px) {
  .sprite-wrap { height: 130px; }
  .sprite-wrap img { width: 130px; height: 130px; }
  .id-names h1 { font-size: 24px; }
  .facts { gap: 6px 10px; }
  .facts span { font-size: 11.5px; }
  .ability-grid { grid-template-columns: 1fr; }
  .usage-grid { grid-template-columns: 1fr; }
  .mate-grid { grid-template-columns: 1fr 1fr; }
}
</style>
