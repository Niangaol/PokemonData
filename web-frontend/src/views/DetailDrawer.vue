<script setup>
import { ref, computed, watch, onMounted } from 'vue'
import AppIcon from '../components/AppIcon.vue'
import { typeColor, rgba, lighten, readableOn } from '../theme/types'
import { pokeTheme } from '../theme/pokemon'

const props = defineProps({ no: { type: Number, default: 0 } })
const emit = defineEmits(['close', 'select'])

const detail = ref(null)
const status = ref('加载中…')
const formIdx = ref(0)
const abilityDesc = ref({})
const usageData = ref(null)
const usageSource = ref('')
const moveQuery = ref('')

const API = 'http://localhost:5000'
function apiUrl(u) { return u && u.startsWith('http') ? u : API + (u || '') }
function imageUrl(no) { return API + '/api/pokemon/' + no + '/image' }

async function loadAbilityDesc() {
  try {
    const r = await fetch(API + '/api/battle/abilities').then(x => x.json())
    const map = {}
    for (const a of (r.items || [])) map[a.nameZh] = a.description
    abilityDesc.value = map
  } catch (e) { /* 描述缺失不影响主流程 */ }
}

// 环境使用率（百分比口径）：双打优先，单打仅兜底。
// championslab 的推荐配置是另一套口径（无数值百分比），单独走 loadBuilds()
const USAGE_SOURCES = [
  { url: no => API + '/api/battle/usage?no=' + no, label: '双打' },
  { url: no => API + '/api/battle/opgg-usage?no=' + no, label: '单打（兜底）' },
]

async function loadUsage() {
  usageData.value = null
  usageSource.value = ''
  if (!detail.value) return
  const no = detail.value.summary.nationalNo
  for (const s of USAGE_SOURCES) {
    try {
      const r = await fetch(s.url(no)).then(x => x.ok ? x.json() : null)
      if (r && r.found) { usageData.value = r.data; usageSource.value = s.label; return }
    } catch (e) { /* 试下一个源 */ }
  }
}

// championslab 推荐配置（Suggested Builds）：特性/道具/性格/招式/SP
const builds = ref(null)
// 包含该宝可梦的核心搭档组合
const corePairs = ref([])
async function loadBuilds() {
  builds.value = null
  corePairs.value = []
  if (!props.no) return
  try {
    const r = await fetch(API + '/api/battle/clab-usage?no=' + props.no).then(x => x.ok ? x.json() : null)
    if (r && r.found) builds.value = r.data
  } catch (e) { /* 无数据则不显示该节 */ }
  try {
    const r = await fetch(API + '/api/battle/clab-core-pairs?no=' + props.no).then(x => x.ok ? x.json() : null)
    if (r && (r.items || []).length) corePairs.value = r.items
  } catch (e) { /* 无数据则不显示该节 */ }
}

function gradeColor(g) {
  if (g === 'S') return '#c9a52f'
  if (g === 'A') return '#3d86c9'
  if (g === 'B') return '#3f9a63'
  return '#8d8377'
}
function spText(b) {
  if (!b || !b.sp) return ''
  const L = [['hp', 'HP'], ['attack', '攻'], ['defense', '防'], ['spAttack', '特攻'], ['spDefense', '特防'], ['speed', '速']]
  return L.map(([k, lab]) => (b.sp[k] > 0 ? lab + b.sp[k] : '')).filter(Boolean).join(' ')
}

async function load() {
  if (!props.no) { status.value = '请选择宝可梦'; return }
  loadAbilityDesc()
  status.value = '加载中…'
  try {
    const d = await fetch(API + '/api/pokemon/' + props.no).then(x => x.json())
    detail.value = d
    status.value = ''
    formIdx.value = 0
    loadUsage()
    loadBuilds()
  } catch (e) { status.value = '加载失败' }
}

watch(formIdx, () => loadUsage())
watch(() => props.no, () => { formIdx.value = 0; moveQuery.value = ''; load() })
onMounted(load)

