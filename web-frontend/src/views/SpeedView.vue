<script setup>
import { ref, computed, onMounted } from 'vue'
import AppIcon from '../components/AppIcon.vue'
import { api } from '../api'
import { typeColor } from '../theme/types'

const emit = defineEmits(['select'])

const items = ref([])
const updatedAt = ref('')
const season = ref('')
const status = ref('')
const loading = ref(false)
const query = ref('')
const typeFilter = ref('')
const showMega = ref(true)
const sortKey = ref('plusNature')

async function load() {
  loading.value = true
  status.value = ''
  try {
    const r = await api.clabSpeed()
    items.value = (r && r.items) || []
    updatedAt.value = r?.updatedAt || ''
    season.value = r?.season || ''
    if (!items.value.length) status.value = '速度线数据未生成，请先更新冠军环境数据。'
  } catch (e) {
    status.value = '加载失败：' + (e.message || '数据服务不可用')
  } finally {
    loading.value = false
  }
}
onMounted(load)

const typesOf = s => Array.isArray(s) ? s : String(s || '').split(',').filter(Boolean)
const imgSrc = x => {
  if (x.image && /^https?:/i.test(x.image)) return x.image
  if (x.no) return api.imageUrl(x.no)
  return api.asset(x.image || '')
}
function initialOf(x) {
  const base = (x.nameZh || x.nameEn || '?').replace(/^Mega\s+/i, '').replace(/\s+Z$/i, '').trim()
  if (/[\u4e00-\u9fff]/.test(base)) return base.slice(0, 1)
  return base.split(/[\s-]+/).filter(Boolean).slice(0, 2).map(w => w.slice(0, 2)).join('').slice(0, 2).toUpperCase()
}
const SORTS = [
  ['plusNature', '+性格满SP', '+性格'],
  ['neutral', '满SP', '满SP'],
  ['uninvested', '无SP', '无SP'],
  ['minusNature', '-性格', '-性格'],
  ['scarf', '围巾(满SP)', '围巾'],
]
const TYPE_FILTERS = ['火', '水', '电', '草', '冰', '格斗', '地面', '飞行', '超能力', '龙', '恶', '钢', '妖精', '一般', '毒', '虫', '岩石', '幽灵']

const shown = computed(() => {
  let list = items.value.filter(x => showMega.value || !x.isMega)
  if (typeFilter.value) list = list.filter(x => typesOf(x.types).includes(typeFilter.value))
  const q = query.value.trim()
  if (q) list = list.filter(x => (x.nameZh || '').includes(q) || (x.nameEn || '').toLowerCase().includes(q.toLowerCase()))
  const k = sortKey.value
  return [...list].sort((a, b) => (Number(b[k]) || 0) - (Number(a[k]) || 0))
})

const leaders = computed(() => shown.value.slice(0, 3))
const activeLabel = computed(() => SORTS.find(s => s[0] === sortKey.value)?.[1] || '')
const maxSpeed = computed(() => Math.max(1, ...shown.value.map(x => Number(x[sortKey.value]) || 0)))
const speedWidth = x => Math.max(4, Math.min(100, (Number(x[sortKey.value]) || 0) / maxSpeed.value * 100)) + '%'

function valueOf(x, key) {
  if (key === 'scarf') return x.scarf === 'N/A' ? 'N/A' : (x.scarfPlus ?? '-')
  return x[key] ?? '-'
}
</script>

