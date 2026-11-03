<script setup>
import { ref, computed, onMounted } from 'vue'
import AppIcon from '../components/AppIcon.vue'
import { api } from '../api'
import { typeColor } from '../theme/types'

const emit = defineEmits(['select'])
const items = ref([])
const source = ref('')
const updatedAt = ref('')
const season = ref('')
const status = ref('')
const loading = ref(false)
const refreshing = ref(false)
const query = ref('')

async function load() {
  loading.value = true
  status.value = ''
  try {
    let got = null
    try {
      const j = await api.clabRank()
      if ((j.items || []).length) got = { items: j.items, src: 'championslab', at: j.updatedAt || '', season: j.season || '' }
    } catch { /* fall back */ }
    if (!got) {
      const d = await api.opggDouble()
      got = { items: d.items || [], src: 'op.gg', at: '', season: '' }
    }
    items.value = got.items
    source.value = got.src
    updatedAt.value = got.at
    season.value = got.season || ''
    if (!items.value.length) status.value = '暂无排行榜数据，点击刷新拉取。'
  } catch (e) {
    status.value = '加载失败：' + (e.message || '数据服务不可用')
  } finally {
    loading.value = false
  }
}

async function refresh() {
  refreshing.value = true
  status.value = ''
  try {
    await api.refreshBattle()
    await load()
  } catch (e) {
    status.value = '刷新失败：' + (e.message || '请稍后重试')
  } finally {
    refreshing.value = false
  }
}
onMounted(load)

const typesOf = s => Array.isArray(s) ? s : String(s || '').split(',').filter(Boolean)
const imgSrc = r => {
  if (r.image && /^https?:/i.test(r.image)) return r.image
  if (r.no) return api.imageUrl(r.no)
  return api.asset(r.image || '')
}
const sourceLabel = computed(() => source.value === 'championslab' ? 'championslab · 双打天梯' : 'op.gg · 双打')

const filtered = computed(() => {
  const q = query.value.trim()
  return q ? items.value.filter(i => (i.nameZh || '').includes(q)) : items.value
})
const top = computed(() => items.value.slice(0, 3))
const podium = computed(() => {
  const t = top.value
  if (t.length === 3) {
    return [
      { ...t[1], place: 2 },
      { ...t[0], place: 1 },
      { ...t[2], place: 3 },
    ]
  }
  return t.map((x, i) => ({ ...x, place: i + 1 }))
})
</script>

<template>
  <div class="rank page">
    <header class="page-head">
      <div class="ph-tx">
        <h1 class="page-title">排行榜</h1>
        <p class="page-sub">
          双打使用率梯队 · <b class="src">{{ sourceLabel }}</b>
          <span v-if="season"> · {{ season }}</span>
          <span v-if="updatedAt"> · 更新于 {{ updatedAt }}</span>
        </p>
      </div>
      <div class="page-actions">
        <div class="search-box ladder-search">
          <AppIcon name="search" :size="14" />
          <input v-model="query" placeholder="搜索榜内宝可梦…" aria-label="搜索排行榜" />
        </div>
        <button class="btn" :disabled="refreshing" @click="refresh()">
          <span v-if="refreshing" class="spinner"></span>
          <AppIcon v-else name="refresh" :size="14" />
          {{ refreshing ? '更新中…' : '刷新数据' }}
        </button>
      </div>
    </header>

    <div v-if="loading" class="loading-row"><span class="spinner"></span> 正在读取排行榜…</div>

    <div v-else-if="status" class="empty-state">
      <div class="big">{{ status }}</div>
      <button class="btn sm retry" :disabled="refreshing" @click="refresh">刷新数据</button>
    </div>

    <template v-else>
      <section v-if="top.length" class="podium" aria-label="前三名">
        <article
          v-for="p in podium" :key="'podium-' + p.place"
          class="podium-card" :class="'place-' + p.place"
          role="button" tabindex="0"
          @click="p.no && emit('select', p.no)"
          @keydown.enter.prevent="p.no && emit('select', p.no)"
        >
          <div class="podium-rank num">{{ String(p.place).padStart(2, '0') }}</div>
          <div class="podium-art">
            <img v-if="p.image" :src="imgSrc(p)" :alt="p.nameZh" loading="lazy" />
            <AppIcon v-else name="dot" :size="20" />
          </div>
          <div class="podium-meta">
            <b>{{ p.nameZh }}</b>
            <small class="podium-en">{{ p.nameEn }}</small>
            <span class="podium-types">
              <span v-for="t in typesOf(p.types)" :key="t" class="type-tag" :style="{ background: typeColor(t) }">{{ t }}</span>
            </span>
          </div>
          <div class="podium-stats">
            <span v-if="p.usage != null" class="stat-line"><em>使用率</em><b class="num">{{ p.usage }}%</b></span>
            <span v-if="p.winRate != null" class="stat-line"><em>胜率</em><b class="num">{{ p.winRate }}%</b></span>
            <span v-if="p.bringRate != null" class="stat-line"><em>上场率</em><b class="num">{{ p.bringRate }}%</b></span>
            <span v-if="p.topCutRate != null" class="stat-line"><em>前八率</em><b class="num">{{ p.topCutRate }}%</b></span>
          </div>
          <div class="podium-bar"><i :style="{ width: Math.min(100, p.usage || 0) + '%' }"></i></div>
        </article>
      </section>

      <section class="ladder panel">
        <div class="ladder-head">
          <span>名次</span>
          <span>宝可梦</span>
          <span class="ta-c">使用率</span>
          <span class="ta-c">胜率</span>
          <span class="ta-c">上场率</span>
          <span class="ta-c">首发率</span>
          <span class="ta-c">前八率</span>
          <span>份额</span>
        </div>

        <div
          v-for="(i, idx) in filtered" :key="(i.rank || idx) + '-' + i.no"
          class="ladder-row"
          role="button" tabindex="0"
          @click="i.no && emit('select', i.no)"
          @keydown.enter.prevent="i.no && emit('select', i.no)"
        >
          <span class="rank-badge" :class="'rk' + (idx < 3 ? idx : 3)">
            <b class="num">{{ idx < 3 ? String(idx + 1).padStart(2, '0') : (i.rank || idx + 1) }}</b>
          </span>
          <span class="ladder-mon">
            <span class="ladder-art">
              <img v-if="i.image" :src="imgSrc(i)" :alt="i.nameZh" loading="lazy" />
              <AppIcon v-else name="dot" :size="14" />
            </span>
            <span class="ladder-name">
              <b>{{ i.nameZh }}<small class="ladder-en">{{ i.nameEn }}</small></b>
              <span class="ladder-types">
                <span v-for="t in typesOf(i.types)" :key="t" class="type-tag" :style="{ background: typeColor(t) }">{{ t }}</span>
              </span>
            </span>
          </span>
          <span class="ladder-stat num">{{ i.usage != null ? i.usage + '%' : '—' }}</span>
          <span class="ladder-stat num">{{ i.winRate != null ? i.winRate + '%' : '—' }}</span>
          <span class="ladder-stat num muted">{{ i.bringRate != null ? i.bringRate + '%' : '—' }}</span>
          <span class="ladder-stat num muted">{{ i.leadRate != null ? i.leadRate + '%' : '—' }}</span>
          <span class="ladder-stat num muted">{{ i.topCutRate != null ? i.topCutRate + '%' : '—' }}</span>
          <span class="ladder-bar"><i :style="{ width: Math.min(100, i.usage || 0) + '%' }"></i></span>
        </div>

        <div v-if="!filtered.length" class="empty-state compact-empty">
          <div class="big">没有匹配的宝可梦</div>
          <p class="hint">换个关键词试试。</p>
        </div>
      </section>
    </template>
  </div>
