<script setup>
import { ref, onMounted } from 'vue'
import { api } from '../api'

const emit = defineEmits(['select'])
const items = ref([])
const total = ref(0)
const search = ref('')
const sortBy = ref('no')
const descending = ref(false)
const typeFilter = ref('')
const types = ref([])
const status = ref('加载中...')

async function load() {
  status.value = '加载中...'
  try {
    const data = await api.list({
      search: search.value,
      sortBy: sortBy.value,
      descending: descending.value,
    })
    items.value = data.items || []
    total.value = data.total || 0
    status.value = `共 ${total.value} 只宝可梦`
    // 收集所有属性用于筛选
    const set = new Set()
    for (const p of items.value) for (const t of p.types || []) set.add(t)
    types.value = [...set].sort()
  } catch (e) {
    status.value = '加载失败: ' + e.message
  }
}

const sortOptions = [
  { key: 'no', label: '编号' },
  { key: 'name_zh', label: '中文名' },
  { key: 'name_en', label: '英文名' },
  { key: 'stat_total', label: '种族值' },
  { key: 'hp', label: 'HP' },
  { key: 'attack', label: '攻击' },
  { key: 'defense', label: '防御' },
  { key: 'sp_attack', label: '特攻' },
  { key: 'sp_defense', label: '特防' },
  { key: 'speed', label: '速度' },
]

function onSearch() { load() }
function onTypeFilter() {
  if (typeFilter.value && typeFilter.value !== '全部') {
    items.value = items.value.filter(p => (p.types || []).includes(typeFilter.value))
  } else {
    load()
  }
}
function toggleDesc() { descending.value = !descending.value; load() }

function thumbUrl(no) { return api.imageUrl(no) }

function typeClass(type) {
  const map = { '草': 'grass', '火': 'fire', '水': 'water', '电': 'electric',
    '一般': 'normal', '飞行': 'flying', '毒': 'poison', '地面': 'ground',
    '岩石': 'rock', '虫': 'bug', '幽灵': 'ghost', '钢': 'steel',
    '冰': 'ice', '超能力': 'psychic', '龙': 'dragon', '恶': 'dark',
    '妖精': 'fairy', '格斗': 'fighting' }
  return 'type-' + (map[type] || 'normal')
}

onMounted(load)
</script>

<template>
  <div class="pokedex-page">
    <div class="toolbar">
      <input v-model="search" placeholder="搜索名称或编号..." @keyup.enter="onSearch" />
      <select v-model="sortBy" @change="onSearch">
        <option v-for="opt in sortOptions" :key="opt.key" :value="opt.key">{{ opt.label }}</option>
      </select>
      <select v-model="typeFilter" @change="onTypeFilter">
        <option value="">全部属性</option>
        <option v-for="t in types" :key="t" :value="t">{{ t }}</option>
      </select>
      <button @click="toggleDesc">{{ descending ? '⬇️ 降序' : '⬆️ 升序' }}</button>
      <button class="primary" @click="onSearch">搜索</button>
      <span class="status">{{ status }}</span>
    </div>

    <div class="card-grid">
      <div v-for="p in items" :key="p.nationalNo" class="card" @click="emit('select', p.nationalNo)">
        <div class="card-head">
          <span class="card-no">#{{ String(p.nationalNo).padStart(4, '0') }}</span>
          <span v-if="p.isFavorite" class="fav">❤️</span>
        </div>
        <img class="card-img" :src="thumbUrl(p.nationalNo)" :alt="p.nameZh" loading="lazy" />
        <div class="card-name">{{ p.nameZh }}</div>
        <div class="card-en">{{ p.nameEn }}</div>
        <div class="card-types">
          <span v-for="t in p.types" :key="t" :class="typeClass(t)">{{ t }}</span>
        </div>
        <div class="card-stats">
          <span>种族值 {{ p.statTotal }}</span>
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.pokedex-page { padding: 16px; }
.toolbar {
  display: flex; gap: 8px; align-items: center; margin-bottom: 16px; flex-wrap: wrap;
  background: #fff; padding: 12px; border-radius: 12px; border: 1px solid #e5e7eb;
  position: sticky; top: 0; z-index: 10;
}
.toolbar input {
  flex: 1; min-width: 180px; padding: 8px 12px; border: 1px solid #d1d5db; border-radius: 8px; font-size: 14px;
}
.toolbar select { padding: 8px; border: 1px solid #d1d5db; border-radius: 8px; }
.toolbar button {
  padding: 8px 16px; border: 1px solid #d1d5db; border-radius: 8px; background: #fff; cursor: pointer;
}
.toolbar button.primary { background: #3b6fe0; color: #fff; border-color: #3b6fe0; }
.status { font-size: 12px; color: #6b7280; margin-left: auto; }

/* 响应式卡片网格：自适应宽度 */
.card-grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(180px, 1fr));
  gap: 14px;
}
.card {
  background: #fff; border: 1px solid #e5e7eb; border-radius: 14px;
  padding: 14px; text-align: center; cursor: pointer;
  transition: transform .15s, box-shadow .15s, border-color .15s;
}
.card:hover {
  transform: translateY(-3px);
  box-shadow: 0 6px 16px rgba(59,111,224,.12);
  border-color: #3b6fe0;
}
.card-head { display: flex; justify-content: space-between; align-items: center; }
.card-no { font-size: 12px; color: #9ca3af; font-weight: 600; }
.fav { font-size: 13px; }
.card-img {
  width: 110px; height: 110px; object-fit: contain; margin: 10px auto 8px;
  display: block; border-radius: 10px; background: #f8f9fb;
}
.card-name { font-size: 16px; font-weight: 700; color: #1f2430; }
.card-en { font-size: 12px; color: #6b7280; margin-top: 2px; }
.card-types { display: flex; gap: 4px; justify-content: center; margin-top: 8px; }
.card-types span { font-size: 11px; color: #fff; padding: 2px 8px; border-radius: 999px; }
.card-stats { margin-top: 8px; font-size: 12px; color: #6b7280; }

.type-grass { background: #78c850; }
.type-fire { background: #f08030; }
.type-water { background: #6890f0; }
.type-electric { background: #f8b800; }
.type-normal { background: #a8a878; }
.type-flying { background: #a890f0; }
.type-poison { background: #a040a0; }
.type-ground { background: #e0c068; }
.type-rock { background: #b8a038; }
.type-bug { background: #a8b820; }
.type-ghost { background: #705898; }
.type-steel { background: #b8b8d0; }
.type-ice { background: #98d8d8; }
.type-psychic { background: #f85888; }
.type-dragon { background: #7038f8; }
.type-dark { background: #705848; }
.type-fairy { background: #ee99ac; }
.type-fighting { background: #c03028; }
</style>
