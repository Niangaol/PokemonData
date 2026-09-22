<script setup>
import { ref, computed, onMounted, onUnmounted, nextTick } from 'vue'
import { api } from '../api'
import AppIcon from '../components/AppIcon.vue'
import { TYPE_ORDER, typeColor, rgba, lighten } from '../theme/types'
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
  { key: 'hp', label: 'HP', color: '#cf4b4b' },
  { key: 'attack', label: '攻击', color: '#dd8a2b' },
  { key: 'defense', label: '防御', color: '#c9a52f' },
  { key: 'spAttack', label: '特攻', color: '#3d86c9' },
  { key: 'spDefense', label: '特防', color: '#3f9a63' },
  { key: 'speed', label: '速度', color: '#8f63c9' },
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
    failed.value = '无法连接本机数据服务（localhost:5000）'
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

async function toggleFavorite(p, ev) {
  ev.stopPropagation()
  const r = await api.toggleFavorite(p.nationalNo)
  p.isFavorite = r.isFavorite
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
    '--pwash-hover': t.washHover,
    '--pglow': rgba(t.a, .28),
  }
}
function artGlow(p) {
  const t = pokeTint(p.nationalNo, 0, p.types)
  return { background: 'radial-gradient(circle at 50% 62%, ' + rgba(t.a, .45) + ', transparent 64%)' }
}
function barWidth(v) { return Math.max(6, Math.min(100, (Number(v) || 0) / 155 * 100)) + '%' }
function typeStyle(t) { return { background: typeColor(t) } }
function typeGhost(t) {
  const c = typeColor(t)
  if (pickedTypes.value.includes(t)) return { background: c, borderColor: c, color: '#fff' }
  return { borderColor: rgba(c, .38), color: '#3d362e', background: lighten(c, .93) }
}

const searchEl = ref(null)