const curForm = computed(() => detail.value?.forms?.[formIdx.value])

const curTypes = computed(() => {
  const t = curForm.value?.types || detail.value?.summary?.types || []
  return t.map(x => typeof x === 'string' ? x : x.name)
})

const theme = computed(() => pokeTheme(props.no, formIdx.value, curTypes.value))

const statsData = computed(() => {
  const s = detail.value?.stats?.[formIdx.value]
  if (!s) return null
  return {
    hp: s.hp, atk: s.atk, def: s.def, spa: s.spa, spd: s.spd, spe: s.spe,
    total: (s.hp || 0) + (s.atk || 0) + (s.def || 0) + (s.spa || 0) + (s.spd || 0) + (s.spe || 0),
  }
})

const STAT_ROWS = [
  { key: 'hp', label: 'HP', color: '#cf4b4b' },
  { key: 'atk', label: '攻击', color: '#dd8a2b' },
  { key: 'def', label: '防御', color: '#c9a52f' },
  { key: 'spa', label: '特攻', color: '#3d86c9' },
  { key: 'spd', label: '特防', color: '#3f9a63' },
  { key: 'spe', label: '速度', color: '#8f63c9' },
]

const curAbilities = computed(() => {
  const f = curForm.value
  if (f && f.abilities?.length) return f.abilities.map(a => ({ name: a.name, hidden: !!a.isHidden }))
  return (detail.value?.summary?.abilities || []).map(a => ({ name: String(a).replace('（隐藏）', ''), hidden: String(a).includes('隐藏') }))
})

const allMoves = computed(() => {
  const d = detail.value
  if (!d) return []
  const seen = new Set(), out = []
  for (const k of ['learnableMoves', 'machineMoves', 'eggMoves'])
    for (const m of (d[k] || []))
      if (!seen.has(m.name)) { seen.add(m.name); out.push(m) }
  const q = moveQuery.value.trim()
  return q ? out.filter(m => m.name.includes(q) || (m.type || '').includes(q)) : out
})

const CAT_COLOR = { '物理': '#c0503a', '特殊': '#3d7fc0', '变化': '#7a6a9c', '变化招式': '#7a6a9c' }

function catColor(c) { return CAT_COLOR[c] || '#7a6a9c' }
function spriteSrc() {
  if (formIdx.value === 0 || !curForm.value?.image) return imageUrl(detail.value.summary.nationalNo)
  return apiUrl(curForm.value.image)
}
function abilityText(name) { return abilityDesc.value[name] || '' }
function pct(v) { return Math.min(100, Number(v) || 0) }
function formLabel(f, i) { return f?.name || (i === 0 ? '原始形态' : '形态 ' + (i + 1)) }
function heroStyle() {
  const t = theme.value
  return {
    background: t.gradient,
    '--on-hero': t.onA,
  }
}
function moveStyle(m) {
  const c = typeColor(m.type)
  return { borderColor: rgba(c, .55), background: 'linear-gradient(180deg, ' + lighten(c, .955) + ', ' + lighten(c, .90) + ')' }
}
function typeStyle(t) { return { background: typeColor(t) } }
function partnerImg(p) { return API + '/img/dex/' + (p.no || '') + '.png' }

