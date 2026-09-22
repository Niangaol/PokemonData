<script setup>
import { ref, computed, onMounted } from 'vue'
import AppIcon from '../components/AppIcon.vue'
import { typeColor } from '../theme/types'
const emit = defineEmits(['select'])

// 冠军双打速度线：championslab 官方数据（50 级 · IV31 · SP 模型）
const API = 'http://localhost:5000'
const items = ref([])
const status = ref('')
const loading = ref(false)
const query = ref('')
const typeFilter = ref('')
const showMega = ref(true)
const sortKey = ref('plusNature')

async function load() {
  loading.value = true; status.value = ''
  try {
    const r = await fetch(API + '/api/battle/clab-speed').then(x => x.ok ? x.json() : null)
    items.value = (r && r.items) || []
    if (!items.value.length) status.value = '速度线数据未生成：先运行 tools/clab_crawl.cjs meta 抓取 championslab 数据'
  } catch { status.value = '加载失败' }
  loading.value = false
}
onMounted(load)

const tc = t => typeColor(t)
const typesOf = s => (s || '').split(',').filter(Boolean)

const shown = computed(() => {
  let list = items.value.filter(x => showMega.value || !x.isMega)
  if (typeFilter.value) list = list.filter(x => x.types.includes(typeFilter.value))
  const q = query.value.trim()
  if (q) list = list.filter(x => (x.nameZh || '').includes(q) || (x.nameEn || '').toLowerCase().includes(q.toLowerCase()))
  const k = sortKey.value
  return [...list].sort((a, b) => (Number(b[k]) || 0) - (Number(a[k]) || 0))
})

const SORTS = [
  ['plusNature', '+性格满SP'], ['neutral', '满SP'], ['uninvested', '无SP'],
  ['minusNature', '-性格'], ['baseSp', '种族'], ['scarf', '围巾(满SP)'],
]
const TYPE_FILTERS = ['火', '水', '电', '草', '冰', '格斗', '地面', '飞行', '超能力', '龙', '恶', '钢', '妖精', '一般', '毒', '虫', '岩石', '幽灵']
const imgSrc = x => x.image && x.image.startsWith('http') ? x.image : API + x.image
</script>

<template>
  <div class="page">
    <header class="page-hd">
      <div class="ph-tx">
        <div class="kicker">SPEED TIERS</div>
        <h1>速度线</h1>
        <p class="sub">championslab 官方双打速度线 · 50 级 · IV31 · SP 模型</p>
      </div>
      <div class="ph-act">
        <span v-if="items.length" class="count num">{{ shown.length }} 只</span>
        <button class="btn sm" :class="{ on: !showMega }" @click="showMega = !showMega">
          {{ showMega ? '隐藏 Mega' : '显示 Mega' }}
        </button>
      </div>
    </header>

    <div class="controls">
      <div class="search">
        <AppIcon name="search" :size="15" />
        <input v-model="query" placeholder="搜索名字…" />
      </div>
      <div class="sorts">
        <span class="lb">排序</span>
        <div class="seg">
          <button v-for="[k, label] in SORTS" :key="k" :class="{ on: sortKey === k }" @click="sortKey = k">{{ label }}</button>
        </div>
      </div>
      <div class="typebar">
        <button class="tbody-chip" :class="{ on: !typeFilter }" @click="typeFilter = ''">全部</button>
        <button
          v-for="t in TYPE_FILTERS" :key="t" class="tbody-chip"
          :class="{ on: typeFilter === t }" :style="typeFilter === t ? { background: typeColor(t), borderColor: typeColor(t), color: '#fff' } : { borderColor: typeColor(t) }"
          @click="typeFilter = typeFilter === t ? '' : t"
        >{{ t }}</button>
      </div>
    </div>

    <div v-if="status" class="empty-state"><div class="big">{{ status }}</div></div>

    <section v-else class="panel list">
      <div class="row head">
        <span class="rank num">#</span>
        <span class="av"></span>
        <span class="mid">宝可梦</span>
        <span class="tierc">分级</span>
        <span class="col num" v-for="[k, label] in SORTS" :key="k" :class="{ on: sortKey === k }">
          <button class="col-btn" @click="sortKey = k">{{ label }}</button>
        </span>
      </div>
      <div v-for="(x, i) in shown" :key="x.nameEn + i" class="row" :class="{ dim: !x.plusNature }" @click="x.no && emit('select', x.no)">
        <span class="rank num">{{ i + 1 }}</span>
        <span class="av">
          <img v-if="x.image" :src="imgSrc(x)" :alt="x.nameZh" loading="lazy" />
          <AppIcon v-else name="dot" :size="16" />
        </span>
        <span class="mid">
          <span class="nm">
            {{ x.nameZh }}<AppIcon v-if="x.isMega" name="spark" :size="11" class="mega" />
            <small v-if="!x.nameZh">{{ x.nameEn }}</small>
          </span>
          <span class="chips">
            <span v-for="t in x.types" :key="t" class="tchip" :style="{ background: typeColor(t) }">{{ t }}</span>
          </span>
        </span>
        <span class="tierc"><b class="tbadge">{{ x.tier || '-' }}</b></span>
        <span class="col num strong">{{ x.plusNature ?? '-' }}</span>
        <span class="col num">{{ x.neutral ?? '-' }}</span>
        <span class="col num">{{ x.uninvested ?? '-' }}</span>
        <span class="col num">{{ x.minusNature ?? '-' }}</span>
        <span class="col num">{{ x.scarf === 'N/A' ? 'N/A' : (x.scarfPlus ?? '-') }}</span>
      </div>
    </section>
  </div>
