<script setup>
import { computed, onMounted, onUnmounted, ref, watch } from 'vue'
import AppIcon from '../components/AppIcon.vue'
import { api } from '../api'
import { useReference } from '../composables/useReference'
import { TYPE_ORDER, typeColor } from '../theme/types'

const emit = defineEmits(['select'])

const TABS = [
  { key: 'moves', label: '招式', sub: 'MOVES' },
  { key: 'abilities', label: '特性', sub: 'ABILITIES' },
  { key: 'items', label: '道具', sub: 'ITEMS' },
]
const tab = ref('moves')
const refApi = useReference()
const q = ref('')
const moveType = ref('')
const moveCategory = ref('')
const generation = ref('')
const powerMin = ref('')
const powerMax = ref('')
const flag = ref('')
const hasDetail = ref(false)
const damagingOnly = ref(false)
const itemCategory = ref('')
const filtersOpen = ref(false)
const selectedKey = ref(null)
const detailOpen = ref(false)
let queryTimer = 0

const facets = computed(() => refApi.facets.value || {})
const types = computed(() => {
  const counts = new Map((facets.value.types || []).map(x => [x.value, x.count]))
  return TYPE_ORDER.filter(t => !counts.size || counts.has(t)).map(t => ({ type: t, count: counts.get(t) || 0 }))
})
const totalPages = computed(() => Math.max(1, Math.ceil(refApi.total.value / refApi.pageSize.value)))
const pageStart = computed(() => refApi.total.value === 0 ? 0 : (refApi.page.value - 1) * refApi.pageSize.value + 1)
const pageEnd = computed(() => Math.min(refApi.total.value, refApi.page.value * refApi.pageSize.value))
const itemKey = item => tab.value === 'moves' ? item.no : tab.value === 'abilities' ? item.id : item.key
const activeFilters = computed(() => {
  if (tab.value === 'moves') return [moveType.value, moveCategory.value, generation.value, powerMin.value, powerMax.value, flag.value, hasDetail.value && '完整', damagingOnly.value && '伤害'].filter(Boolean).length
  if (tab.value === 'abilities') return [generation.value, hasDetail.value && '完整'].filter(Boolean).length
  return [itemCategory.value].filter(Boolean).length
})

function listParams() {
  if (tab.value === 'moves') return {
    q: q.value.trim(), type: moveType.value, category: moveCategory.value,
    generation: generation.value, powerMin: powerMin.value, powerMax: powerMax.value,
    hasDetail: hasDetail.value, damagingOnly: damagingOnly.value, flag: flag.value,
  }
  if (tab.value === 'abilities') return {
    q: q.value.trim(), generation: generation.value, hasDetail: hasDetail.value,
  }
  return { q: q.value.trim(), category: itemCategory.value }
}

async function loadPage(reset = false) {
  if (reset) refApi.page.value = 1
  await refApi.load(tab.value, listParams())
}

function resetFilters() {
  q.value = ''
  moveType.value = ''
  moveCategory.value = ''
  generation.value = ''
  powerMin.value = ''
  powerMax.value = ''
  flag.value = ''
  hasDetail.value = false
  damagingOnly.value = false
  itemCategory.value = ''
  loadPage(true)
}

function switchTab(next) {
  if (tab.value === next) return
  tab.value = next
  q.value = ''
  generation.value = ''
  hasDetail.value = false
  selectedKey.value = null
  refApi.clearDetail()
  loadPage(true)
}

function toggleType(type) {
  moveType.value = moveType.value === type ? '' : type
}

function select(item, open = true) {
  const key = itemKey(item)
  selectedKey.value = key
  if (open) detailOpen.value = true
  refApi.select(tab.value, key)
}

watch(() => refApi.items.value, list => {
  if (!list.length) {
    selectedKey.value = null
    refApi.clearDetail()
    return
  }
  if (selectedKey.value == null || !list.some(x => itemKey(x) === selectedKey.value)) {
    select(list[0], false)
  }
})

watch([moveType, moveCategory, generation, powerMin, powerMax, flag, hasDetail, damagingOnly, itemCategory], () => loadPage(true))
watch(q, () => {
  clearTimeout(queryTimer)
  queryTimer = setTimeout(() => loadPage(true), 220)
})