function onKey(e) {
  if (e.key === '/' && document.activeElement?.tagName !== 'INPUT') {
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
  <div class="dex">
    <header class="page-hd">
      <div class="ph-tx">
        <div class="kicker">CHAMPIONS DEX</div>
        <h1>图鉴</h1>
        <p class="sub">
          共 <b class="num">{{ total }}</b> 只冠军可用宝可梦
          <span v-if="activeFilters" class="filtered">· 已筛选 {{ activeFilters }} 项</span>
        </p>
      </div>
      <div class="ph-act">
        <button class="btn sm" :class="{ on: favOnly }" @click="toggleFav" title="只看收藏">
          <AppIcon name="heart" :size="14" /> 收藏
        </button>
        <div class="seg">
          <button :class="{ on: mode === 'grid' }" @click="mode = 'grid'" title="卡片视图"><AppIcon name="grid" :size="14" /></button>
          <button :class="{ on: mode === 'list' }" @click="mode = 'list'" title="列表视图"><AppIcon name="rows" :size="14" /></button>
        </div>
      </div>
    </header>

    <div class="controls">
      <div class="search">
        <AppIcon name="search" :size="16" class="s-ic" />
        <input ref="searchEl" v-model="search" placeholder="搜索名称或编号…" @input="onSearchInput" @keyup.enter="load" />
        <button v-if="search" class="clr" @click="search = ''; load()"><AppIcon name="close" :size="13" /></button>
        <kbd v-else>/</kbd>
      </div>
      <div class="sorts">
        <select :value="sortBy" @change="setSort($event.target.value)">
          <option v-for="s in SORTS" :key="s.key" :value="s.key">{{ s.label }}</option>
        </select>
        <button class="btn sm" @click="toggleOrder" :title="descending ? '降序' : '升序'">
          <AppIcon name="swap" :size="13" /> {{ descending ? '降序' : '升序' }}
        </button>
      </div>
    </div>

    <div class="typebar">
      <button
        v-for="t in TYPE_ORDER" :key="t"
        class="tbody-chip" :class="{ on: pickedTypes.includes(t) }"
        :style="typeGhost(t)" @click="toggleType(t)"
      >{{ t }}</button>
      <button v-if="activeFilters" class="clr-all" @click="clearAll">清空筛选</button>
    </div>

    <div v-if="failed" class="empty-state">
      <div class="big">{{ failed }}</div>
      <div>请先运行 start-services.bat 启动后端（端口 5000）</div>
    </div>

    <div v-else-if="loading && !items.length" class="loading-row"><span class="spinner"></span> 正在读取图鉴…</div>

    <div v-else-if="!items.length" class="empty-state">
      <div class="big">没有符合条件的宝可梦</div>
      <div>换个关键词或清空筛选试试</div>
    </div>

    <!-- 卡片视图 -->
    <div v-else-if="mode === 'grid'" class="grid" :class="{ busy: loading }">
      <article
        v-for="p in items" :key="p.nationalNo"
        class="card" :style="cardVars(p)" @click="emit('select', p.nationalNo)"
      >
        <span class="accent"></span>
        <div class="card-top">
          <span class="no num">{{ pad(p.nationalNo) }}</span>
          <button class="heart" :class="{ on: p.isFavorite }" @click="toggleFavorite(p, $event)" title="收藏">
            <AppIcon :name="p.isFavorite ? 'heart-filled' : 'heart'" :size="15" />
          </button>
        </div>
        <div class="art">
          <span class="halo" :style="artGlow(p)"></span>
          <img :src="img(p.nationalNo)" :alt="p.nameZh" loading="lazy" />
        </div>
        <div class="meta">
          <div class="names">
            <h3>{{ p.nameZh }}</h3>
            <span class="en">{{ titleEn(p.nameEn) }}</span>
          </div>
          <div class="chips">
            <span v-for="t in p.types" :key="t" class="tchip" :style="typeStyle(t)">{{ t }}</span>
          </div>
        </div>
        <div class="bars">
          <span v-for="c in STAT_CELLS" :key="c.key" class="bar" :title="c.label + ' ' + p[c.key]">
            <i :style="{ width: barWidth(p[c.key]), background: c.color }"></i>
          </span>
        </div>
        <div class="card-foot">
          <span class="ft-l">种族值</span>
          <b class="num">{{ p.statTotal }}</b>
        </div>
      </article>
    </div>

    <!-- 列表视图 -->
    <div v-else class="list" :class="{ busy: loading }">
      <div v-for="p in items" :key="p.nationalNo" class="row" :style="cardVars(p)" @click="emit('select', p.nationalNo)">
        <span class="r-no num">{{ pad(p.nationalNo) }}</span>
        <span class="r-art"><img :src="img(p.nationalNo)" :alt="p.nameZh" loading="lazy" /></span>
        <span class="r-name">
          {{ p.nameZh }}
          <small>{{ titleEn(p.nameEn) }}</small>
        </span>
        <span class="r-types">
          <span v-for="t in p.types" :key="t" class="tchip" :style="typeStyle(t)">{{ t }}</span>
        </span>
        <span class="r-bars">
          <span v-for="c in STAT_CELLS" :key="c.key" class="bar" :title="c.label + ' ' + p[c.key]">
            <i :style="{ width: barWidth(p[c.key]), background: c.color }"></i>
          </span>
        </span>
        <span class="r-total num">{{ p.statTotal }}</span>
        <button class="heart sm" :class="{ on: p.isFavorite }" @click="toggleFavorite(p, $event)">
          <AppIcon :name="p.isFavorite ? 'heart-filled' : 'heart'" :size="14" />
        </button>
      </div>
    </div>
  </div>
</template>

<style scoped>
.dex { padding: 0 26px 40px; max-width: 1560px; margin: 0 auto; }

/* ---------- 页头 ---------- */
.page-hd {
  display: flex; align-items: flex-end; gap: 16px; flex-wrap: wrap;
  padding: 24px 0 16px;
}
.kicker {
  font-family: var(--font-disp); font-size: 10.5px; font-weight: 700;
  letter-spacing: .3em; color: var(--brand); margin-bottom: 3px;
}
.page-hd h1 { font-size: 26px; letter-spacing: -.02em; }
.sub { margin: 3px 0 0; font-size: 12.5px; color: var(--ink-3); }
.sub b { color: var(--ink); font-size: 14px; }
.filtered { color: var(--brand); }
.ph-act { margin-left: auto; display: flex; align-items: center; gap: 8px; }
.btn.on { background: var(--brand-soft); border-color: var(--brand); color: var(--brand-ink); }
.seg { display: flex; padding: 2px; gap: 2px; background: var(--paper-2); border-radius: 9px; border: 1px solid var(--line); }
.seg button {
  display: flex; align-items: center; justify-content: center;
  width: 30px; height: 26px; border: 0; border-radius: 7px; cursor: pointer;
  background: transparent; color: var(--ink-3);
}
.seg button.on { background: var(--card); color: var(--ink); box-shadow: var(--sh-1); }

/* ---------- 控件 ---------- */
.controls { display: flex; gap: 10px; flex-wrap: wrap; align-items: center; margin-bottom: 11px; }
.search {
  flex: 1; min-width: 240px; display: flex; align-items: center; gap: 9px;
  background: var(--card); border: 1px solid var(--line-2); border-radius: 11px;
  padding: 0 11px; height: 40px; box-shadow: var(--sh-1);
  transition: border-color .15s, box-shadow .15s;
}
.search:focus-within { border-color: var(--brand); box-shadow: 0 0 0 3px rgba(200,69,47,.13); }
.s-ic { color: var(--ink-3); }
.search input {
  flex: 1; border: 0; background: transparent; padding: 0; font-size: 14px;
  outline: none; box-shadow: none;
}
.search input:focus { box-shadow: none; }
.search kbd {
  font-family: var(--font-mono); font-size: 10.5px; color: var(--ink-4);
  border: 1px solid var(--line-2); border-bottom-width: 2px; border-radius: 5px;
  padding: 1px 6px; background: var(--card-2);
}
.clr { border: 0; background: transparent; color: var(--ink-4); cursor: pointer; display: flex; }
.clr:hover { color: var(--ink); }
.sorts { display: flex; gap: 8px; align-items: center; }
.sorts select { height: 40px; border-radius: 11px; }

/* ---------- 属性筛选条 ---------- */
.typebar { display: flex; flex-wrap: wrap; gap: 6px; margin-bottom: 18px; }
.tbody-chip {
  height: 27px; padding: 0 12px; border-radius: 99px; cursor: pointer;
  border: 1px solid var(--line-2); background: var(--card);
  font-size: 12px; font-weight: 700; letter-spacing: .03em;
  transition: transform .12s, box-shadow .15s, background .15s;
}
.tbody-chip:hover { transform: translateY(-1px); box-shadow: var(--sh-1); }
.tbody-chip.on { box-shadow: var(--sh-2); text-shadow: 0 1px 1px rgba(0,0,0,.2); }
.clr-all {
  height: 27px; padding: 0 12px; border-radius: 99px; cursor: pointer;
  border: 1px dashed var(--line-2); background: transparent;
  color: var(--ink-3); font-size: 12px;
}
.clr-all:hover { color: var(--brand); border-color: var(--brand); }

.loading-row {
  display: flex; align-items: center; justify-content: center; gap: 9px;
  padding: 60px; color: var(--ink-3); font-size: 13.5px;
}

/* ---------- 卡片网格 ---------- */
.grid {
  display: grid; grid-template-columns: repeat(auto-fill, minmax(196px, 1fr)); gap: 14px;
  transition: opacity .18s;
}
.grid.busy, .list.busy { opacity: .5; }

.card {
  position: relative; overflow: hidden; cursor: pointer;
  border: 1px solid var(--line); border-radius: 16px;
  background: var(--pwash);
  box-shadow: var(--sh-1);
  transition: transform .18s cubic-bezier(.2,.8,.3,1), box-shadow .2s, border-color .2s;
}
.card:hover {
  transform: translateY(-4px);
  border-color: var(--pa);
  box-shadow: 0 3px 8px -2px var(--pglow), 0 18px 34px -20px var(--pglow), var(--sh-1);
  background: var(--pwash-hover);
}
.accent {
  position: absolute; left: 0; right: 0; top: 0; height: 4px;
  background: linear-gradient(90deg, var(--pa), var(--pb));
}
.card-top {
  display: flex; align-items: center; justify-content: space-between;
  padding: 11px 12px 0;
}
.no {
  font-size: 11.5px; font-weight: 700; letter-spacing: .06em;
  color: var(--ink-3); opacity: .9;
}
.heart {
  border: 0; background: transparent; cursor: pointer; display: flex;
  color: var(--ink-4); opacity: 0; transform: scale(.9);
  transition: opacity .15s, transform .15s, color .15s;
}
.card:hover .heart, .heart.on { opacity: 1; transform: none; }
.heart.on { color: var(--brand); }
.heart:hover { color: var(--brand); transform: scale(1.12); }

.art { position: relative; height: 124px; display: flex; align-items: center; justify-content: center; }
.halo { position: absolute; inset: 5% 8% 0; border-radius: 50%; }
.art img {
  position: relative; width: 112px; height: 112px; object-fit: contain;
  transition: transform .22s cubic-bezier(.2,.8,.3,1);
  filter: drop-shadow(0 6px 10px rgba(60,45,30,.18));
}
.card:hover .art img { transform: scale(1.07) translateY(-2px); }

.meta { padding: 0 13px; }
.names { display: flex; align-items: baseline; gap: 7px; }
.names h3 { font-size: 16px; letter-spacing: .01em; }
.names .en {
  font-family: var(--font-disp); font-size: 10.5px; color: var(--ink-3);
  letter-spacing: .04em; white-space: nowrap; overflow: hidden; text-overflow: ellipsis;
}
.chips { display: flex; gap: 4px; margin-top: 6px; }

.bars { display: flex; gap: 3px; padding: 11px 13px 0; }
.bar { flex: 1; height: 4px; border-radius: 99px; background: rgba(24,20,15,.075); overflow: hidden; }
.bar i { display: block; height: 100%; border-radius: 99px; opacity: .92; }

.card-foot {
  display: flex; align-items: baseline; justify-content: space-between;
  padding: 8px 13px 11px;
}
.ft-l { font-size: 10.5px; color: var(--ink-3); letter-spacing: .06em; }
.card-foot b { font-size: 15px; color: var(--ink); }

/* ---------- 列表视图 ---------- */
.list { display: flex; flex-direction: column; gap: 5px; }
.row {
  display: grid; align-items: center; gap: 12px;
  grid-template-columns: 58px 46px minmax(120px, 1.1fr) 130px minmax(140px, 1.6fr) 52px 26px;
  padding: 7px 14px 7px 4px;
  border: 1px solid var(--line); border-radius: 12px;
  background: var(--pwash); cursor: pointer;
  transition: transform .14s, box-shadow .18s, border-color .18s;
}
.row:hover { transform: translateX(3px); border-color: var(--pa); box-shadow: 0 8px 20px -14px var(--pglow); }
.r-no { text-align: center; font-size: 11.5px; font-weight: 700; color: var(--ink-3); }
.r-art { display: flex; align-items: center; justify-content: center; }
.r-art img { width: 40px; height: 40px; object-fit: contain; }
.r-name { font-size: 14px; font-weight: 700; display: flex; flex-direction: column; }
.r-name small { font-family: var(--font-disp); font-size: 10px; color: var(--ink-3); font-weight: 600; letter-spacing: .04em; }
.r-types { display: flex; gap: 4px; }
.r-bars { display: flex; gap: 3px; }
.r-bars .bar { height: 5px; }
.r-total { text-align: right; font-weight: 700; font-size: 14.5px; }
.row .heart { opacity: 0; }
.row:hover .heart { opacity: 1; }

@media (max-width: 1100px) {
  .grid { grid-template-columns: repeat(auto-fill, minmax(168px, 1fr)); }
  .row { grid-template-columns: 52px 42px 1fr 120px 52px; }
  .r-bars { display: none; }
}
@media (max-width: 760px) {
  .dex { padding: 0 14px 32px; }
  .row { grid-template-columns: 46px 38px 1fr 46px; }
  .r-types { display: none; }
}
</style>