<template>
  <div class="speed page">
    <header class="page-head">
      <div class="ph-tx">
        <h1 class="page-title">速度线</h1>
        <p class="page-sub">
          championslab 官方双打速度线 · 50 级 · IV31 · SP 模型
          <span v-if="season"> · {{ season }}</span>
          <span v-if="updatedAt"> · 更新于 {{ updatedAt }}</span>
        </p>
      </div>
      <div class="page-actions">
        <span v-if="items.length" class="count"><b class="num">{{ shown.length }}</b> 只在榜</span>
        <button class="btn sm" :class="{ on: !showMega }" @click="showMega = !showMega" :aria-pressed="!showMega">
          {{ showMega ? '隐藏 Mega' : '显示 Mega' }}
        </button>
      </div>
    </header>

    <section class="speed-controls">
      <div class="search-box">
        <AppIcon name="search" :size="14" />
        <input v-model="query" placeholder="搜索名字…" aria-label="搜索宝可梦" />
      </div>
      <div class="sort-seg">
        <span class="data-label">排序</span>
        <div class="seg">
          <button v-for="[k, , short] in SORTS" :key="k" :class="{ on: sortKey === k }" @click="sortKey = k">{{ short }}</button>
        </div>
      </div>
    </section>

    <div class="type-filters" role="group" aria-label="按属性筛选">
      <button class="type-filter" :class="{ on: !typeFilter }" @click="typeFilter = ''">全部</button>
      <button
        v-for="t in TYPE_FILTERS" :key="t"
        class="type-filter" :class="{ on: typeFilter === t }"
        :style="{ '--tc': typeColor(t) }"
        @click="typeFilter = typeFilter === t ? '' : t"
      >{{ t }}</button>
    </div>

    <div v-if="loading" class="loading-row"><span class="spinner"></span> 正在读取速度线…</div>
    <div v-else-if="status" class="empty-state">
      <div class="big">{{ status }}</div>
      <button class="btn sm retry" @click="load">重新加载</button>
    </div>

    <template v-else>
      <section class="leaders" aria-label="速度领先者">
        <article
          v-for="(x, i) in leaders" :key="'lead-' + x.nameEn + i"
          class="leader-card" :class="'lead-' + i"
          @click="x.no && emit('select', x.no)"
        >
          <div class="lead-top">
            <span class="lead-rank num">{{ String(i + 1).padStart(2, '0') }}</span>
            <span class="lead-tier">
              {{ x.tier || '—' }} 级
              <template v-if="x.baseSp != null"> · 基础 <b class="num">{{ x.baseSp }}</b></template>
            </span>
          </div>
          <div class="lead-body">
            <span class="lead-art">
              <img v-if="x.image" :src="imgSrc(x)" :alt="x.nameZh" loading="lazy" @error="e => e.target.style.visibility = 'hidden'" />
              <span v-else class="lead-mono" :style="{ '--tone': typeColor(typesOf(x.types)[0]) }">{{ initialOf(x) }}</span>
            </span>
            <div class="lead-meta">
              <b>{{ x.nameZh || x.nameEn }}</b>
              <small class="lead-en">{{ x.nameEn }}</small>
              <span class="lead-types">
                <span v-for="t in typesOf(x.types)" :key="t" class="type-tag" :style="{ background: typeColor(t) }">{{ t }}</span>
              </span>
            </div>
          </div>
          <div class="lead-speed">
            <span class="data-label">{{ activeLabel }}</span>
            <b class="num">{{ valueOf(x, sortKey) }}</b>
          </div>
          <div class="lead-bar"><i :style="{ width: speedWidth(x) }"></i></div>
        </article>
      </section>

      <section class="speed-table panel">
        <div class="st-head">
          <span class="st-rank">#</span>
          <span class="st-mon">宝可梦</span>
          <span class="st-tier">分级</span>
          <span class="st-col">基础</span>
          <button
            v-for="[key, label] in SORTS" :key="'h-' + key"
            class="st-col st-btn" :class="{ on: sortKey === key }"
            @click="sortKey = key"
          >{{ label }}</button>
        </div>

        <div
          v-for="(x, i) in shown" :key="x.nameEn + i"
          class="st-row" :class="{ dim: !x.plusNature }"
          role="button" tabindex="0"
          @click="x.no && emit('select', x.no)"
          @keydown.enter.prevent="x.no && emit('select', x.no)"
        >
          <span class="st-rank num">{{ String(i + 1).padStart(2, '0') }}</span>
          <span class="st-mon">
            <span class="st-art">
              <img v-if="x.image" :src="imgSrc(x)" :alt="x.nameZh" loading="lazy" @error="e => e.target.style.visibility = 'hidden'" />
              <span v-else class="st-mono" :style="{ '--tone': typeColor(typesOf(x.types)[0]) }">{{ initialOf(x) }}</span>
            </span>
            <span class="st-name">
              <span class="nm">
                {{ x.nameZh || x.nameEn }}<AppIcon v-if="x.isMega" name="spark" :size="10" class="mega" />
                <small class="st-en">{{ x.nameEn }}</small>
              </span>
              <span class="st-types">
                <span v-for="t in typesOf(x.types)" :key="t" class="type-tag" :style="{ background: typeColor(t) }">{{ t }}</span>
              </span>
            </span>
          </span>
          <span class="st-tier"><b class="tier-badge">{{ x.tier || '-' }}</b></span>
          <span class="st-col num">{{ x.baseSp ?? '—' }}</span>
          <span
            v-for="[key] in SORTS" :key="'v-' + key"
            class="st-col num" :class="{ on: sortKey === key, muted: key !== sortKey }"
          >{{ valueOf(x, key) }}</span>
        </div>
      </section>
    </template>
  </div>