// 队友：优先带编号的 partners（可点进详情），否则用整队中文名单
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
    <div class="drawer" :style="{ '--pa': theme.a, '--pb': theme.b }">
      <button class="close" @click="emit('close')"><AppIcon name="close" :size="15" /></button>

      <div v-if="detail" class="content">
        <!-- 顶部英雄区：宝可梦专属配色 -->
        <div class="hero" :style="heroStyle()">
          <span class="hero-mesh"></span>
          <div class="hero-art">
            <span class="hero-glow" :style="{ background: 'radial-gradient(circle at 50% 55%, ' + rgba(theme.a, .55) + ', transparent 62%)' }"></span>
            <img :src="spriteSrc()" :alt="detail.summary.nameZh" />
          </div>
          <div class="hero-tx">
            <div class="hero-no num">{{ '#' + String(detail.summary.nationalNo).padStart(4, '0') }}</div>
            <h1>{{ detail.summary.nameZh }}</h1>
            <div class="hero-en">{{ detail.summary.nameEn }}</div>
            <div class="hero-chips">
              <span v-for="t in curTypes" :key="t" class="tchip" :style="typeStyle(t)">{{ t }}</span>
            </div>
            <div class="hero-facts">
              <span v-if="detail.summary.category"><b>分类</b>{{ detail.summary.category }}</span>
              <span v-if="detail.summary.heightCm"><b>身高</b>{{ (detail.summary.heightCm / 100).toFixed(1) }} m</span>
              <span v-if="detail.summary.weightKg"><b>体重</b>{{ detail.summary.weightKg }} kg</span>
              <span v-if="detail.summary.catchRate"><b>捕获率</b>{{ detail.summary.catchRate }}</span>
            </div>
          </div>
        </div>

        <!-- 形态切换 -->
        <div v-if="(detail.forms || []).length > 1" class="forms">
          <button
            v-for="(f, fi) in detail.forms" :key="fi"
            class="form" :class="{ on: formIdx === fi }"
            @click="formIdx = fi"
          >{{ formLabel(f, fi) }}</button>
        </div>

        <div class="panes">
          <!-- 特性（放最上方） -->
          <section v-if="curAbilities.length" class="sec">
            <h4 class="sec-title"><span class="dot" :style="{ background: theme.a }"></span>特性</h4>
            <div class="abilities">
              <div v-for="a in curAbilities" :key="a.name" class="ability">
                <div class="ab-name">
                  {{ a.name }}
                  <span v-if="a.hidden" class="hidden">隐藏特性</span>
                </div>
                <div class="ab-desc">{{ abilityText(a.name) || '暂无描述' }}</div>
              </div>
            </div>
          </section>

          <!-- 种族值 -->
          <section v-if="statsData" class="sec">
            <h4 class="sec-title"><span class="dot" :style="{ background: theme.b }"></span>种族值</h4>
            <div class="stats">
              <div v-for="r in STAT_ROWS" :key="r.key" class="stat">
                <span class="s-lab">{{ r.label }}</span>
                <span class="s-val num" :style="{ color: r.color }">{{ statsData[r.key] }}</span>
                <span class="s-bar"><i :style="{ width: Math.min(100, (statsData[r.key] || 0) / 160 * 100) + '%', background: r.color }"></i></span>
              </div>
              <div class="stat total">
                <span class="s-lab">合计</span>
                <span class="s-val num">{{ statsData.total }}</span>
                <span class="s-bar"><i :style="{ width: Math.min(100, statsData.total / 720 * 100) + '%' }"></i></span>
              </div>
            </div>
          </section>
        </div>

        <!-- 推荐配置（championslab 官方口径） -->
        <section v-if="builds" class="sec wide">
          <h4 class="sec-title">
            <span class="dot" :style="{ background: theme.a }"></span>冠军推荐配置
            <span class="src">championslab</span>
            <span v-if="builds.tier" class="count">分级 {{ builds.tier }}</span>
            <span v-if="builds.usageRate != null" class="count num">使用率 {{ builds.usageRate }}%</span>
          </h4>
          <div class="build-grid">
            <div v-for="(b, bi) in builds.sets" :key="bi" class="build" :style="{ borderColor: rgba(theme.a, .35) }">
              <div class="b-name">{{ b.name }}</div>
              <div class="b-kv">
                <span v-if="b.nature"><b>性格</b>{{ b.nature }}</span>
                <span v-if="b.ability"><b>特性</b>{{ b.ability }}<em v-if="b.preMegaAbility">（Mega 前 {{ b.preMegaAbility }}）</em></span>
                <span v-if="b.item"><b>道具</b>{{ b.item }}</span>
              </div>
              <div class="b-moves">
                <span v-for="(m, mi) in b.moves" :key="mi" class="b-mv">{{ m }}</span>
              </div>
              <div v-if="spText(b)" class="b-sp"><b>SP</b>{{ spText(b) }}</div>
              <div v-if="b.notes" class="b-note">{{ b.notes }}</div>
            </div>
          </div>
        </section>

        <!-- 核心搭档（championslab） -->
        <section v-if="corePairs.length" class="sec wide">
          <h4 class="sec-title">
            <span class="dot" :style="{ background: theme.b }"></span>核心搭档
            <span class="src">championslab</span>
          </h4>
          <div class="pair-grid">
            <div v-for="(p, pi) in corePairs" :key="pi" class="cpair">
              <div class="cp-top">
                <b class="cp-grade" :style="{ background: gradeColor(p.grade) }">{{ p.grade || '-' }}</b>
                <span class="cp-names">
                  <span :class="{ me: p.pairNos.includes(no) }">{{ p.pair[0] }}</span>
                  <i>+</i>
                  <span :class="{ me: p.pairNos.includes(no) }">{{ p.pair[1] }}</span>
                </span>
              </div>
              <div class="cp-meta">
                <span v-if="p.winRate != null" class="num">WR {{ p.winRate }}%</span>
                <span v-if="p.usage != null" class="num">使用 {{ p.usage }}%</span>
              </div>
              <div v-if="p.note" class="cp-note">{{ p.note }}</div>
            </div>
          </div>
        </section>

        <!-- 对战数据 -->
        <section v-if="usageData" class="sec wide">
          <h4 class="sec-title">
            <span class="dot" :style="{ background: theme.a }"></span>冠军双打使用数据
            <span v-if="usageSource" class="src">{{ usageSource }}</span>
          </h4>
          <div class="u-grid">
            <div v-if="(usageData.moves || []).length" class="u-card">
              <div class="u-hd">招式使用率</div>
              <div v-for="(m, mi) in usageData.moves.slice(0, 8)" :key="m.name" class="u-row">
                <span class="u-name">{{ m.name }}</span>
                <span class="u-bar"><i :style="{ width: pct(m.val ?? m.pct) + '%', background: theme.a }"></i></span>
                <span class="u-val num">{{ m.val ?? m.pct }}%</span>
              </div>
            </div>
            <div v-if="(usageData.items || []).length" class="u-card">
              <div class="u-hd">携带道具</div>
              <div v-for="(m, mi) in usageData.items.slice(0, 6)" :key="m.name" class="u-row">
                <span class="u-name">{{ m.name }}</span>
                <span class="u-bar"><i :style="{ width: pct(m.val ?? m.pct) + '%', background: theme.b }"></i></span>
                <span class="u-val num">{{ m.val ?? m.pct }}%</span>
              </div>
            </div>
            <div v-if="(usageData.abilities || []).length" class="u-card">
              <div class="u-hd">特性使用率</div>
              <div v-for="(m, mi) in usageData.abilities.slice(0, 6)" :key="m.name" class="u-row">
                <span class="u-name">{{ m.name }}</span>
                <span class="u-bar"><i :style="{ width: pct(m.val ?? m.pct) + '%', background: theme.a }"></i></span>
                <span class="u-val num">{{ m.val ?? m.pct }}%</span>
              </div>
            </div>
            <div v-if="(usageData.natures || []).length" class="u-card">
              <div class="u-hd">性格</div>
              <div v-for="(m, mi) in usageData.natures.slice(0, 6)" :key="m.name" class="u-row">
                <span class="u-name">{{ m.name }}</span>
                <span class="u-bar"><i :style="{ width: pct(m.val ?? m.pct) + '%', background: theme.b }"></i></span>
                <span class="u-val num">{{ m.val ?? m.pct }}%</span>
              </div>
            </div>
          </div>

          <div v-if="(usageData.evs || []).length" class="evs">
            <div class="u-hd">努力值配置</div>
            <div class="ev-list">
              <div v-for="(e, ei) in usageData.evs.slice(0, 3)" :key="ei" class="ev">
                <span class="ev-pct num" :style="{ background: theme.a }">{{ e.pct }}%</span>
                <span v-for="(v, k) in e.spread" :key="k" class="ev-item"><b>{{ k }}</b>{{ v }}</span>
              </div>
            </div>
          </div>

          <div v-if="teammates.length" class="partners">
            <div class="u-hd">常见队友</div>
            <div class="mate-grid">
              <button
                v-for="(p, ti) in teammates" :key="p.name + ti"
                class="mate" :class="{ flat: !p.no }" @click="p.no && emit('select', p.no)"
              >
                <span class="mate-rank num">{{ ti + 1 }}</span>
                <img v-if="p.no" :src="partnerImg(p)" :alt="p.name" loading="lazy" @error="e => e.target.style.visibility = 'hidden'" />
                <span class="mate-initial" v-else>{{ p.name.slice(0, 1) }}</span>
                <span class="mate-name">{{ p.name }}</span>
              </button>
            </div>
          </div>
        </section>

        <!-- 招式 -->
        <section class="sec wide">
          <h4 class="sec-title">
            <span class="dot" :style="{ background: theme.b }"></span>可学招式
            <span class="count num">{{ allMoves.length }}</span>
            <span class="mv-search">
              <AppIcon name="search" :size="13" />
              <input v-model="moveQuery" placeholder="筛选招式 / 属性" />
            </span>
          </h4>
          <div class="moves">
            <div v-for="m in allMoves" :key="m.name" class="move" :style="moveStyle(m)">
              <span class="mv-type" :style="typeStyle(m.type)">{{ m.type }}</span>
              <div class="mv-main">
                <div class="mv-top">
                  <span class="mv-name">{{ m.name }}</span>
                  <span class="mv-cat" :style="{ background: catColor(m.category) }">{{ m.category }}</span>
                  <span v-if="m.level && m.level !== '0'" class="mv-lv num">Lv.{{ m.level }}</span>
                </div>
                <div class="mv-meta">
                  <span v-if="m.power" class="pw" :style="{ color: typeColor(m.type) }">{{ m.power }}</span>
                  <span v-if="m.accuracy">命中 {{ m.accuracy }}</span>
                  <span v-if="m.pp">PP {{ m.pp }}</span>
                </div>
                <div v-if="m.effectTags && m.effectTags.length" class="mv-tags">
                  <span v-for="tag in m.effectTags" :key="tag" :style="{ background: typeColor(m.type) }">{{ tag }}</span>
                </div>
                <div v-if="m.description" class="mv-desc">{{ m.description }}</div>
              </div>
            </div>
          </div>
        </section>
      </div>

      <div v-else class="empty-state">
        <div class="big">{{ status }}</div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.overlay {
  position: fixed; inset: 0; z-index: 100; padding: 22px;
  display: flex; align-items: center; justify-content: center;
  background: rgba(24, 20, 15, .52); backdrop-filter: blur(5px);
  animation: fade-in .16s ease both;
}
.drawer {
  position: relative; width: min(1080px, 97vw); max-height: 93vh; overflow-y: auto;
  background: var(--paper); border-radius: 20px; box-shadow: var(--sh-3);
  animation: pop-in .22s cubic-bezier(.2,.8,.3,1) both;
}
.close {
  position: sticky; top: 14px; float: right; margin-right: 14px; z-index: 6;
  width: 32px; height: 32px; border-radius: 50%; cursor: pointer;
  display: flex; align-items: center; justify-content: center;
  border: 1px solid rgba(255,255,255,.35); background: rgba(24,20,15,.32);
  color: #fff; backdrop-filter: blur(6px);
}
.close:hover { background: rgba(24,20,15,.55); }

