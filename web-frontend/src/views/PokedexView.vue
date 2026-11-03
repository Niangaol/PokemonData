<script setup>
import { ref, computed, onMounted, onUnmounted, nextTick } from 'vue'
import { api } from '../api'
import AppIcon from '../components/AppIcon.vue'
import { TYPE_ORDER, typeColor, rgba } from '../theme/types'
import { pokeTint } from '../theme/pokemon'

const emit = defineEmits(['select'])

const items = ref([])
const total = ref(0)
const loading = ref(false)
const failed = ref('')
const search = ref('')
const sortBy = ref('no')
const descending = ref(false)
const pickedTypes = ref([])
const favOnly = ref(false)
const mode = ref('grid')
const searchEl = ref(null)
let timer = null

const SORTS = [
  { key: 'no', label: '图鉴编号' },
  { key: 'name_zh', label: '中文名' },
  { key: 'name_en', label: '英文名' },
  { key: 'stat_total', label: '种族值总和' },
  { key: 'hp', label: 'HP' },
  { key: 'attack', label: '攻击' },
  { key: 'defense', label: '防御' },
  { key: 'sp_attack', label: '特攻' },
  { key: 'sp_defense', label: '特防' },
  { key: 'speed', label: '速度' },
]

const STAT_CELLS = [
  { key: 'hp', short: 'HP', label: 'HP', color: '#c24a3d' },
  { key: 'attack', short: 'AT', label: '攻击', color: '#c97a24' },
  { key: 'defense', short: 'DF', label: '防御', color: '#a88a22' },
  { key: 'spAttack', short: 'SA', label: '特攻', color: '#315fbe' },
  { key: 'spDefense', short: 'SD', label: '特防', color: '#2f7b58' },
  { key: 'speed', short: 'SP', label: '速度', color: '#7a53b8' },
]

async function load() {
  loading.value = true
  failed.value = ''
  try {
    const data = await api.list({
      search: search.value.trim(),
      type: pickedTypes.value.join(','),
      sortBy: sortBy.value,
      descending: descending.value,
      favorites: favOnly.value ? true : '',
    })
    items.value = data.items || []
    total.value = data.total || 0
  } catch (e) {
    failed.value = e.message || '无法连接本机数据服务'
    items.value = []
    total.value = 0
  } finally {
    loading.value = false
  }
}

function onSearchInput() {
  clearTimeout(timer)
  timer = setTimeout(load, 260)
}

function toggleType(t) {
  const i = pickedTypes.value.indexOf(t)
  if (i >= 0) pickedTypes.value.splice(i, 1)
  else pickedTypes.value.push(t)
  load()
}

function setSort(key) { sortBy.value = key; load() }
function toggleOrder() { descending.value = !descending.value; load() }
function toggleFav() { favOnly.value = !favOnly.value; load() }
function clearAll() { search.value = ''; pickedTypes.value = []; favOnly.value = false; load() }

const activeFilters = computed(() => pickedTypes.value.length + (favOnly.value ? 1 : 0) + (search.value.trim() ? 1 : 0))
const sortLabel = computed(() => SORTS.find(s => s.key === sortBy.value)?.label || '图鉴编号')

async function toggleFavorite(p, ev) {
  ev.stopPropagation()
  try {
    const r = await api.toggleFavorite(p.nationalNo)
    p.isFavorite = r.isFavorite
  } catch { /* keep current state on failure */ }
}

function pad(no) { return '#' + String(no).padStart(4, '0') }
function titleEn(s) { return (s || '').replace(/(^|[\s-])\w/g, m => m.toUpperCase()) }
function img(no) { return api.imageUrl(no) }

function cardVars(p) {
  const t = pokeTint(p.nationalNo, 0, p.types)
  return {
    '--pa': t.a,
    '--pb': t.b,
    '--pwash': t.wash,
  }
}
function artGlow(p) {
  const t = pokeTint(p.nationalNo, 0, p.types)
  return { background: 'radial-gradient(circle at 50% 60%, ' + rgba(t.a, .28) + ', transparent 66%)' }
}
function barHeight(v) { return Math.max(9, Math.min(100, (Number(v) || 0) / 160 * 100)) + '%' }
function typeStyle(t) { return { background: typeColor(t) } }
function typeFilterStyle(t) {
  const c = typeColor(t)
  return { '--tc': c, borderColor: pickedTypes.value.includes(t) ? c : rgba(c, .42) }
}