</template>

<style scoped>
.page { padding: 0 26px 40px; max-width: 1280px; margin: 0 auto; }
.page-hd { display: flex; align-items: flex-end; gap: 16px; flex-wrap: wrap; padding: 24px 0 16px; }
.kicker { font-family: var(--font-disp); font-size: 10.5px; font-weight: 700; letter-spacing: .3em; color: var(--brand); margin-bottom: 3px; }
.page-hd h1 { font-size: 26px; letter-spacing: -.02em; }
.sub { margin: 3px 0 0; font-size: 12.5px; color: var(--ink-3); }
.ph-act { margin-left: auto; display: flex; align-items: center; gap: 10px; }
.count { font-size: 12.5px; color: var(--ink-3); font-weight: 700; }
.btn.on { background: var(--brand-soft); border-color: var(--brand); color: var(--brand-ink); }

.controls { display: flex; gap: 12px; align-items: center; flex-wrap: wrap; margin-bottom: 14px; }
.search {
  display: flex; align-items: center; gap: 8px; width: 220px;
  background: var(--card); border: 1px solid var(--line-2); border-radius: 10px; padding: 0 10px; height: 34px;
}
.search input { flex: 1; border: 0; background: transparent; outline: none; font-size: 13px; }
.sorts { display: flex; align-items: center; gap: 8px; }
.sorts .lb { font-size: 12px; color: var(--ink-3); font-weight: 650; }
.typebar { display: flex; flex-wrap: wrap; gap: 5px; }
.tbody-chip {
  height: 25px; padding: 0 10px; border-radius: 99px; cursor: pointer; background: var(--card);
  border: 1px solid var(--line-2); font-size: 11.5px; font-weight: 700;
}

.list { overflow: hidden; }
.row {
  display: grid; align-items: center; gap: 10px;
  grid-template-columns: 44px 40px minmax(120px, 1.3fr) 46px repeat(5, 52px);
  padding: 7px 13px; border-top: 1px solid var(--line);
}
.row.head { border-top: 0; background: var(--card-2); }
.row.head .mid { font-size: 11px; color: var(--ink-3); font-weight: 700; letter-spacing: .06em; }
.row:not(.head):hover { background: var(--card-2); }
.row.dim { opacity: .55; }

.rank { font-size: 11.5px; color: var(--ink-4); font-weight: 700; text-align: center; }
.av { display: flex; align-items: center; justify-content: center; width: 38px; height: 38px; border-radius: 10px; background: var(--card-2); }
.av img { width: 34px; height: 34px; object-fit: contain; }
.mid { min-width: 0; display: flex; flex-direction: column; gap: 3px; }
.nm { font-size: 13px; font-weight: 700; display: flex; align-items: center; gap: 5px; }
.nm small { font-family: var(--font-disp); font-size: 10px; color: var(--ink-3); }
.nm .mega { color: var(--gold); }
.chips { display: flex; gap: 4px; }
.tierc { text-align: center; }
.tbadge {
  display: inline-flex; align-items: center; justify-content: center;
  min-width: 22px; height: 20px; border-radius: 6px; font-size: 11px; font-weight: 800;
  background: var(--card-2); color: var(--ink-2); box-shadow: inset 0 0 0 1px var(--line);
}
.col { text-align: center; font-size: 12.5px; color: var(--ink-2); }
.col.on { color: var(--brand-ink); font-weight: 750; }
.col.strong { font-weight: 750; color: var(--ink); }
.col-btn { border: 0; background: transparent; cursor: pointer; font-size: 11px; font-weight: 700; color: var(--ink-3); padding: 0; }
.col-btn:hover { color: var(--brand); }
.col.on .col-btn { color: var(--brand-ink); }

@media (max-width: 1000px) {
  .row { grid-template-columns: 40px 36px minmax(100px, 1fr) 42px repeat(3, 48px); }
  .col:nth-child(9), .col:nth-child(10) { display: none; }
}
</style>