/* ---------- 英雄区 ---------- */
.hero {
  position: relative; overflow: hidden;
  display: flex; align-items: center; gap: 22px;
  padding: 26px 30px 24px; color: var(--on-hero);
  border-radius: 20px 20px 0 0;
}
.hero-mesh {
  position: absolute; inset: 0; opacity: .18; pointer-events: none;
  background: repeating-linear-gradient(118deg, rgba(255,255,255,.5) 0 1px, transparent 1px 18px);
}
.hero-art { position: relative; flex: none; width: 168px; height: 168px; display: flex; align-items: center; justify-content: center; }
.hero-glow { position: absolute; inset: -6%; border-radius: 50%; }
.hero-art img {
  position: relative; width: 168px; height: 168px; object-fit: contain;
  filter: drop-shadow(0 12px 18px rgba(0,0,0,.32));
}
.hero-tx { position: relative; min-width: 0; }
.hero-no {
  font-size: 12px; font-weight: 700; letter-spacing: .16em;
  opacity: .88; margin-bottom: 2px;
}
.hero-tx h1 { font-size: 33px; letter-spacing: -.02em; line-height: 1.12; }
.hero-en {
  font-family: var(--font-disp); font-size: 13px; letter-spacing: .1em;
  text-transform: uppercase; opacity: .8; margin-top: 2px;
}
.hero-chips { display: flex; gap: 6px; margin-top: 11px; }
.hero-facts { display: flex; flex-wrap: wrap; gap: 6px 16px; margin-top: 13px; font-size: 12.5px; opacity: .92; }
.hero-facts b { font-weight: 700; opacity: .7; margin-right: 5px; font-size: 10.5px; letter-spacing: .1em; }