function onKey(e) {
  if (e.key === '/' && !/^(INPUT|TEXTAREA|SELECT)$/.test(document.activeElement?.tagName || '')) {
    e.preventDefault()
    nextTick(() => searchEl.value?.focus())
  }
  if (e.key === 'Escape' && document.activeElement === searchEl.value) {
    search.value = ''
    searchEl.value?.blur()
    load()
  }
}

onMounted(() => { load(); window.addEventListener('keydown', onKey) })
onUnmounted(() => { clearTimeout(timer); window.removeEventListener('keydown', onKey) })
</script>

<template>
  <div class="dex page">
    <header class="page-head">
      <div class="ph-tx">
        <h1 class="page-title">图鉴</h1>
        <p class="page-sub">
          共 <b>{{ total }}</b> 只可查询宝可梦 · 50 级 SP 规则环境
          <span v-if="activeFilters" class="filtered">· 已筛选 {{ activeFilters }} 项</span>
        </p>
      </div>
      <div class="page-actions">
        <button class="btn sm" :class="{ on: favOnly }" @click="toggleFav" :aria-pressed="favOnly">
          <AppIcon :name="favOnly ? 'heart-filled' : 'heart'" :size="14" /> 只看收藏
        </button>
        <div class="seg" role="group" aria-label="视图切换">
          <button :class="{ on: mode === 'grid' }" @click="mode = 'grid'" title="卡片视图" aria-label="卡片视图">
            <AppIcon name="grid" :size="14" />
          </button>
          <button :class="{ on: mode === 'list' }" @click="mode = 'list'" title="列表视图" aria-label="列表视图">
            <AppIcon name="rows" :size="14" />
          </button>
        </div>
      </div>
    </header>

    <section class="command-bar" aria-label="图鉴筛选">
      <div class="search-box">
        <AppIcon name="search" :size="15" />
        <input
          ref="searchEl" v-model="search"
          placeholder="搜索名称或编号…"
          @input="onSearchInput" @keyup.enter="load"
        />
        <button v-if="search" class="search-clear" @click="search = ''; load()" aria-label="清空搜索">
          <AppIcon name="close" :size="12" />
        </button>
        <kbd v-else>/</kbd>
      </div>

      <div class="sort-group">
        <span class="data-label">排序</span>
        <select :value="sortBy" @change="setSort($event.target.value)" aria-label="排序方式">
          <option v-for="s in SORTS" :key="s.key" :value="s.key">{{ s.label }}</option>
        </select>
        <button class="btn sm" @click="toggleOrder" :title="descending ? '当前降序' : '当前升序'">
          <AppIcon name="swap" :size="13" /> {{ descending ? '降序' : '升序' }}
        </button>
      </div>

      <button v-if="activeFilters" class="btn ghost sm clear-btn" @click="clearAll">
        清空筛选
      </button>
    </section>

    <div class="type-band" role="group" aria-label="按属性筛选">
      <button
        class="type-filter all" :class="{ on: !pickedTypes.length }"
        @click="pickedTypes = []; load()"
      >全部</button>
      <button
        v-for="t in TYPE_ORDER" :key="t"
        class="type-filter" :class="{ on: pickedTypes.includes(t) }"
        :style="typeFilterStyle(t)" @click="toggleType(t)"
        :aria-pressed="pickedTypes.includes(t)"
      >{{ t }}</button>
    </div>

    <div class="roster-meta">
      <span class="data-label">{{ loading ? 'SYNCING' : 'ROSTER READY' }}</span>
      <span class="meta-line">
        {{ sortLabel }} · {{ descending ? '降序' : '升序' }}
        <template v-if="pickedTypes.length"> · {{ pickedTypes.join(' / ') }}</template>
      </span>
      <span class="meta-count num">{{ items.length }}<small> / {{ total }}</small></span>
    </div>

    <div v-if="failed" class="empty-state">
      <div class="big">无法读取图鉴数据</div>
      <p class="hint">{{ failed }}。请确认本机 5000 端口服务已启动。</p>
      <button class="btn sm retry" @click="load">重新连接</button>
    </div>

    <div v-else-if="loading && !items.length" class="loading-row">
      <span class="spinner"></span> 正在读取图鉴…
    </div>

    <div v-else-if="!items.length" class="empty-state">
      <div class="big">没有符合条件的宝可梦</div>
      <p class="hint">换个关键词，或清空属性与收藏筛选。</p>
      <button v-if="activeFilters" class="btn sm retry" @click="clearAll">清空筛选</button>
    </div>

    <!-- roster cards -->
    <div v-else-if="mode === 'grid'" class="deck" :class="{ busy: loading }">
      <article
        v-for="p in items" :key="p.nationalNo"
        class="mon-card" :style="cardVars(p)"
        role="button" tabindex="0" :aria-label="p.nameZh + ' 详情'"
        @click="emit('select', p.nationalNo)"
        @keydown.enter.prevent="emit('select', p.nationalNo)"
        @keydown.space.prevent="emit('select', p.nationalNo)"
      >
        <span class="type-stripe" aria-hidden="true"></span>
        <div class="card-top">
          <span class="no num">{{ pad(p.nationalNo) }}</span>
          <button
            class="fav" :class="{ on: p.isFavorite }"
            :aria-label="p.isFavorite ? '取消收藏' : '收藏'"
            @click="toggleFavorite(p, $event)"
          >
            <AppIcon :name="p.isFavorite ? 'heart-filled' : 'heart'" :size="14" />
          </button>
        </div>

        <div class="art">
          <span class="halo" :style="artGlow(p)"></span>
          <img :src="img(p.nationalNo)" :alt="p.nameZh" loading="lazy" />
        </div>

        <div class="card-body">
          <div class="names">
            <h3>{{ p.nameZh }}</h3>
            <span class="en">{{ titleEn(p.nameEn) }}</span>
            <span class="gen-chip">G{{ p.gen }}</span>
          </div>
          <div class="chips">
            <span v-for="t in p.types" :key="t" class="type-tag" :style="typeStyle(t)">{{ t }}</span>
            <span v-if="p.category" class="meta-chip">{{ p.category }}</span>
          </div>
        </div>

        <div class="stat-strip" aria-label="种族值六维">
          <span v-for="c in STAT_CELLS" :key="c.key" class="lane" :title="c.label + ' ' + p[c.key]">
            <span class="lane-track"><i :style="{ height: barHeight(p[c.key]), background: c.color }"></i></span>
            <b>{{ c.short }}</b>
            <em class="num">{{ p[c.key] }}</em>
          </span>
        </div>

        <div class="card-foot">
          <span>BST <b class="num">{{ p.statTotal }}</b></span>
          <span class="foot-meta">{{ p.heightCm ? (p.heightCm / 100).toFixed(1) + 'm' : '—' }} / {{ p.weightKg ? p.weightKg.toFixed(1) + 'kg' : '—' }}</span>
          <span v-if="p.catchRate" class="foot-catch">捕获 {{ p.catchRate }}</span>
        </div>
      </article>
    </div>

    <!-- roster ledger -->
    <div v-else class="ledger" :class="{ busy: loading }">
      <div class="ledger-head" aria-hidden="true">
        <span>#</span>
        <span></span>
        <span>宝可梦</span>
        <span>属性</span>
        <span>六维</span>
        <span class="ta-r">BST</span>
        <span></span>
      </div>
      <div
        v-for="p in items" :key="p.nationalNo"
        class="ledger-row" :style="cardVars(p)"
        role="button" tabindex="0" :aria-label="p.nameZh + ' 详情'"
        @click="emit('select', p.nationalNo)"
        @keydown.enter.prevent="emit('select', p.nationalNo)"
        @keydown.space.prevent="emit('select', p.nationalNo)"
      >
        <span class="l-no num">{{ pad(p.nationalNo) }}</span>
        <span class="l-art"><img :src="img(p.nationalNo)" :alt="p.nameZh" loading="lazy" /></span>
        <span class="l-name">
          <b>{{ p.nameZh }} <i class="gen-inline">G{{ p.gen }}</i></b>
          <small>{{ titleEn(p.nameEn) }}</small>
          <small class="l-cat">{{ p.category }} · {{ p.heightCm ? (p.heightCm / 100).toFixed(1) + 'm' : '—' }} / {{ p.weightKg ? p.weightKg.toFixed(1) + 'kg' : '—' }}</small>
        </span>
        <span class="l-types">
          <span v-for="t in p.types" :key="t" class="type-tag" :style="typeStyle(t)">{{ t }}</span>
        </span>
        <span class="stat-strip compact">
          <span v-for="c in STAT_CELLS" :key="c.key" class="lane" :title="c.label + ' ' + p[c.key]">
            <span class="lane-track"><i :style="{ height: barHeight(p[c.key]), background: c.color }"></i></span>
            <b>{{ c.short }}</b>
          </span>
        </span>
        <span class="l-total num">{{ p.statTotal }}</span>
        <button
          class="fav" :class="{ on: p.isFavorite }"
          :aria-label="p.isFavorite ? '取消收藏' : '收藏'"
          @click="toggleFavorite(p, $event)"
        >
          <AppIcon :name="p.isFavorite ? 'heart-filled' : 'heart'" :size="14" />
        </button>
      </div>
    </div>
  </div>
