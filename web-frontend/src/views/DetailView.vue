<script setup>
import { ref, onMounted, watch } from 'vue'
import { api } from '../api'

const props = defineProps({ no: Number })
const emit = defineEmits(['back'])
const detail = ref(null)
const status = ref('加载中...')
const note = ref('')
const favorite = ref(false)
const tags = ref([])
const tagInput = ref('')
const noteSaved = ref(false)

async function load() {
  if (!props.no) { status.value = '请选择宝可梦'; return }
  status.value = '加载详情中...'
  try {
    detail.value = await api.detail(props.no)
    favorite.value = detail.value.summary.isFavorite || false
    const [n, t] = await Promise.all([
      api.getNote(props.no),
      api.getPokemonTags(props.no),
    ])
    note.value = n || ''
    tags.value = t || []
  } catch (e) {
    status.value = '加载失败: ' + e.message
  }
}

async function toggleFavorite() {
  if (!detail.value) return
  const res = await api.toggleFavorite(detail.value.summary.nationalNo)
  favorite.value = res.isFavorite
}

async function saveNote() {
  if (!detail.value) return
  await api.setNote(detail.value.summary.nationalNo, note.value)
  noteSaved.value = true
  setTimeout(() => noteSaved.value = false, 1500)
}

async function addTag() {
  const t = tagInput.value.trim()
  if (!t || !detail.value) return
  if (!tags.value.includes(t)) tags.value.push(t)
  tagInput.value = ''
  await api.setPokemonTags(detail.value.summary.nationalNo, tags.value)
}

async function removeTag(t) {
  tags.value = tags.value.filter(x => x !== t)
  await api.setPokemonTags(detail.value.summary.nationalNo, tags.value)
}

function imgUrl() {
  if (!detail.value) return ''
  return api.imageUrl(detail.value.summary.nationalNo)
}

function typeClass(type) {
  const map = { '草': 'grass', '火': 'fire', '水': 'water', '电': 'electric',
    '一般': 'normal', '飞行': 'flying', '毒': 'poison', '地面': 'ground',
    '岩石': 'rock', '虫': 'bug', '幽灵': 'ghost', '钢': 'steel',
    '冰': 'ice', '超能力': 'psychic', '龙': 'dragon', '恶': 'dark',
    '妖精': 'fairy', '格斗': 'fighting' }
  return 'type-' + (map[type] || 'normal')
}

onMounted(load)
watch(() => props.no, load)
</script>

<template>
  <div class="detail-page">
    <button class="back" @click="emit('back')">← 返回图鉴</button>

    <div v-if="detail" class="cards">
      <!-- 主卡片：图片 + 基本信息 -->
      <div class="card main-card">
        <div class="main-left">
          <img class="main-img" :src="imgUrl()" :alt="detail.summary.nameZh" />
        </div>
        <div class="main-right">
          <div class="card-top">
            <span class="no">#{{ String(detail.summary.nationalNo).padStart(4, '0') }}</span>
            <span class="gen">第 {{ detail.summary.gen }} 世代</span>
          </div>
          <h1>{{ detail.summary.nameZh }}</h1>
          <div class="en">{{ detail.summary.nameEn }}</div>
          <div class="types">
            <span v-for="t in detail.summary.types" :key="t" :class="typeClass(t)">{{ t }}</span>
          </div>
          <div class="meta">
            <div class="meta-item"><span class="label">身高</span><b>{{ detail.summary.heightCm }} cm</b></div>
            <div class="meta-item"><span class="label">体重</span><b>{{ detail.summary.weightKg }} kg</b></div>
            <div class="meta-item" v-if="detail.summary.category"><span class="label">分类</span><b>{{ detail.summary.category }}</b></div>
            <div class="meta-item" v-if="detail.summary.color"><span class="label">颜色</span><b>{{ detail.summary.color }}</b></div>
          </div>
          <div class="actions">
            <button class="fav-btn" :class="{ active: favorite }" @click="toggleFavorite">
              {{ favorite ? '❤️ 已收藏' : '🤍 收藏' }}
            </button>
          </div>
        </div>
      </div>

      <!-- 种族值卡片 -->
      <div class="card">
        <h3 class="card-title">种族值</h3>
        <div class="stats-table">
          <div class="stats-row" v-for="s in [
            { k: 'HP', v: detail.summary.hp, c: '#ff5959' },
            { k: '攻击', v: detail.summary.attack, c: '#f08030' },
            { k: '防御', v: detail.summary.defense, c: '#f8b800' },
            { k: '特攻', v: detail.summary.spAttack, c: '#6890f0' },
            { k: '特防', v: detail.summary.spDefense, c: '#78c850' },
            { k: '速度', v: detail.summary.speed, c: '#f85888' },
          ]" :key="s.k">
            <span class="stat-name" :style="{ color: s.c }">{{ s.k }}</span>
            <span class="stat-value">{{ s.v }}</span>
            <div class="stat-bar-bg">
              <div class="stat-bar-fill" :style="{ width: Math.min(100, s.v / 255 * 100) + '%', background: s.c }"></div>
            </div>
          </div>
          <div class="stats-row total">
            <span class="stat-name">总和</span>
            <span class="stat-value">{{ detail.summary.statTotal }}</span>
            <div class="stat-bar-bg">
              <div class="stat-bar-fill total" :style="{ width: Math.min(100, detail.summary.statTotal / 780 * 100) + '%' }"></div>
            </div>
          </div>
        </div>
      </div>

      <!-- 标签卡片 -->
      <div class="card">
        <h3 class="card-title">标签</h3>
        <div class="tag-list">
          <span v-for="t in tags" :key="t" class="tag" @click="removeTag(t)">
            {{ t }} <span class="tag-x">×</span>
          </span>
          <span v-if="tags.length === 0" class="tag-empty">还没有标签</span>
        </div>
        <div class="tag-input">
          <input v-model="tagInput" placeholder="添加标签..." @keyup.enter="addTag" />
          <button @click="addTag">添加</button>
        </div>
      </div>

      <!-- 备注卡片 -->
      <div class="card">
        <h3 class="card-title">备注</h3>
        <textarea v-model="note" placeholder="记录你的备注..." rows="3"></textarea>
        <div class="note-actions">
          <button @click="saveNote">保存备注</button>
          <span v-if="noteSaved" class="saved">✓ 已保存</span>
        </div>
      </div>
    </div>

    <div v-else class="empty">{{ status }}</div>
  </div>