</template>

<style scoped>
.src { font-style: normal; color: var(--pitch); font-weight: 700; }
.ladder-search { width: 224px; height: 38px; }

/* ---------- podium ---------- */
.podium {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 10px;
  margin-bottom: 12px;
  align-items: stretch;
}
.podium-card {
  position: relative;
  overflow: hidden;
  padding: 14px 15px 0;
  background: var(--surface);
  border: 1px solid var(--line);
  cursor: pointer;
  transition: border-color .15s, box-shadow .15s;
}
.podium-card:hover { border-color: var(--line-strong); box-shadow: var(--shadow-print); }
.podium-rank {
  font-family: var(--font-disp);
  font-size: 38px;
  font-weight: 700;
  line-height: .9;
  color: var(--line-strong);
  letter-spacing: -.03em;
}
.podium-art {
  height: 82px;
  display: flex;
  align-items: center;
  justify-content: center;
  margin: 4px 0 3px;
}
.podium-art img { width: 86px; height: 86px; object-fit: contain; filter: drop-shadow(0 6px 8px rgba(17, 26, 21, .14)); }
.podium-meta b { display: block; font-size: 16px; font-weight: 800; letter-spacing: -.02em; }
.podium-en {
  display: block;
  margin-top: 1px;
  font-family: var(--font-mono);
  font-size: 8.5px;
  color: var(--ink-4);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
.place-1 .podium-en { color: var(--dark-muted); }
.podium-types { display: flex; gap: 3px; margin-top: 4px; flex-wrap: wrap; }
.podium-stats { display: flex; flex-wrap: wrap; gap: 6px 12px; margin-top: 9px; }
.stat-line { display: flex; align-items: baseline; gap: 4px; }
.stat-line em { font-family: var(--font-mono); font-style: normal; font-size: 8.5px; color: var(--ink-4); }
.stat-line b { font-family: var(--font-disp); font-size: 14px; color: var(--ink); }
.podium-bar { height: 3px; margin: 10px -15px 0; background: var(--surface-2); }
.podium-bar i { display: block; height: 100%; background: var(--pitch); }

.podium-card.place-1 {
  background:
    radial-gradient(90% 120% at 100% 0%, rgba(168, 129, 30, .2), transparent 62%),
    var(--dark);
  border-color: var(--dark-line);
  color: var(--dark-ink);
  clip-path: polygon(0 0, calc(100% - 16px) 0, 100% 16px, 100% 100%, 0 100%);
}
.place-1 .podium-rank { color: #d9b44a; }
.place-1 .stat-line b { color: #fff; }
.place-1 .podium-bar { background: rgba(255, 255, 255, .1); }
.place-1 .podium-bar i { background: #d9b44a; }
.place-2 .podium-rank { color: #88979d; }
.place-3 .podium-rank { color: #a97b56; }

/* ---------- ladder ---------- */
.ladder { overflow: hidden; }
.ladder-head, .ladder-row {
  display: grid;
  grid-template-columns: 58px minmax(200px, 1.4fr) 78px 76px 76px 76px 76px minmax(100px, .7fr);
  align-items: center;
  gap: 12px;
  padding: 8px 15px;
}
.ladder-head {
  background: var(--surface-2);
  border-bottom: 1px solid var(--line);
  font-family: var(--font-mono);
  font-size: 8.5px;
  font-weight: 600;
  color: var(--ink-3);
  letter-spacing: .04em;
}
.ta-c { text-align: center; }
.ladder-row {
  border-bottom: 1px solid var(--line);
  cursor: pointer;
  transition: background .12s;
}
.ladder-row:last-child { border-bottom: 0; }
.ladder-row:hover { background: var(--surface-2); }
.rank-badge {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 32px;
  height: 26px;
  border: 1px solid var(--line);
  background: var(--surface);
  font-family: var(--font-disp);
  font-size: 11px;
  color: var(--ink-3);
}
.rank-badge.rk0 { border-color: #c9a63d; background: var(--gold-soft); color: #7b5b0d; }
.rank-badge.rk1 { border-color: #aab4b9; background: #eef1f2; color: #4f5a60; }
.rank-badge.rk2 { border-color: #bc916c; background: #f4e9df; color: #6d472b; }
.ladder-mon { display: flex; align-items: center; gap: 10px; min-width: 0; }
.ladder-art { width: 40px; height: 40px; flex: none; display: flex; align-items: center; justify-content: center; background: var(--surface-2); }
.ladder-art img { width: 38px; height: 38px; object-fit: contain; }
.ladder-name { display: flex; flex-direction: column; gap: 3px; min-width: 0; }
.ladder-name b { font-size: 13.5px; font-weight: 750; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.ladder-en {
  margin-left: 5px;
  font-family: var(--font-mono);
  font-size: 8.5px;
  font-weight: 500;
  color: var(--ink-4);
}
.ladder-types { display: flex; gap: 3px; flex-wrap: wrap; }
.ladder-stat { text-align: center; font-family: var(--font-mono); font-size: 11px; color: var(--ink-2); }
.ladder-stat.muted { color: var(--ink-3); font-size: 10.5px; }
.ladder-bar { height: 6px; background: rgba(17, 26, 21, .07); overflow: hidden; }
.ladder-bar i { display: block; height: 100%; background: linear-gradient(90deg, var(--pitch), var(--pitch-2)); }
.compact-empty { border: 0; padding: 36px 20px; }
.retry { margin-top: 12px; }

@media (max-width: 1080px) {
  .ladder-head, .ladder-row {
    grid-template-columns: 54px minmax(180px, 1.4fr) 74px 72px 72px minmax(90px, .7fr);
  }
  .ladder-head > :nth-child(6), .ladder-row > :nth-child(6),
  .ladder-head > :nth-child(7), .ladder-row > :nth-child(7) { display: none; }
}

@media (max-width: 900px) {
  .ladder-head, .ladder-row { grid-template-columns: 52px minmax(150px, 1.4fr) 72px minmax(80px, .8fr); }
  .ladder-head > :nth-child(4), .ladder-row > :nth-child(4),
  .ladder-head > :nth-child(5), .ladder-row > :nth-child(5) { display: none; }
}

@media (max-width: 680px) {
  .podium { grid-template-columns: 1fr; gap: 7px; }
  .podium-card { display: grid; grid-template-columns: 48px 62px minmax(0, 1fr) 78px; align-items: center; gap: 0 10px; padding: 9px 12px; }
  .podium-rank { font-size: 26px; }
  .podium-art { height: 58px; margin: 0; order: 0; }
  .podium-art img { width: 58px; height: 58px; }
  .podium-meta { order: 0; }
  .podium-meta b { font-size: 14px; }
  .podium-stats { flex-direction: column; gap: 2px; margin: 0; }
  .podium-stats .stat-line:nth-child(n + 3) { display: none; }
  .podium-bar { grid-column: 1 / -1; margin: 7px -12px 0; }
  .ladder-search { width: 100%; }
  .ladder-head, .ladder-row { grid-template-columns: 46px minmax(0, 1fr) 62px minmax(56px, .5fr); gap: 8px; padding: 7px 10px; }
  .ladder-en { display: none; }
  .ladder-head > :nth-child(4), .ladder-row > :nth-child(4),
  .ladder-head > :nth-child(5), .ladder-row > :nth-child(5),
  .ladder-head > :nth-child(6), .ladder-row > :nth-child(6),
  .ladder-head > :nth-child(7), .ladder-row > :nth-child(7) { display: none; }
}
</style>