function setPage(next) {
  const value = Math.max(1, Math.min(totalPages.value, next))
  if (value === refApi.page.value) return
  refApi.page.value = value
  loadPage(false)
}

function holderGroups(detail) {
  const groups = [
    ['升级习得', detail?.holders?.levelUp],
    ['招式学习器', detail?.holders?.tm],
    ['遗传', detail?.holders?.breeding],
    ['教学', detail?.holders?.tutor],
  ]
  return groups.filter(([, list]) => list && list.length)
}

function abilityHolders(detail) {
  return (detail?.pokemon || []).filter(x => x.name)
}

function statusBadge(item) {
  if (tab.value === 'moves') {
    if (item.isZ) return 'Z'
    return item.category
  }
  if (tab.value === 'abilities') return item.hasDetail ? '完整' : '基础'
  return ''
}

const moveTotalText = computed(() => refApi.total.value > 0 ? `${pageStart.value}–${pageEnd.value} / ${refApi.total.value}` : '0')
const isMoves = computed(() => tab.value === 'moves')
const isAbilities = computed(() => tab.value === 'abilities')
const isItems = computed(() => tab.value === 'items')

onMounted(() => loadPage(true))
onUnmounted(() => clearTimeout(queryTimer))
</script>

<template>
  <div class="library page">
    <header class="page-head">
      <div class="ph-tx">
        <h1 class="page-title">资料库</h1>
        <p class="page-sub">招式机制、判定标签与完整效果文本 · 特性与道具资料 · <b>本地数据集</b></p>
      </div>
      <div class="page-actions">
        <div class="seg tab-seg" role="tablist" aria-label="资料类型">
          <button v-for="t in TABS" :key="t.key" :class="{ on: tab === t.key }" @click="switchTab(t.key)">
            {{ t.label }}<small>{{ t.sub }}</small>
          </button>
        </div>
      </div>
    </header>

    <div class="lib-grid">
      <aside class="lib-filters" :class="{ open: filtersOpen }">
        <section class="panel">
          <div class="panel-hd">
            <span class="dot"></span>筛选
            <span class="hd-note">{{ activeFilters }} 项</span>
            <button class="btn ghost sm reset" @click="resetFilters">重置</button>
          </div>
          <div class="panel-bd">
            <label class="search-box lib-search">
              <AppIcon name="search" :size="14" />
              <input v-model="q" type="search" :placeholder="isMoves ? '搜索招式 / 英文 / 效果…' : isAbilities ? '搜索特性 / 效果…' : '搜索道具…'" />
            </label>

            <template v-if="isMoves">
              <div class="filter-block">
                <div class="filter-label">属性 <span>TYPE</span></div>
                <div class="type-filter">
                  <button
                    v-for="t in types" :key="t.type"
                    class="type-filter-btn" :class="{ on: moveType === t.type }"
                    :style="{ '--tc': typeColor(t.type) }" :title="`${t.type} · ${t.count}`"
                    @click="toggleType(t.type)"
                  >{{ t.type }}</button>
                </div>
              </div>
              <div class="filter-block">
                <div class="filter-label">类别 <span>CATEGORY</span></div>
                <div class="seg small">
                  <button :class="{ on: moveCategory === '' }" @click="moveCategory = ''">全部</button>
                  <button :class="{ on: moveCategory === '物理' }" @click="moveCategory = '物理'">物理</button>
                  <button :class="{ on: moveCategory === '特殊' }" @click="moveCategory = '特殊'">特殊</button>
                  <button :class="{ on: moveCategory === '变化' }" @click="moveCategory = '变化'">变化</button>
                </div>
              </div>
              <div class="filter-grid">
                <label class="field">
                  <span>世代</span>
                  <select v-model="generation">
                    <option value="">全部</option>
                    <option v-for="g in facets.generations || []" :key="g.value" :value="g.value">{{ g.value }} 世代 · {{ g.count }}</option>
                  </select>
                </label>
                <label class="field">
                  <span>判定标签</span>
                  <select v-model="flag">
                    <option value="">全部</option>
                    <option v-for="f in facets.flags || []" :key="f.value" :value="f.value">{{ f.value }} · {{ f.count }}</option>
                  </select>
                </label>
                <label class="field">
                  <span>威力下限</span>
                  <input v-model.number="powerMin" type="number" min="0" max="300" placeholder="0" />
                </label>
                <label class="field">
                  <span>威力上限</span>
                  <input v-model.number="powerMax" type="number" min="0" max="300" placeholder="300" />
                </label>
              </div>
              <label class="check"><input v-model="damagingOnly" type="checkbox" /><span>只看伤害招式</span></label>
              <label class="check"><input v-model="hasDetail" type="checkbox" /><span>只看完整资料</span></label>
            </template>

            <template v-else-if="isAbilities">
              <div class="filter-grid one">
                <label class="field">
                  <span>世代</span>
                  <select v-model="generation">
                    <option value="">全部</option>
                    <option v-for="g in facets.generations || []" :key="g.value" :value="g.value">{{ g.value }} 世代 · {{ g.count }}</option>
                  </select>
                </label>
              </div>
              <label class="check"><input v-model="hasDetail" type="checkbox" /><span>只看完整机制资料</span></label>
            </template>

            <template v-else>
              <div class="filter-grid one">
                <label class="field">
                  <span>道具分类</span>
                  <select v-model="itemCategory">
                    <option value="">全部</option>
                    <option v-for="c in facets.categories || []" :key="c.value" :value="c.value">{{ c.value }} · {{ c.count }}</option>
                  </select>
                </label>
              </div>
            </template>
          </div>
        </section>

        <section class="filter-note">
          <AppIcon name="info" :size="14" />
          <p>资料来自原始数据集；缺失详情时保留基础数据并明确标注，不用短描述冒充机制文本。</p>
        </section>
      </aside>

      <section class="lib-list panel">
        <div class="panel-hd">
          <span class="dot signal"></span>
          {{ TABS.find(t => t.key === tab)?.label }}列表
          <span class="hd-note">{{ moveTotalText }}</span>
          <button class="btn ghost sm filter-toggle" @click="filtersOpen = !filtersOpen">
            <AppIcon name="filter" :size="13" />筛选 {{ activeFilters || '' }}
          </button>
        </div>
        <div v-if="refApi.note.value" class="lib-note">{{ refApi.note.value }}</div>
        <div v-if="refApi.error.value" class="empty-state">
          <div class="big">资料加载失败</div>
          <p class="hint">{{ refApi.error.value }}</p>
        </div>
        <div v-else-if="refApi.loading.value && !refApi.items.value.length" class="loading-row"><span class="spinner"></span>读取资料中…</div>
        <div v-else-if="!refApi.items.value.length" class="empty-state">
          <div class="big">没有匹配的资料</div>
          <p class="hint">调整搜索或筛选条件。</p>
        </div>
        <div v-else class="lib-rows" :class="{ busy: refApi.loading.value }">
          <button
            v-for="item in refApi.items.value" :key="itemKey(item)"
            class="lib-row" :class="{ on: selectedKey === itemKey(item) }"
            @click="select(item)"
          >
            <span class="row-code num" :title="isItems ? item.category : ''">{{ isMoves ? String(item.no).padStart(3, '0') : isAbilities ? item.id : (item.category || '道具').slice(0, 2) }}</span>
            <span class="row-main">
              <span class="row-name">
                <b>{{ item.nameZh }}</b>
                <small>{{ item.nameEn }}</small>
                <span v-if="statusBadge(item)" class="mini-tag" :class="{ full: item.hasDetail }">{{ statusBadge(item) }}</span>
                <span v-if="isMoves && item.generation" class="mini-gen">G{{ item.generation }}</span>
              </span>
              <span class="row-effect">{{ item.shortEffect || item.description || '暂无效果说明。' }}</span>
              <span v-if="isMoves && item.effectFlags?.length" class="row-flags">
                <span v-for="f in item.effectFlags.slice(0, 3)" :key="f" class="flag">{{ f }}</span>
                <span v-if="item.effectFlags.length > 3" class="flag more">+{{ item.effectFlags.length - 3 }}</span>
              </span>
            </span>
            <span v-if="isMoves" class="row-stats num">
              <span :style="{ color: typeColor(item.type) }">{{ item.type }}</span>
              <span>威 {{ item.powerText }}</span>
              <span>中 {{ item.accuracyText }}</span>
              <span>PP {{ item.ppText }}</span>
            </span>
            <span v-else-if="isAbilities" class="row-stats num">
              <span>{{ item.pokemonCount }} 只</span>
              <span v-if="item.commonCount">常见 {{ item.commonCount }}</span>
              <span v-if="item.hiddenCount">隐藏 {{ item.hiddenCount }}</span>
            </span>
            <span v-else class="row-item-icon">
              <img v-if="item.iconUrl" :src="api.asset(item.iconUrl)" :alt="item.nameZh" loading="lazy" @error="e => e.target.style.display = 'none'" />
            </span>
            <AppIcon name="chev-right" :size="13" class="row-chev" />
          </button>
        </div>

        <div v-if="totalPages > 1" class="pager">
          <button class="btn ghost sm" :disabled="refApi.page.value <= 1" @click="setPage(refApi.page.value - 1)">上一页</button>
          <span class="num">{{ refApi.page.value }} / {{ totalPages }}</span>
          <button class="btn ghost sm" :disabled="refApi.page.value >= totalPages" @click="setPage(refApi.page.value + 1)">下一页</button>
        </div>
      </section>

      <aside class="lib-detail-wrap" :class="{ open: detailOpen }">
        <section class="panel lib-detail">
          <div class="panel-hd">
            <span class="dot gold"></span>资料详情
            <button class="icon-btn detail-close" aria-label="关闭详情" @click="detailOpen = false; selectedKey = null; refApi.clearDetail()">
              <AppIcon name="close" :size="14" />
            </button>
          </div>
          <div v-if="refApi.detailLoading.value" class="loading-row"><span class="spinner"></span>读取详情中…</div>
          <div v-else-if="refApi.detailError.value" class="empty-state">
            <div class="big">详情加载失败</div>
            <p class="hint">{{ refApi.detailError.value }}</p>
          </div>
          <div v-else-if="!refApi.detail.value" class="empty-state">
            <div class="big">选择一条资料</div>
            <p class="hint">左侧列表的每一项都会显示完整机制、判定与持有者。</p>
          </div>

          <div v-else-if="isMoves" class="detail-body">
            <header class="detail-head" :style="{ '--tc': typeColor(refApi.detail.value.type) }">
              <span class="detail-typebar"></span>
              <div class="detail-title">
                <div class="detail-kicker">MOVE {{ String(refApi.detail.value.no).padStart(3, '0') }}</div>
                <h2>{{ refApi.detail.value.nameZh }}</h2>
                <p>{{ refApi.detail.value.nameEn }}<span v-if="refApi.detail.value.nameJa"> · {{ refApi.detail.value.nameJa }}</span></p>
              </div>
              <span class="type-tag" :style="{ background: typeColor(refApi.detail.value.type) }">{{ refApi.detail.value.type }}</span>
            </header>

            <div class="detail-stats">
              <div><span>类别</span><b>{{ refApi.detail.value.category }}</b></div>
              <div><span>威力</span><b class="num">{{ refApi.detail.value.powerText }}</b></div>
              <div><span>命中</span><b class="num">{{ refApi.detail.value.accuracyText }}</b></div>
              <div><span>PP / 上限</span><b class="num">{{ refApi.detail.value.pp ?? refApi.detail.value.ppText }}<template v-if="refApi.detail.value.ppMax"> / {{ refApi.detail.value.ppMax }}</template></b></div>
              <div><span>范围</span><b>{{ refApi.detail.value.range || '—' }}</b></div>
              <div><span>世代</span><b class="num">{{ refApi.detail.value.generation ? 'G' + refApi.detail.value.generation : '—' }}</b></div>
            </div>

            <div v-if="refApi.detail.value.note" class="detail-note">{{ refApi.detail.value.note }}</div>

            <section class="detail-sec">
              <h3>效果说明</h3>
              <p class="effect-text">{{ refApi.detail.value.shortEffect || '暂无短描述。' }}</p>
            </section>
            <section v-if="refApi.detail.value.additionalEffect" class="detail-sec special">
              <h3>追加效果</h3>
              <p class="effect-text preserve">{{ refApi.detail.value.additionalEffect }}</p>
            </section>
            <section v-if="refApi.detail.value.details" class="detail-sec">
              <h3>详细机制</h3>
              <p class="effect-text preserve">{{ refApi.detail.value.details }}</p>
            </section>
            <section v-if="refApi.detail.value.intro" class="detail-sec">
              <h3>招式介绍</h3>
              <p class="effect-text">{{ refApi.detail.value.intro }}</p>
            </section>
            <section v-if="refApi.detail.value.moveChanges" class="detail-sec">
              <h3>版本变化</h3>
              <p class="effect-text preserve">{{ refApi.detail.value.moveChanges }}</p>
            </section>

            <section v-if="refApi.detail.value.effectFlags?.length" class="detail-sec">
              <h3>判定标签 <span class="sec-count">{{ refApi.detail.value.effectFlags.length }}</span></h3>
              <div class="flag-grid">
                <span v-for="f in refApi.detail.value.effectFlags" :key="f" class="flag">{{ f }}</span>
              </div>
            </section>
            <section v-if="refApi.detail.value.aliases?.length" class="detail-sec">
              <h3>别名 / 旧译名</h3>
              <p class="muted">{{ refApi.detail.value.aliases.join('、') }}</p>
            </section>

            <section v-if="holderGroups(refApi.detail.value).length" class="detail-sec">
              <h3>可学习宝可梦 <span class="sec-count">{{ refApi.detail.value.holderCount }}</span></h3>
              <div v-for="[label, list] in holderGroups(refApi.detail.value)" :key="label" class="holder-group">
                <div class="holder-label">{{ label }} <span>{{ list.length }}</span></div>
                <div class="holder-chips">
                  <button v-for="h in list" :key="label + h.no" class="holder-chip" @click="emit('select', h.no)">
                    {{ h.name }}<small>#{{ String(h.no).padStart(4, '0') }}</small>
                  </button>
                </div>
              </div>
            </section>
            <p v-if="!refApi.detail.value.hasDetail" class="detail-note">该招式暂无完整机制资料，以上为基础数据。</p>
          </div>

          <div v-else-if="isAbilities" class="detail-body">
            <header class="detail-head ability">
              <span class="detail-typebar" style="--tc: var(--data)"></span>
              <div class="detail-title">
                <div class="detail-kicker">ABILITY {{ refApi.detail.value.id }}</div>
                <h2>{{ refApi.detail.value.nameZh }}</h2>
                <p>{{ refApi.detail.value.nameEn }}<span v-if="refApi.detail.value.nameJa"> · {{ refApi.detail.value.nameJa }}</span></p>
              </div>
              <span class="stamp neutral" v-if="refApi.detail.value.generation">G{{ refApi.detail.value.generation }}</span>
            </header>
            <div class="detail-stats">
              <div><span>常见</span><b class="num">{{ refApi.detail.value.commonCount }}</b></div>
              <div><span>隐藏</span><b class="num">{{ refApi.detail.value.hiddenCount }}</b></div>
              <div><span>持有者</span><b class="num">{{ refApi.detail.value.pokemon?.length || 0 }}</b></div>
            </div>
            <div v-if="refApi.detail.value.note" class="detail-note">{{ refApi.detail.value.note }}</div>
            <section class="detail-sec">
              <h3>短描述</h3>
              <p class="effect-text">{{ refApi.detail.value.description || '暂无短描述。' }}</p>
            </section>
            <section v-if="refApi.detail.value.introduction" class="detail-sec">
              <h3>图鉴介绍</h3>
              <p class="effect-text">{{ refApi.detail.value.introduction }}</p>
            </section>
            <section v-if="refApi.detail.value.effect" class="detail-sec special">
              <h3>完整机制</h3>
              <p class="effect-text preserve">{{ refApi.detail.value.effect }}</p>
            </section>
            <section v-if="refApi.detail.value.basicInfo?.length" class="detail-sec">
              <h3>机制要点</h3>
              <div class="flag-grid">
                <span v-for="b in refApi.detail.value.basicInfo" :key="b" class="flag">{{ b }}</span>
              </div>
            </section>
            <section v-if="abilityHolders(refApi.detail.value).length" class="detail-sec">
              <h3>持有者 <span class="sec-count">{{ abilityHolders(refApi.detail.value).length }}</span></h3>
              <div class="holder-chips">
                <button v-for="h in abilityHolders(refApi.detail.value)" :key="h.no + '-' + h.form" class="holder-chip" @click="emit('select', h.no)">
                  {{ h.name }}<small v-if="h.form"> · {{ h.form }}</small>
                </button>
              </div>
            </section>
          </div>

          <div v-else class="detail-body">
            <header class="detail-head item">
              <span class="detail-typebar" style="--tc: var(--gold)"></span>
              <div class="detail-title">
                <div class="detail-kicker">ITEM {{ refApi.detail.value.key }}</div>
                <h2>{{ refApi.detail.value.nameZh }}</h2>
                <p>{{ refApi.detail.value.nameEn }}<span v-if="refApi.detail.value.nameJa"> · {{ refApi.detail.value.nameJa }}</span></p>
              </div>
              <img v-if="refApi.detail.value.iconUrl" class="item-art" :src="api.asset(refApi.detail.value.iconUrl)" :alt="refApi.detail.value.nameZh" />
            </header>
            <div class="detail-stats">
              <div class="wide"><span>分类路径</span><b>{{ (refApi.detail.value.categoryPath || []).join(' / ') || refApi.detail.value.category }}</b></div>
            </div>
            <section v-if="refApi.detail.value.descriptions?.length" class="detail-sec">
              <h3>完整描述</h3>
              <p v-for="(d, i) in refApi.detail.value.descriptions" :key="i" class="effect-text">{{ d }}</p>
            </section>
            <div v-else class="empty-state">
              <div class="big">暂无道具描述</div>
              <p class="hint">原始数据集中该条目没有说明文本。</p>
            </div>
          </div>
        </section>
      </aside>
    </div>
  </div>