</template>

<style scoped>
.detail-page { padding: 20px; max-width: 1000px; margin: 0 auto; }
.back {
  margin-bottom: 14px; padding: 8px 16px; border: 1px solid #d1d5db;
  background: #fff; border-radius: 8px; cursor: pointer; font-size: 14px;
}
.back:hover { background: #f8f9fb; }

.cards { display: flex; flex-direction: column; gap: 16px; }
.card {
  background: #fff; border: 1px solid #e5e7eb; border-radius: 16px; padding: 20px;
  box-shadow: 0 1px 3px rgba(0,0,0,.04);
}
.card-title { font-size: 16px; font-weight: 700; margin-bottom: 14px; color: #1f2430; }

/* 主卡片 */
.main-card { display: flex; gap: 28px; }
.main-left {
  width: 260px; height: 260px; flex-shrink: 0;
  display: flex; align-items: center; justify-content: center;
  background: linear-gradient(135deg, #f8f9fb, #eef2ff);
  border-radius: 14px;
}
.main-img { max-width: 100%; max-height: 100%; object-fit: contain; }
.main-right { flex: 1; min-width: 0; }
.card-top { display: flex; justify-content: space-between; margin-bottom: 6px; }
.no { color: #9ca3af; font-weight: 700; }
.gen { color: #6b7280; font-size: 13px; }
.main-right h1 { font-size: 32px; margin: 0; color: #1f2430; }
.en { color: #6b7280; margin: 4px 0 10px; font-size: 15px; }
.types { display: flex; gap: 6px; margin-bottom: 16px; }
.types span { font-size: 13px; color: #fff; padding: 3px 12px; border-radius: 999px; }
.meta { display: grid; grid-template-columns: repeat(auto-fill, minmax(150px, 1fr)); gap: 10px; }
.meta-item {
  background: #f8f9fb; border-radius: 10px; padding: 10px 12px;
}
.meta-item .label { display: block; font-size: 12px; color: #6b7280; margin-bottom: 2px; }
.meta-item b { font-size: 14px; }
.actions { margin-top: 16px; }
.fav-btn {
  padding: 10px 20px; border: 1px solid #d1d5db; border-radius: 999px;
  background: #fff; cursor: pointer; font-size: 14px;
}
.fav-btn.active { background: #fee2e2; border-color: #fecaca; color: #dc2626; }

/* 种族值表格（横向进度条） */
.stats-table { display: flex; flex-direction: column; gap: 0; }
.stats-row {
  display: grid; grid-template-columns: 60px 50px 1fr; gap: 12px; align-items: center;
  padding: 10px 0; border-bottom: 1px solid #f3f4f6;
}
.stats-row:last-child { border-bottom: none; }
.stat-name { font-size: 14px; color: #6b7280; font-weight: 600; }
.stat-value { font-size: 16px; font-weight: 700; color: #1f2430; text-align: right; }
.stat-bar-bg {
  height: 10px; background: #e5e7eb; border-radius: 999px; overflow: hidden;
}
.stat-bar-fill {
  height: 100%; border-radius: 999px; transition: width .4s ease;
}
.stats-row.total .stat-name { color: #3b6fe0; font-weight: 700; }
.stats-row.total .stat-value { color: #3b6fe0; }
.stats-row.total .stat-bar-fill { background: #3b6fe0; height: 12px; }

/* 标签 */
.tag-list { display: flex; flex-wrap: wrap; gap: 8px; margin-bottom: 12px; }
.tag {
  background: #eef2ff; color: #3b6fe0; padding: 5px 12px; border-radius: 999px;
  font-size: 13px; cursor: pointer;
}
.tag-x { margin-left: 4px; opacity: .6; }
.tag-empty { color: #9ca3af; font-size: 13px; }
.tag-input { display: flex; gap: 8px; }
.tag-input input { flex: 1; padding: 8px 12px; border: 1px solid #d1d5db; border-radius: 8px; }
.tag-input button { padding: 8px 16px; border: 1px solid #d1d5db; border-radius: 8px; background: #fff; cursor: pointer; }

/* 备注 */
textarea {
  width: 100%; padding: 10px; border: 1px solid #d1d5db; border-radius: 10px;
  font-family: inherit; font-size: 14px; resize: vertical;
}
.note-actions { display: flex; align-items: center; gap: 10px; margin-top: 10px; }
.note-actions button { padding: 8px 16px; border: 1px solid #d1d5db; border-radius: 8px; background: #fff; cursor: pointer; }
.saved { color: #10b981; font-size: 13px; }

.empty { color: #9ca3af; text-align: center; margin-top: 60px; }

@media (max-width: 640px) {
  .main-card { flex-direction: column; }
  .main-left { width: 100%; height: 200px; }
}
</style>