</template>

<style scoped>
.filtered { color: var(--signal); font-weight: 700; }

/* ---------- command bar ---------- */
.command-bar {
  display: flex;
  align-items: center;
  gap: 12px;
  flex-wrap: wrap;
  padding: 10px;
  margin-bottom: 10px;
  background: var(--surface);
  border: 1px solid var(--line);
}
.command-bar .search-box { flex: 1; min-width: 230px; }
.search-clear {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 22px;
  height: 22px;
  padding: 0;
  border: 0;
  background: transparent;
  color: var(--ink-4);
  cursor: pointer;
}
.search-clear:hover { color: var(--ink); }

.sort-group { display: flex; align-items: center; gap: 8px; }
.sort-group .data-label { white-space: nowrap; }
.sort-group select { height: 38px; min-width: 126px; }
.clear-btn { color: var(--signal); }

/* ---------- type band ---------- */
.type-band {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
  margin-bottom: 18px;
}
.type-filter {
  position: relative;
  height: 29px;
  padding: 0 10px;
  border: 1px solid var(--line);
  border-bottom: 3px solid var(--tc, var(--line));
  border-radius: var(--r-xs);
  background: var(--surface);
  color: var(--ink-2);
  font-size: 11.5px;
  font-weight: 750;
  cursor: pointer;
  transition: background .14s, color .14s, border-color .14s;
}
.type-filter:hover { background: var(--surface-2); color: var(--ink); }
.type-filter.on {
  background: var(--tc, var(--pitch));
  border-color: var(--tc, var(--pitch));
  color: #fff;
  text-shadow: 0 1px 1px rgba(0, 0, 0, .18);
}
.type-filter.all { --tc: var(--ink-3); }
.type-filter.all.on { background: var(--ink); border-color: var(--ink); }

