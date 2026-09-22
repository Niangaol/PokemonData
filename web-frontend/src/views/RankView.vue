<script setup>
import { ref, onMounted, computed } from 'vue'
import AppIcon from '../components/AppIcon.vue'
import { typeColor } from '../theme/types'
const emit = defineEmits(['select'])
const API = 'http://localhost:5000'

// 双打口径排行榜：优先 championslab 官方双打天梯，缺失时回落 op.gg 双打榜
const items = ref([])
const source = ref('')
const updatedAt = ref('')
const status = ref('')
const loading = ref(false)
const refreshing = ref(false)

async function load() {
  loading.value = true; status.value = ''
  try {
    let got = null
    try {
      const r = await fetch(API + '/api/battle/clab-rank')
      if (r.ok) {
        const j = await r.json()
        if ((j.items || []).length) got = { items: j.items, src: 'championslab', at: j.updatedAt || '' }
      }
    } catch { /* 回落 */ }
    if (!got) {
      const d = await fetch(API + '/api/battle/opgg-double').then(x => x.json())
      got = { items: d.items || [], src: 'op.gg', at: '' }
    }
    items.value = got.items
    source.value = got.src
    updatedAt.value = got.at
    if (!items.value.length) status.value = '暂无数据，点击刷新拉取'
  } catch { status.value = '加载失败' }
  loading.value = false
}

async function refresh() {
  refreshing.value = true
  try { await fetch(API + '/api/battle/refresh', { method: 'POST' }); await load() }
  catch { /* 忽略 */ }
  refreshing.value = false
}
onMounted(load)

const tc = t => typeColor(t)
const typesOf = s => (s || '').split(',').filter(Boolean)
const srcLabel = computed(() => source.value === 'championslab' ? 'championslab · 双打天梯' : 'op.gg · 双打')
const imgSrc = r => r.image && r.image.startsWith('http') ? r.image : API + r.image
</script>

<template>
  <div class="page">
    <header class="page-hd">
      <div class="ph-tx">
        <div class="kicker">CHAMPIONS LADDER</div>
        <h1>排行榜</h1>
        <p class="sub">
          双打使用率梯队 · <em class="src">{{ srcLabel }}</em>
          <span v-if="updatedAt" class="at">· 更新于 {{ updatedAt }}</span>
        </p>
      </div>
      <div class="ph-act">
        <span v-if="items.length" class="count num">{{ items.length }} 只</span>
        <button class="btn refresh" :disabled="refreshing" @click="refresh()">
          <span v-if="refreshing || loading" class="spinner"></span>
          <AppIcon v-else name="refresh" :size="14" />
          {{ refreshing ? '更新中…' : '刷新数据' }}
        </button>
      </div>
    </header>

    <div v-if="status" class="empty-state"><div class="big">{{ status }}</div></div>

    <section v-else class="panel list">
      <div v-for="(i, idx) in items" :key="i.rank + '-' + i.no" class="row" @click="i.no && emit('select', i.no)">
        <span class="rank" :class="'rk' + (idx < 3 ? idx : 3)"><b class="num">{{ idx < 3 ? idx + 1 : i.rank }}</b></span>
        <span class="av">
          <img v-if="i.image" :src="imgSrc(i)" :alt="i.nameZh" loading="lazy" />
          <AppIcon v-else name="dot" :size="16" />
        </span>
        <span class="mid">
          <span class="nm">{{ i.nameZh }}</span>
          <span class="chips">
            <span v-for="tt in typesOf(i.types)" :key="tt" class="tchip" :style="{ background: tc(tt) }">{{ tt }}</span>
          </span>
        </span>
        <span class="stats">
          <span v-if="i.usage != null" class="uchip num">{{ i.usage }}%</span>
          <span v-if="i.winRate != null" class="wchip num">WR {{ i.winRate }}%</span>
        </span>
        <span class="bar"><i :style="{ width: Math.min(100, (i.usage || 0)) + '%' }"></i></span>
      </div>
    </section>
  </div>
</template>

<style scoped>
.page { padding: 0 26px 40px; max-width: 1080px; margin: 0 auto; }

/* ---------- 页头 ---------- */
.page-hd { display: flex; align-items: flex-end; gap: 16px; flex-wrap: wrap; padding: 24px 0 16px; }
.kicker {
  font-family: var(--font-disp); font-size: 10.5px; font-weight: 700;
  letter-spacing: .3em; color: var(--brand); margin-bottom: 3px;
}
.page-hd h1 { font-size: 26px; letter-spacing: -.02em; }
.sub { margin: 3px 0 0; font-size: 12.5px; color: var(--ink-3); }
.src { font-style: normal; font-weight: 700; color: var(--teal); }
.at { color: var(--ink-4); }
.ph-act { margin-left: auto; display: flex; align-items: center; gap: 10px; }
.count { font-size: 12.5px; color: var(--ink-3); font-weight: 700; }
.refresh:hover:not(:disabled) { background: var(--brand-soft); border-color: var(--brand); color: var(--brand-ink); }
.refresh:disabled { opacity: 1; color: var(--ink-3); cursor: progress; }

/* ---------- 列表 ---------- */
.list { overflow: hidden; }
.row {
  display: grid; align-items: center; gap: 12px;
  grid-template-columns: 40px 44px minmax(0, 1fr) auto minmax(70px, 140px);
  padding: 8px 14px; cursor: pointer;
  border-top: 1px solid var(--line);
  transition: background .14s;
}
.row:first-child { border-top: 0; }
.row:hover { background: var(--card-2); }

/* 名次徽章：前三名金 / 银 / 铜 */
.rank {
  display: flex; align-items: center; justify-content: center;
  width: 32px; height: 26px; border-radius: 8px;
  font-size: 12.5px; font-weight: 800;
  background: var(--card-2); color: var(--ink-3);
  box-shadow: inset 0 0 0 1px var(--line);
}
.rank.rk0 { background: linear-gradient(160deg, #f7e3ae, #e6c063); color: #63470c; box-shadow: inset 0 0 0 1px #dcb86a; }
.rank.rk1 { background: linear-gradient(160deg, #eef1f4, #ccd3da); color: #454d55; box-shadow: inset 0 0 0 1px #c9d0d7; }
.rank.rk2 { background: linear-gradient(160deg, #f2ddc8, #dcb68c); color: #6b4526; box-shadow: inset 0 0 0 1px #d8b189; }

.av {
  display: flex; align-items: center; justify-content: center;
  width: 44px; height: 44px; border-radius: 12px;
  background: var(--card-2); color: var(--ink-4);
}
.av img { width: 38px; height: 38px; object-fit: contain; }

.mid { min-width: 0; display: flex; flex-direction: column; gap: 4px; }
.nm { font-size: 14px; font-weight: 700; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.chips { display: flex; gap: 4px; }

.stats { display: flex; gap: 6px; align-items: center; }
.uchip {
  font-size: 11.5px; font-weight: 800; color: var(--brand-ink);
  background: var(--brand-soft); border-radius: 99px; padding: 2px 9px;
}
.wchip {
  font-size: 11px; font-weight: 700; color: var(--teal);
  background: var(--teal-soft); border-radius: 99px; padding: 2px 9px;
}
.bar { height: 6px; border-radius: 99px; background: rgba(24,20,15,.07); overflow: hidden; }
.bar i { display: block; height: 100%; border-radius: 99px; background: linear-gradient(90deg, var(--brand), #e0703f); }

@media (max-width: 780px) {
  .row { grid-template-columns: 34px 40px minmax(0, 1fr) auto; }
  .bar { display: none; }
}
</style>