/* ---------- 形态 ---------- */
.forms {
  display: flex; gap: 6px; overflow-x: auto; overflow-y: hidden;
  padding: 14px 30px 4px; scrollbar-width: thin;
}
.form {
  flex: none;
  padding: 5px 13px; border-radius: 99px; cursor: pointer; font-size: 12px; font-weight: 650;
  border: 1px solid var(--line-2); background: var(--card); color: var(--ink-2);
  transition: all .15s;
}
.form:hover { border-color: var(--pa); color: var(--ink); }
.form.on { background: var(--ink); border-color: var(--ink); color: #f4efe6; }

/* ---------- 布局 ---------- */
.panes { display: grid; grid-template-columns: 1fr 1fr; gap: 22px; padding: 20px 30px 0; }
.sec { min-width: 0; }
.sec.wide { padding: 22px 30px 0; }
.content > .sec.wide:last-child { padding-bottom: 30px; }
.sec-title { margin-bottom: 10px; }
.sec-title .count { color: var(--ink-4); font-size: 11.5px; letter-spacing: 0; }
.mv-search {
  margin-left: auto; display: flex; align-items: center; gap: 6px;
  border: 1px solid var(--line-2); background: var(--card); border-radius: 99px;
  padding: 3px 11px; color: var(--ink-3);
}
.mv-search input { border: 0; background: transparent; font-size: 12px; width: 130px; padding: 0; }
.mv-search input:focus { box-shadow: none; }

/* ---------- 特性 ---------- */
.abilities { display: flex; flex-direction: column; gap: 8px; }
.ability {
  padding: 11px 14px; border-radius: 13px;
  background: var(--card); border: 1px solid var(--line); box-shadow: var(--sh-1);
  border-left: 3px solid var(--pa);
}
.ab-name { font-size: 13.5px; font-weight: 750; display: flex; align-items: center; gap: 8px; }
.hidden {
  font-size: 10px; font-weight: 700; letter-spacing: .06em;
  background: var(--gold-soft); color: var(--gold); border-radius: 99px; padding: 1px 8px;
}
.ab-desc { margin-top: 3px; font-size: 12.5px; color: var(--ink-2); line-height: 1.6; }

/* ---------- 种族值 ---------- */
.stats { display: flex; flex-direction: column; gap: 5px; }
.stat {
  display: grid; grid-template-columns: 48px 42px 1fr; align-items: center; gap: 10px;
  padding: 6px 13px; border-radius: 10px; background: var(--card);
  border: 1px solid var(--line);
}
.s-lab { font-size: 12px; font-weight: 700; color: var(--ink-3); }
.s-val { font-size: 15px; font-weight: 700; text-align: right; }
.s-bar { height: 7px; border-radius: 99px; background: rgba(24,20,15,.07); overflow: hidden; }
.s-bar i { display: block; height: 100%; border-radius: 99px; transition: width .35s cubic-bezier(.2,.8,.3,1); }
.stat.total { background: linear-gradient(120deg, var(--card), var(--card-2)); }
.stat.total .s-bar i { background: linear-gradient(90deg, var(--pa), var(--pb)); }

/* ---------- 使用数据 ---------- */
.u-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(230px, 1fr)); gap: 10px; }
.u-card {
  background: var(--card); border: 1px solid var(--line); border-radius: 13px;
  padding: 12px 14px; box-shadow: var(--sh-1);
}
.u-hd { font-size: 11px; font-weight: 750; letter-spacing: .12em; color: var(--ink-3); margin-bottom: 8px; }
.u-row { display: grid; grid-template-columns: 108px 1fr 44px; gap: 8px; align-items: center; margin-bottom: 4px; font-size: 12px; }
.u-name { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; font-weight: 600; }
.u-bar { height: 8px; border-radius: 99px; background: rgba(24,20,15,.07); overflow: hidden; }
.u-bar i { display: block; height: 100%; border-radius: 99px; opacity: .85; }
.u-val { text-align: right; font-weight: 700; color: var(--ink-2); }