.roster-meta {
  display: flex;
  align-items: baseline;
  gap: 12px;
  padding-bottom: 9px;
  border-bottom: 1px solid var(--line);
  margin-bottom: 12px;
}
.roster-meta .meta-line { font-size: 11.5px; color: var(--ink-3); }
.meta-count {
  margin-left: auto;
  font-size: 15px;
  font-weight: 700;
  color: var(--ink);
}
.meta-count small { font-size: 11px; color: var(--ink-3); font-weight: 600; }

/* ---------- cards ---------- */
.deck {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(216px, 1fr));
  gap: 12px;
  transition: opacity .16s;
}
.deck.busy, .ledger.busy { opacity: .45; pointer-events: none; }

.mon-card {
  position: relative;
  display: flex;
  flex-direction: column;
  min-width: 0;
  padding: 11px 13px 0;
  overflow: hidden;
  background: var(--surface);
  border: 1px solid var(--line);
  border-radius: var(--r-xs);
  cursor: pointer;
  transition: border-color .16s, background .16s, box-shadow .16s;
}
.mon-card:hover,
.mon-card:focus-visible {
  border-color: var(--pa);
  background: var(--surface);
  box-shadow: var(--shadow-print);
  outline: none;
}
.type-stripe {
  position: absolute;
  inset: 0 0 auto;
  height: 3px;
  background: linear-gradient(90deg, var(--pa), var(--pb));
}