</template>

<style scoped>
.library .page-head { align-items: end; }
.tab-seg button { display: flex; align-items: baseline; gap: 5px; }
.tab-seg small { font-family: var(--font-mono); font-size: 8px; color: var(--ink-4); letter-spacing: .04em; }
.tab-seg button.on small { color: var(--ink-3); }

.lib-grid {
  display: grid;
  grid-template-columns: 236px minmax(0, 1fr) minmax(340px, 410px);
  gap: 12px;
  align-items: start;
}
.lib-filters { display: flex; flex-direction: column; gap: 10px; position: sticky; top: 14px; }
.lib-filters .panel-bd { padding: 12px; display: flex; flex-direction: column; gap: 12px; }
.lib-search { width: 100%; }
.lib-search input { width: 100%; }
.filter-block { display: flex; flex-direction: column; gap: 6px; }
.filter-label { display: flex; align-items: baseline; gap: 5px; font-size: 11px; font-weight: 700; color: var(--ink-2); }
.filter-label span { font-family: var(--font-mono); font-size: 8px; font-weight: 600; color: var(--ink-4); letter-spacing: .04em; }
.type-filter { display: grid; grid-template-columns: repeat(3, 1fr); gap: 3px; }
.type-filter-btn {
  display: flex; align-items: center; justify-content: center;
  min-height: 24px; padding: 2px 3px;
  border: 1px solid var(--line);
  background: var(--surface);
  color: var(--ink-2);
  font-size: 10px; font-weight: 650;
  border-left: 3px solid var(--tc);
  cursor: pointer;
}
.type-filter-btn:hover { background: var(--surface-2); border-color: var(--line-strong); }
.type-filter-btn.on { background: var(--pitch); color: #fff; border-color: var(--pitch); }
.seg.small button { min-height: 27px; padding: 3px 8px; font-size: 10.5px; }
.filter-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 7px; }
.filter-grid.one { grid-template-columns: 1fr; }
.field { display: flex; flex-direction: column; gap: 3px; min-width: 0; }
.field > span { font-family: var(--font-mono); font-size: 8.5px; font-weight: 600; color: var(--ink-3); }
.field select, .field input { width: 100%; height: 29px; font-size: 11px; }
.check { display: flex; align-items: center; gap: 6px; font-size: 11px; color: var(--ink-2); cursor: pointer; }
.check input { width: 13px; height: 13px; accent-color: var(--pitch); }
.filter-note {
  display: flex; gap: 7px; padding: 10px;
  border: 1px dashed var(--line-strong);
  background: var(--surface-2);
  color: var(--ink-3);
  font-size: 10.5px; line-height: 1.5;
}
.filter-note p { margin: 0; }
.filter-note .app-ico { flex: none; margin-top: 1px; }
.filter-toggle { display: none; margin-left: auto; }
.reset { margin-left: auto; }