</template>

<style scoped>
.count { font-size: 11.5px; color: var(--ink-3); }
.count b { color: var(--ink); font-size: 14px; }

.speed-controls {
  display: flex;
  align-items: center;
  gap: 12px;
  flex-wrap: wrap;
  margin-bottom: 10px;
}
.speed-controls .search-box { width: 230px; }
.sort-seg { display: flex; align-items: center; gap: 8px; margin-left: auto; }
.sort-seg .data-label { white-space: nowrap; }

.type-filters { display: flex; flex-wrap: wrap; gap: 4px; margin-bottom: 16px; }
.type-filter {
  height: 27px;
  padding: 0 9px;
  border: 1px solid var(--line);
  border-bottom: 3px solid var(--tc, var(--ink-3));
  border-radius: var(--r-xs);
  background: var(--surface);
  color: var(--ink-2);
  font-size: 11px;
  font-weight: 700;
  cursor: pointer;
}
.type-filter:hover { background: var(--surface-2); }
.type-filter.on { background: var(--tc, var(--ink)); border-color: var(--tc, var(--ink)); color: #fff; }

/* leaders */
.leaders {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 10px;
  margin-bottom: 12px;
}
.leader-card {
  position: relative;
  padding: 12px 14px 0;
  overflow: hidden;
  background: var(--surface);
  border: 1px solid var(--line);
  cursor: pointer;
  transition: border-color .16s, box-shadow .16s;
}
.leader-card:hover { border-color: var(--line-strong); box-shadow: var(--shadow-print); }
.leader-card.lead-0 {
  background:
    radial-gradient(90% 120% at 100% 0%, rgba(168, 129, 30, .22), transparent 65%),
    var(--dark);
  border-color: var(--dark-line);
  color: var(--dark-ink);
  clip-path: polygon(0 0, calc(100% - 16px) 0, 100% 16px, 100% 100%, 0 100%);
}
.lead-top { display: flex; align-items: center; justify-content: space-between; }
.lead-rank { font-family: var(--font-disp); font-size: 24px; font-weight: 700; line-height: 1; color: var(--ink-4); }
.lead-0 .lead-rank { color: #d9b44a; }
.lead-tier { font-family: var(--font-mono); font-size: 9px; color: var(--ink-3); }
.lead-tier b { color: var(--ink-2); font-size: 10.5px; }
.lead-0 .lead-tier { color: var(--dark-muted); }
.lead-0 .lead-tier b { color: #f1d070; }
.lead-body { display: flex; align-items: center; gap: 10px; margin: 7px 0 6px; }
.lead-art { width: 56px; height: 56px; flex: none; display: flex; align-items: center; justify-content: center; background: var(--surface-2); }
.lead-0 .lead-art { background: rgba(255, 255, 255, .06); }
.lead-art img { width: 54px; height: 54px; object-fit: contain; }
.lead-mono {
  width: 54px;
  height: 54px;
  display: flex;
  align-items: center;
  justify-content: center;
  font-family: var(--font-disp);
  font-size: 18px;
  font-weight: 700;
  letter-spacing: -.02em;
  color: color-mix(in srgb, var(--tone) 82%, var(--ink));
  background: color-mix(in srgb, var(--tone) 13%, var(--surface));
  border: 1px solid color-mix(in srgb, var(--tone) 36%, var(--line));
}
.lead-meta { min-width: 0; }
.lead-meta b { font-size: 14px; font-weight: 800; }
.lead-en {
  display: block;
  margin-top: 1px;
  font-family: var(--font-mono);
  font-size: 8.5px;
  color: var(--ink-4);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
.lead-0 .lead-en { color: var(--dark-muted); }
.lead-types { display: flex; gap: 3px; margin-top: 4px; flex-wrap: wrap; }
.lead-speed { display: flex; align-items: baseline; justify-content: space-between; }
.lead-speed b { font-family: var(--font-disp); font-size: 30px; font-weight: 700; line-height: 1; }
.lead-0 .lead-speed b { color: #f1d070; }
.lead-0 .lead-speed .data-label { color: var(--dark-muted); }
.lead-bar { height: 3px; margin: 8px -14px 0; background: rgba(17, 26, 21, .08); }
.lead-0 .lead-bar { background: rgba(255, 255, 255, .1); }
.lead-bar i { display: block; height: 100%; background: var(--pitch); }
.lead-0 .lead-bar i { background: #d9b44a; }

/* table */
.speed-table { overflow: hidden; }
.st-head, .st-row {
  display: grid;
  grid-template-columns: 44px minmax(190px, 1.5fr) 46px 46px repeat(5, minmax(56px, .5fr));
  gap: 9px;
  align-items: center;
  padding: 8px 14px;
}
.st-head {
  background: var(--surface-2);
  border-bottom: 1px solid var(--line);
  font-family: var(--font-mono);
  font-size: 8.5px;
  font-weight: 600;
  color: var(--ink-3);
  letter-spacing: .03em;
}
.st-row {
  border-bottom: 1px solid var(--line);
  cursor: pointer;
  transition: background .12s;
}
.st-row:last-child { border-bottom: 0; }
.st-row:hover { background: var(--surface-2); }
.st-row.dim { opacity: .55; }
.st-rank { font-family: var(--font-mono); font-size: 9.5px; color: var(--ink-4); text-align: center; }
.st-mon { display: flex; align-items: center; gap: 9px; min-width: 0; }
.st-art { width: 36px; height: 36px; flex: none; display: flex; align-items: center; justify-content: center; background: var(--surface-2); }
.st-art img { width: 34px; height: 34px; object-fit: contain; }
.st-mono {
  width: 34px;
  height: 34px;
  display: flex;
  align-items: center;
  justify-content: center;
  font-family: var(--font-disp);
  font-size: 11px;
  font-weight: 700;
  color: color-mix(in srgb, var(--tone) 82%, var(--ink));
  background: color-mix(in srgb, var(--tone) 13%, var(--surface));
  border: 1px solid color-mix(in srgb, var(--tone) 34%, var(--line));
}
.st-name { display: flex; flex-direction: column; gap: 3px; min-width: 0; }
.nm { display: inline-flex; align-items: center; gap: 4px; font-size: 12.5px; font-weight: 700; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.nm .mega { color: var(--gold); flex: none; }
.st-en {
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  font-family: var(--font-mono);
  font-size: 8.5px;
  font-weight: 500;
  color: var(--ink-4);
}
.st-types { display: flex; gap: 3px; flex-wrap: wrap; }
.st-tier { text-align: center; }
.tier-badge {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-width: 21px;
  height: 19px;
  padding: 0 4px;
  border: 1px solid var(--line);
  background: var(--surface);
  font-family: var(--font-disp);
  font-size: 10px;
  font-weight: 700;
  color: var(--ink-2);
}
.st-col { text-align: center; font-family: var(--font-mono); font-size: 10.5px; color: var(--ink-2); }
.st-col.muted { color: var(--ink-3); }
.st-col.on { color: var(--signal); font-weight: 700; }
.st-btn { border: 0; background: transparent; cursor: pointer; font-size: 9px; font-weight: 600; padding: 3px 0; }
.st-btn:hover { color: var(--ink); }
.st-btn.on { color: var(--signal); border-bottom: 1px solid var(--signal); }
.retry { margin-top: 12px; }

@media (max-width: 1080px) {
  .st-head, .st-row { grid-template-columns: 40px minmax(160px, 1.3fr) 44px 44px repeat(4, minmax(50px, .5fr)); }
  .st-head > :nth-child(9), .st-row > :nth-child(9) { display: none; }
}

@media (max-width: 900px) {
  .st-head, .st-row { grid-template-columns: 36px minmax(0, 1.2fr) 42px 42px repeat(3, 50px); }
  .st-head > :nth-child(8), .st-row > :nth-child(8),
  .st-head > :nth-child(9), .st-row > :nth-child(9) { display: none; }
}

@media (max-width: 760px) {
  .leaders { grid-template-columns: 1fr; gap: 7px; }
  .leader-card { display: grid; grid-template-columns: minmax(0, 1fr) 90px; align-items: center; gap: 0 10px; padding-top: 9px; }
  .lead-top { grid-column: 1 / -1; }
  .lead-body { margin: 4px 0 8px; }
  .lead-speed { flex-direction: column; align-items: flex-end; gap: 2px; }
  .lead-bar { grid-column: 1 / -1; margin-top: 0; }
  .sort-seg { margin-left: 0; width: 100%; flex-wrap: wrap; }
  .type-filter { height: 25px; font-size: 10.5px; }
  .speed-controls .search-box { width: 100%; }
  .st-head, .st-row { grid-template-columns: 32px minmax(0, 1fr) 38px 48px 52px; }
  .st-head > :nth-child(3), .st-row > :nth-child(3),
  .st-head > :nth-child(7), .st-row > :nth-child(7),
  .st-head > :nth-child(8), .st-row > :nth-child(8),
  .st-head > :nth-child(9), .st-row > :nth-child(9) { display: none; }
}
</style>