.card-top {
  display: flex;
  align-items: center;
  justify-content: space-between;
  min-height: 22px;
}
.no {
  font-family: var(--font-mono);
  font-size: 10px;
  font-weight: 600;
  letter-spacing: .04em;
  color: var(--ink-3);
}
.fav {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 24px;
  height: 24px;
  padding: 0;
  border: 0;
  background: transparent;
  color: var(--ink-4);
  cursor: pointer;
  opacity: .55;
  transition: opacity .14s, color .14s, transform .14s;
}
.mon-card:hover .fav { opacity: 1; }
.fav:hover { color: var(--signal); transform: scale(1.08); }
.fav.on { opacity: 1; color: var(--signal); }

.art {
  position: relative;
  height: 124px;
  display: flex;
  align-items: center;
  justify-content: center;
  margin: 2px -13px 0;
  background: var(--pwash);
}
.halo { position: absolute; inset: 4% 16% 0; border-radius: 50%; }
.art img {
  position: relative;
  width: 108px;
  height: 108px;
  object-fit: contain;
  filter: drop-shadow(0 7px 10px rgba(17, 26, 21, .16));
  transition: transform .18s cubic-bezier(.2, .8, .3, 1);
}
.mon-card:hover .art img { transform: translateY(-3px) scale(1.035); }