.lib-list { min-width: 0; overflow: hidden; }
.lib-note { padding: 8px 14px; border-bottom: 1px solid var(--line); background: var(--warn-soft); color: var(--warn); font-size: 11px; }
.lib-rows { max-height: calc(100vh - 212px); overflow-y: auto; transition: opacity .15s; }
.lib-rows.busy { opacity: .55; }
.lib-row {
  display: grid;
  grid-template-columns: 38px minmax(0, 1fr) auto 14px;
  gap: 9px;
  align-items: center;
  width: 100%;
  padding: 8px 13px 8px 10px;
  border: 0; border-bottom: 1px solid var(--line);
  background: transparent;
  text-align: left;
  cursor: pointer;
  transition: background .13s;
}
.lib-row:hover, .lib-row:focus-visible { background: var(--surface-2); outline: none; }
.lib-row.on { background: var(--pitch-wash); box-shadow: inset 3px 0 0 var(--pitch); }
.row-code { font-size: 8.5px; color: var(--ink-4); text-align: right; align-self: start; padding-top: 2px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.row-main { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
.row-name { display: flex; align-items: baseline; gap: 6px; min-width: 0; }
.row-name b { font-size: 12.5px; font-weight: 750; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.row-name small { font-size: 9.5px; color: var(--ink-3); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.mini-tag { flex: none; padding: 0 4px; border: 1px solid var(--line-strong); color: var(--ink-3); font-family: var(--font-mono); font-size: 7.5px; line-height: 13px; }
.mini-tag.full { border-color: var(--pitch); color: var(--pitch); }
.mini-gen { flex: none; font-family: var(--font-mono); font-size: 8px; color: var(--ink-4); }
.row-effect { font-size: 10.5px; color: var(--ink-3); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.row-flags { display: flex; gap: 3px; flex-wrap: wrap; margin-top: 1px; }
.flag {
  display: inline-flex; align-items: center;
  padding: 1px 5px;
  border: 1px solid var(--line);
  background: var(--surface-2);
  color: var(--ink-2);
  font-size: 9px; line-height: 1.35;
}
.flag.more { border-style: dashed; color: var(--ink-4); }
.row-stats { display: flex; flex-direction: column; align-items: flex-end; gap: 1px; font-size: 9px; color: var(--ink-3); white-space: nowrap; min-width: 78px; }
.row-stats span:first-child { font-weight: 700; }
.row-item-icon { width: 26px; height: 26px; display: flex; align-items: center; justify-content: center; background: var(--surface-2); border: 1px solid var(--line); }
.row-item-icon img { max-width: 24px; max-height: 24px; object-fit: contain; }
.row-chev { color: var(--ink-4); }
.lib-row.on .row-chev { color: var(--pitch); }

.pager { display: flex; align-items: center; justify-content: center; gap: 12px; padding: 8px; border-top: 1px solid var(--line); background: var(--surface-2); font-size: 10px; color: var(--ink-3); }

.lib-detail-wrap { position: sticky; top: 14px; min-width: 0; }
.lib-detail { max-height: calc(100vh - 100px); overflow-y: auto; }
.detail-close { display: none; margin-left: auto; }
.detail-body { display: flex; flex-direction: column; }
.detail-head {
  position: relative;
  display: grid;
  grid-template-columns: 4px minmax(0, 1fr) auto;
  gap: 12px;
  align-items: start;
  padding: 14px 14px 12px;
  border-bottom: 1px solid var(--line);
  background: linear-gradient(180deg, var(--surface-2), var(--surface));
}
.detail-typebar { width: 4px; height: 100%; min-height: 48px; background: var(--tc); }
.detail-title { min-width: 0; }
.detail-kicker { font-family: var(--font-mono); font-size: 8px; color: var(--ink-4); letter-spacing: .05em; }
.detail-title h2 { margin: 1px 0 0; font-family: var(--font-disp); font-size: 24px; line-height: 1.05; letter-spacing: -.01em; }
.detail-title p { margin: 3px 0 0; font-size: 10px; color: var(--ink-3); }
.detail-head .type-tag { margin-top: 2px; }
.item-art { width: 44px; height: 44px; object-fit: contain; align-self: center; }
.detail-stats { display: grid; grid-template-columns: repeat(3, 1fr); gap: 1px; background: var(--line); border-bottom: 1px solid var(--line); }
.detail-stats > div { display: flex; flex-direction: column; gap: 1px; padding: 7px 9px; background: var(--surface); min-width: 0; }
.detail-stats > div.wide { grid-column: 1 / -1; }
.detail-stats span { font-family: var(--font-mono); font-size: 8px; color: var(--ink-4); }
.detail-stats b { font-size: 11px; font-weight: 700; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.detail-note { margin: 10px 14px 0; padding: 7px 9px; border-left: 3px solid var(--warn); background: var(--warn-soft); color: var(--warn); font-size: 10.5px; line-height: 1.5; }
.detail-sec { padding: 12px 14px; border-bottom: 1px solid var(--line); }
.detail-sec:last-of-type { border-bottom: 0; }
.detail-sec h3 { display: flex; align-items: baseline; gap: 6px; margin: 0 0 5px; font-size: 11px; font-weight: 800; color: var(--ink); }
.sec-count { font-family: var(--font-mono); font-size: 8.5px; color: var(--ink-4); font-weight: 600; }
.detail-sec.special { background: var(--signal-soft); }
.detail-sec.special h3 { color: var(--signal); }
.effect-text { margin: 0; font-size: 11.5px; line-height: 1.65; color: var(--ink-2); white-space: pre-wrap; }
.effect-text + .effect-text { margin-top: 4px; }
.effect-text.preserve { white-space: pre-line; }
.flag-grid { display: flex; flex-wrap: wrap; gap: 4px; }
.holder-group + .holder-group { margin-top: 8px; }
.holder-label { font-family: var(--font-mono); font-size: 8.5px; color: var(--ink-4); margin-bottom: 4px; }
.holder-label span { color: var(--ink-3); }
.holder-chips { display: flex; flex-wrap: wrap; gap: 4px; }
.holder-chip {
  padding: 2px 6px;
  border: 1px solid var(--line);
  background: var(--surface);
  color: var(--ink-2);
  font-size: 10px; cursor: pointer;
}
.holder-chip small { margin-left: 3px; font-family: var(--font-mono); font-size: 8px; color: var(--ink-4); }
.holder-chip:hover { border-color: var(--pitch); color: var(--pitch); background: var(--pitch-wash); }

@media (max-width: 1240px) {
  .lib-grid { grid-template-columns: 220px minmax(0, 1fr) 340px; }
}
@media (max-width: 1080px) {
  .lib-grid { grid-template-columns: 210px minmax(0, 1fr); }
  .lib-detail-wrap { position: fixed; z-index: 60; top: 0; right: 0; bottom: 0; width: min(430px, 92vw); padding: 10px; background: rgba(13, 23, 18, .32); transform: translateX(105%); transition: transform .22s ease; overflow-y: auto; display: none; }
  .lib-detail-wrap.open { display: block; transform: none; }
  .lib-detail { max-height: none; }
  .detail-close { display: inline-flex; }
}
@media (max-width: 860px) {
  .library .page-head { margin-bottom: 8px; }
  .lib-grid { grid-template-columns: 1fr; }
  .lib-filters { display: none; position: static; }
  .lib-filters.open { display: flex; }
  .filter-toggle { display: inline-flex; }
  .lib-rows { max-height: none; }
  .lib-row { grid-template-columns: 30px minmax(0, 1fr) 14px; }
  .row-stats, .row-item-icon { display: none; }
  .lib-detail-wrap { width: 100vw; }
}
</style>