.evs, .partners { margin-top: 14px; }
.ev-list { display: flex; flex-direction: column; gap: 6px; }
.ev {
  display: flex; align-items: center; flex-wrap: wrap; gap: 10px;
  background: var(--card); border: 1px solid var(--line); border-radius: 11px; padding: 8px 13px;
}
.ev-pct { color: #fff; font-size: 11.5px; font-weight: 700; border-radius: 99px; padding: 1px 10px; }
.ev-item { font-size: 12.5px; }
.ev-item b { color: var(--ink-3); font-weight: 700; margin-right: 3px; font-size: 11px; }

.mate-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(140px, 1fr)); gap: 8px; }
.mate {
  display: flex; align-items: center; gap: 9px; cursor: pointer; text-align: left;
  background: var(--card); border: 1px solid var(--line); border-radius: 11px; padding: 6px 11px;
  box-shadow: var(--sh-1); transition: transform .14s, border-color .16s;
}
.mate:hover { transform: translateY(-2px); border-color: var(--pa); }
.mate-rank { font-size: 11px; font-weight: 700; color: var(--ink-4); min-width: 13px; }
.mate img { width: 32px; height: 32px; object-fit: contain; }
.mate-name { font-size: 12.5px; font-weight: 650; }
.mate.flat { cursor: default; }
.mate.flat:hover { transform: none; border-color: var(--line); }
.mate-initial {
  width: 32px; height: 32px; flex: none; border-radius: 9px;
  display: flex; align-items: center; justify-content: center;
  background: var(--card-2); color: var(--ink-3); font-size: 13px; font-weight: 700;
}
.pair-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(280px, 1fr)); gap: 8px; }
.cpair { padding: 10px 13px; border-radius: 12px; background: var(--card); border: 1px solid var(--line); box-shadow: var(--sh-1); }
.cp-top { display: flex; align-items: center; gap: 9px; }
.cp-grade {
  flex: none; width: 22px; height: 22px; border-radius: 7px;
  display: flex; align-items: center; justify-content: center;
  color: #fff; font-size: 11px; font-weight: 800;
}
.cp-names { font-size: 13px; font-weight: 750; display: flex; align-items: center; gap: 5px; flex-wrap: wrap; }
.cp-names i { font-style: normal; color: var(--ink-4); font-weight: 700; }
.cp-names .me { border-bottom: 2px solid var(--pa); }
.cp-meta { display: flex; gap: 10px; margin-top: 5px; font-size: 11px; color: var(--ink-3); font-weight: 650; }
.cp-note { margin-top: 4px; font-size: 11px; color: var(--ink-3); line-height: 1.5; }
.build-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(300px, 1fr)); gap: 10px; }
.build {
  padding: 11px 14px; border-radius: 13px; border: 1.5px solid var(--line-2);
  background: var(--card); box-shadow: var(--sh-1);
}
.b-name { font-size: 13.5px; font-weight: 750; margin-bottom: 6px; }
.b-kv { display: flex; flex-wrap: wrap; gap: 4px 14px; font-size: 12px; }
.b-kv b { font-weight: 700; color: var(--ink-3); font-size: 10.5px; margin-right: 4px; letter-spacing: .06em; }
.b-kv em { font-style: normal; color: var(--ink-4); font-size: 10.5px; }
.b-moves { display: flex; flex-wrap: wrap; gap: 4px; margin-top: 7px; }
.b-mv {
  font-size: 11px; font-weight: 650; padding: 2px 8px; border-radius: 6px;
  background: var(--card-2); border: 1px solid var(--line); color: var(--ink-2);
}
.b-sp { margin-top: 7px; font-size: 11.5px; font-weight: 650; color: var(--ink-2); }
.b-sp b { color: var(--ink-3); font-size: 10.5px; margin-right: 5px; letter-spacing: .08em; }
.b-note { margin-top: 5px; font-size: 11px; color: var(--ink-3); line-height: 1.5; }
.sec-title .src {
  margin-left: auto; font-size: 10.5px; font-weight: 700; letter-spacing: .04em;
  color: var(--teal); background: var(--teal-soft); border-radius: 99px; padding: 2px 9px;
  text-transform: none;
}