.card-body { padding: 11px 0 0; }
.names { display: flex; align-items: baseline; gap: 7px; min-width: 0; }
.names h3 {
  font-size: 16.5px;
  font-weight: 800;
  letter-spacing: -.03em;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
.names .en {
  font-family: var(--font-mono);
  font-size: 9.5px;
  font-weight: 500;
  letter-spacing: .02em;
  color: var(--ink-4);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
.gen-chip {
  flex: none;
  font-family: var(--font-mono);
  font-size: 8px;
  color: var(--ink-4);
  border: 1px solid var(--line);
  padding: 0 3px;
  line-height: 13px;
}
.meta-chip {
  align-self: center;
  font-size: 9.5px;
  color: var(--ink-3);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
.chips { display: flex; gap: 4px; margin-top: 7px; flex-wrap: wrap; min-height: 18px; }

.stat-strip {
  display: grid;
  grid-template-columns: repeat(6, minmax(0, 1fr));
  gap: 5px;
  margin: 12px 0 0;
  padding-top: 10px;
  border-top: 1px solid var(--line);
}
.lane { display: flex; flex-direction: column; align-items: stretch; gap: 3px; min-width: 0; }
.lane-track {
  display: flex;
  align-items: flex-end;
  height: 23px;
  background: rgba(17, 26, 21, .055);
  overflow: hidden;
}
.lane-track i { display: block; width: 100%; opacity: .9; }
.lane b {
  font-family: var(--font-mono);
  font-size: 8px;
  font-weight: 600;
  text-align: center;
  color: var(--ink-4);
  letter-spacing: .02em;
}
.lane em {
  font-style: normal;
  font-family: var(--font-mono);
  font-size: 9px;
  font-weight: 600;
  text-align: center;
  color: var(--ink-2);
  line-height: 1;
}
.card-foot {
  display: flex;
  align-items: baseline;
  gap: 7px;
  flex-wrap: wrap;
  margin-top: 9px;
  padding: 7px 0 9px;
  border-top: 1px solid var(--line);
}
.card-foot span {
  font-family: var(--font-mono);
  font-size: 9px;
  font-weight: 600;
  letter-spacing: .04em;
  color: var(--ink-4);
}
.card-foot b { font-size: 16px; font-weight: 700; color: var(--ink); line-height: 1; }
.foot-meta { margin-left: auto; color: var(--ink-3) !important; }
.foot-catch { color: var(--ink-4) !important; }

/* ---------- ledger ---------- */
.ledger {
  border: 1px solid var(--line);
  background: var(--surface);
  transition: opacity .16s;
}
.ledger-head {
  display: grid;
  grid-template-columns: 56px 42px minmax(140px, 1.1fr) 134px minmax(190px, 1.6fr) 54px 30px;
  align-items: center;
  gap: 12px;
  padding: 9px 13px;
  background: var(--surface-2);
  border-bottom: 1px solid var(--line);
  font-family: var(--font-mono);
  font-size: 9.5px;
  font-weight: 600;
  color: var(--ink-3);
  letter-spacing: .06em;
}
.ledger-head .ta-r { text-align: right; }
.ledger-row {
  position: relative;
  display: grid;
  grid-template-columns: 56px 42px minmax(140px, 1.1fr) 134px minmax(190px, 1.6fr) 54px 30px;
  align-items: center;
  gap: 12px;
  padding: 6px 13px;
  border-bottom: 1px solid var(--line);
  cursor: pointer;
  transition: background .13s;
}
.ledger-row:last-child { border-bottom: 0; }
.ledger-row::before {
  content: "";
  position: absolute;
  left: 0;
  top: 8px;
  bottom: 8px;
  width: 3px;
  background: var(--pa);
  opacity: 0;
  transition: opacity .13s;
}
.ledger-row:hover,
.ledger-row:focus-visible {
  background: var(--surface-2);
  outline: none;
}
.ledger-row:hover::before,
.ledger-row:focus-visible::before { opacity: 1; }
.l-no {
  font-family: var(--font-mono);
  font-size: 10px;
  color: var(--ink-3);
  text-align: center;
}
.l-art {
  width: 36px;
  height: 36px;
  display: flex;
  align-items: center;
  justify-content: center;
  background: var(--pwash);
}
.l-art img { width: 36px; height: 36px; object-fit: contain; }
.l-name { display: flex; flex-direction: column; min-width: 0; }
.l-name b { font-size: 13.5px; font-weight: 750; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.gen-inline { font-style: normal; font-family: var(--font-mono); font-size: 8.5px; color: var(--ink-4); font-weight: 600; margin-left: 3px; }
.l-name small {
  font-family: var(--font-mono);
  font-size: 9px;
  color: var(--ink-4);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
.l-name small.l-cat { font-family: var(--font-body); font-size: 9.5px; color: var(--ink-3); }
.l-types { display: flex; gap: 4px; flex-wrap: wrap; }
.stat-strip.compact {
  margin: 0;
  padding: 0;
  border-top: 0;
  gap: 4px;
}
.stat-strip.compact .lane-track { height: 17px; }
.stat-strip.compact .lane b { display: none; }
.l-total { text-align: right; font-size: 14px; font-weight: 700; }
.ledger-row .fav { justify-self: end; }

.retry { margin-top: 12px; }

@media (max-width: 1100px) {
  .deck { grid-template-columns: repeat(auto-fill, minmax(188px, 1fr)); }
  .ledger-head, .ledger-row {
    grid-template-columns: 50px 38px minmax(120px, 1fr) 112px 54px 30px;
  }
  .ledger-head > :nth-child(5), .ledger-row > .stat-strip { display: none; }
}

@media (max-width: 760px) {
  .type-band { gap: 3px; }
  .type-filter { height: 27px; padding: 0 8px; font-size: 11px; }
  .deck { grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 8px; }
  .mon-card { padding: 9px 10px 0; }
  .art { height: 104px; margin: 2px -10px 0; }
  .art img { width: 92px; height: 92px; }
  .names h3 { font-size: 15px; }
  .names .en { display: none; }
  .card-foot b { font-size: 15px; }
  .sort-group { flex: 1; }
  .sort-group select { flex: 1; }
  .ledger-head, .ledger-row {
    grid-template-columns: 44px 34px minmax(100px, 1fr) 46px 28px;
    gap: 8px;
    padding-left: 9px;
    padding-right: 9px;
  }
  .ledger-head > :nth-child(4), .ledger-row > .l-types { display: none; }
}
</style>