/* ---------- 招式 ---------- */
.moves { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
.move {
  display: flex; gap: 10px; padding: 10px 13px; border-radius: 13px;
  border: 1.5px solid var(--line-2);
}
.mv-type {
  flex: none; align-self: flex-start; min-width: 34px; text-align: center;
  font-size: 10.5px; font-weight: 750; color: #fff; border-radius: 8px; padding: 4px 7px;
  text-shadow: 0 1px 1px rgba(0,0,0,.25); box-shadow: inset 0 0 0 1px rgba(255,255,255,.16);
}
.mv-main { min-width: 0; flex: 1; }
.mv-top { display: flex; align-items: center; gap: 7px; flex-wrap: wrap; }
.mv-name { font-size: 13.5px; font-weight: 750; }
.mv-cat { font-size: 10px; font-weight: 700; color: #fff; border-radius: 5px; padding: 1.5px 7px; }
.mv-lv { font-size: 10.5px; color: var(--ink-3); font-weight: 700; }
.mv-meta { display: flex; gap: 10px; margin-top: 5px; font-size: 11px; color: var(--ink-3); font-weight: 600; }
.mv-meta .pw { font-size: 17px; font-weight: 800; line-height: 1; }
.mv-tags { display: flex; gap: 4px; flex-wrap: wrap; margin-top: 5px; }
.mv-tags span { color: #fff; font-size: 10px; font-weight: 700; border-radius: 99px; padding: 1.5px 8px; opacity: .92; }
.mv-desc { margin-top: 5px; font-size: 12px; color: var(--ink-2); line-height: 1.55; }

@media (max-width: 900px) {
  .panes { grid-template-columns: 1fr; }
  .moves { grid-template-columns: 1fr; }
  .hero { flex-direction: column; text-align: center; }
  .hero-chips, .hero-facts { justify-content: center; }
  .hero-tx h1 { font-size: 26px; }
}
</style>
