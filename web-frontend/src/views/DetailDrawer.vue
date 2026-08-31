<script setup>
import { ref, computed, watch, onMounted } from 'vue'
const props = defineProps({ no: { type: Number, default: 0 } })
const emit = defineEmits(['close', 'select'])
const detail = ref(null), status = ref('加载中...'), formIdx = ref(0)
const abilityDesc = ref({}), usageData = ref(null)
const api = { imageUrl: no => `http://localhost:5000/api/pokemon/${no}/image` }
function apiUrl(u) { return u && u.startsWith('http') ? u : 'http://localhost:5000' + (u || '') }
async function loadAbilityDesc() {
  try {
    const r = await fetch('http://localhost:5000/api/battle/abilities').then(x => x.json())
    const map = {}
    for (const a of (r.items || [])) map[a.nameZh] = a.description
    abilityDesc.value = map
  } catch {}
}
async function loadUsage() {
  usageData.value = null
  if (!detail.value) return
  // 优先 op.gg 冠军数据（含搭档宝可梦），HOME 只作兜底
  try {
    const g = await fetch(`http://localhost:5000/api/battle/opgg-usage?no=${detail.value.summary.nationalNo}`).then(x => x.json())
    if (g && g.found) { usageData.value = g.data; return }
  } catch {}
  try {
    const u = await fetch(`http://localhost:5000/api/battle/usage?no=${detail.value.summary.nationalNo}&form=${formIdx.value}`).then(x => x.json())
    if (u && u.found) usageData.value = u.data
  } catch {}
}
async function load() {
  if (!props.no) { status.value = '请选择宝可梦'; return }
  loadAbilityDesc()
  status.value = '加载中...'
  try {
    const d = await fetch(`http://localhost:5000/api/pokemon/${props.no}`).then(x => x.json())
    detail.value = d; status.value = ''; formIdx.value = 0
    loadUsage()
  } catch { status.value = '加载失败' }
}
watch(formIdx, () => loadUsage())
watch(() => props.no, () => { formIdx.value = 0; load() })
onMounted(load)
const curForm = computed(() => detail.value?.forms?.[formIdx.value])
const statsData = computed(() => {
  const s = detail.value?.stats?.[formIdx.value]
  if (!s) return null
  return { hp: s.hp, atk: s.atk, def: s.def, spa: s.spa, spd: s.spd, spe: s.spe, total: (s.hp || 0) + (s.atk || 0) + (s.def || 0) + (s.spa || 0) + (s.spd || 0) + (s.spe || 0) }
})
const curAbilities = computed(() => {
  const f = curForm.value
  if (f && f.abilities?.length) return f.abilities.map(a => a.name + (a.isHidden ? '（隐藏）' : ''))
  return detail.value?.summary?.abilities || []
})
const cleanName = s => (s || '').replace('（隐藏）', '')
const curTypes = computed(() => (curForm.value?.types || detail.value?.summary?.types || []).map(t => typeof t === 'string' ? t : t.name))
const TC = { '一般':'#9fa19f','火':'#e8622c','水':'#2f80ed','电':'#f4d23c','草':'#3fa129','冰':'#3fd8ff','格斗':'#bf5548','毒':'#9141cb','地面':'#d97845','飞行':'#8fa8dd','超能力':'#ef4179','虫':'#8cb230','岩石':'#b6a136','幽灵':'#6a5d9c','龙':'#4f60e2','恶':'#5a5465','钢':'#6fa8b8','妖精':'#ef8fb0' }
const tc = t => TC[t] || '#9ca3af'
function typeBg(type) {
  const c = TC[type] || '#9ca3af'
  const n = parseInt(c.slice(1), 16)
  const r = (n >> 16) & 255, g = (n >> 8) & 255, b = n & 255
  return `rgba(${r}, ${g}, ${b}, 0.12)`
}
const allMoves = computed(() => {
  const d = detail.value
  if (!d) return []
  const seen = new Set(), out = []
  for (const k of ['learnableMoves', 'machineMoves', 'eggMoves'])
    for (const m of (d[k] || []))
      if (!seen.has(m.name)) { seen.add(m.name); out.push(m) }
  return out
})
</script>

<template>
  <div class="overlay" @click.self="emit('close')">
    <div class="drawer">
      <button class="close" @click="emit('close')">✕</button>
      <div v-if="detail" class="drawer-content">
        <div class="top">
          <img class="main-img" :src="formIdx === 0 ? api.imageUrl(detail.summary.nationalNo) : apiUrl(curForm?.image)" :alt="detail.summary.nameZh" />
          <div class="info">
            <div class="no">#{{ String(detail.summary.nationalNo).padStart(4, '0') }}</div>
            <h1>{{ detail.summary.nameZh }}</h1>
            <div class="en">{{ detail.summary.nameEn }}</div>
            <div class="form-tabs" v-if="(detail.forms || []).length > 1">
              <button v-for="(f, fi) in detail.forms" :key="fi" :class="{ active: formIdx === fi }" @click="formIdx = fi">{{ f.name || '原始形态' }}</button>
            </div>
            <div class="chips">
              <span v-for="t in curTypes" :key="t" class="tchip" :style="{ background: tc(t) }">{{ t }}</span>
            </div>
          </div>
        </div>

        <div class="section" v-if="curAbilities.length">
          <h4>特性</h4>
          <div class="abilities">
            <div v-for="a in curAbilities" :key="a" class="ability-item">
              <span class="ability">{{ a }}</span>
              <span class="ability-desc" v-if="abilityDesc[cleanName(a)]">{{ abilityDesc[cleanName(a)] }}</span>
            </div>
          </div>
        </div>

        <div class="section" v-if="statsData">
          <h4>种族值 <small class="form-tag">{{ curForm?.name || '原始形态' }}</small></h4>
          <div class="stats">
            <div class="stat" v-for="(lab, k) in { hp: 'HP', atk: '攻击', def: '防御', spa: '特攻', spd: '特防', spe: '速度' }" :key="k">
              <span class="sl">{{ lab }}</span>
              <span class="sv">{{ statsData[k] }}</span>
              <div class="bar"><div class="fill" :class="'k-' + k" :style="{ width: (Number(statsData[k]) || 0) / 2 + '%' }"></div></div>
            </div>
            <div class="stat total"><span class="sl">合计</span><span class="sv">{{ statsData.total }}</span></div>
          </div>
        </div>

        <div class="usage" v-if="usageData">
          <h4>📊 对战数据（冠军）</h4>
          <div class="u-sec" v-if="(usageData.moves || []).length">
            <span class="u-lbl">招式使用率</span>
            <div v-for="(m, mi) in (usageData.moves || []).slice(0, 8)" :key="m.name" class="u-row">
              <span class="u-name">{{ m.name }}</span>
              <div class="u-bar"><div :class="'g' + Math.min(mi + 1, 4)" :style="{ width: (m.val ?? m.pct) + '%' }"></div></div>
              <span class="u-val">{{ m.val ?? m.pct }}%</span>
            </div>
          </div>
          <div class="u-cols">
            <div class="u-card" v-if="(usageData.items || []).length">
              <span class="u-lbl">道具</span>
              <div v-for="(i, ii) in usageData.items.slice(0, 5)" :key="i.name" class="u-row">
                <span class="u-name">{{ i.name }}</span>
                <div class="u-bar"><div :class="'g' + Math.min(ii + 1, 4)" :style="{ width: (i.val ?? i.pct) + '%' }"></div></div>
                <span class="u-val">{{ i.val ?? i.pct }}%</span>
              </div>
            </div>
            <div class="u-card" v-if="(usageData.natures || []).length">
              <span class="u-lbl">性格</span>
              <div v-for="(i, ii) in usageData.natures.slice(0, 5)" :key="i.name" class="u-row">
                <span class="u-name">{{ i.name }}</span>
                <div class="u-bar"><div :class="'g' + Math.min(ii + 1, 4)" :style="{ width: (i.val ?? i.pct) + '%' }"></div></div>
                <span class="u-val">{{ i.val ?? i.pct }}%</span>
              </div>
            </div>
            <div class="u-card" v-if="(usageData.abilities || []).length">
              <span class="u-lbl">特性使用率</span>
              <div v-for="(i, ii) in usageData.abilities.slice(0, 5)" :key="i.name" class="u-row">
                <span class="u-name">{{ i.name }}</span>
                <div class="u-bar"><div :class="'g' + Math.min(ii + 1, 4)" :style="{ width: (i.val ?? i.pct) + '%' }"></div></div>
                <span class="u-val">{{ i.val ?? i.pct }}%</span>
              </div>
            </div>
          </div>
          <div class="u-sec" v-if="(usageData.evs || []).length">
            <span class="u-lbl">努力值配置</span>
            <div v-for="(e, ei) in usageData.evs.slice(0, 2)" :key="ei" class="ev-card">
              <span class="ev-pct">{{ e.pct }}%</span>
              <span v-for="(v, k) in e.spread" :key="k" class="ev"><b>{{ k }}</b>{{ v }}</span>
            </div>
          </div>
          <div class="u-sec" v-if="(usageData.partners || []).length">
            <span class="u-lbl">搭档宝可梦</span>
            <div class="u-team-grid">
              <div v-for="(p, ti) in usageData.partners" :key="p.name" class="u-mate-card" @click="p.no && emit('select', p.no)">
                <span class="u-mate-rank">{{ ti + 1 }}</span>
                <img class="u-mate-img" :src="'http://localhost:5000/img/dex/' + (p.no || '') + '.png'" loading="lazy" @error="e => e.target.style.display = 'none'"/>
                <span class="u-mate-name">{{ p.name }}</span>
              </div>
            </div>
          </div>
        </div>

        <div class="section">
          <h4>招式 <small class="form-tag">{{ allMoves.length }} 个</small></h4>
          <div class="moves">
            <div v-for="m in allMoves" :key="m.name" class="move" :style="{ borderColor: tc(m.type), background: typeBg(m.type) }">
              <div class="mv-type" :style="{ background: tc(m.type) }">{{ m.type }}</div>
              <div class="mv-main">
                <div class="mv-top">
                  <span class="mn">{{ m.name }}</span>
                  <span class="cat" :class="'c-' + (m.category || '其他')">{{ m.category }}</span>
                  <span v-if="m.level && m.level !== '0'" class="lv">Lv.{{ m.level }}</span>
                </div>
                <div class="mv-meta">
                  <span class="meta-chip pw" :style="{ borderColor: tc(m.type), color: tc(m.type) }" v-if="m.power">{{ m.power }}</span>
                  <span class="meta-chip" :style="{ borderColor: tc(m.type), color: tc(m.type) }" v-if="m.accuracy">命中{{ m.accuracy }}</span>
                  <span class="meta-chip" :style="{ borderColor: tc(m.type), color: tc(m.type) }" v-if="m.pp">PP{{ m.pp }}</span>
                </div>
                <div class="mv-tags" v-if="m.effectTags && m.effectTags.length">
                  <span v-for="tag in m.effectTags" :key="tag" class="etag" :style="{ background: tc(m.type) }">{{ tag }}</span>
                </div>
                <div class="mv-desc" v-if="m.description">{{ m.description }}</div>
              </div>
            </div>
          </div>
        </div>
      </div>
      <div v-else class="empty">{{ status }}</div>
    </div>
  </div>
</template>

<style scoped>
.overlay { position: fixed; inset: 0; background: rgba(15,23,42,.55); backdrop-filter: blur(4px); display: flex; align-items: center; justify-content: center; z-index: 100; padding: 24px; }
.drawer { background: #fff; width: min(1120px, 96vw); max-height: 92vh; border-radius: 20px; box-shadow: 0 24px 60px rgba(0,0,0,.25); position: relative; overflow-y: auto; animation: pop .18s ease-out; }
@keyframes pop { from { transform: scale(.96); opacity: .6; } to { transform: scale(1); opacity: 1; } }
.close { position: sticky; float: right; top: 8px; right: 8px; z-index: 5; border: 0; background: #f3f4f6; border-radius: 50%; width: 30px; height: 30px; cursor: pointer; font-size: 14px; }
.drawer-content { padding: 20px; color: #1f2430; }
.empty { padding: 60px; text-align: center; color: #9ca3af; }
.top { display: flex; gap: 20px; align-items: center; }
.main-img { width: 140px; height: 140px; object-fit: contain; background: #f6f8fb; border-radius: 16px; }
.no { color: #9ca3af; font-size: 13px; }
h1 { margin: 0; font-size: 24px; }
.en { color: #6b7280; font-size: 13px; }
.chips { display: flex; gap: 6px; margin-top: 8px; }
.tchip { color: #fff; font-size: 11px; padding: 2px 10px; border-radius: 999px; }
.form-tabs { display: flex; flex-wrap: wrap; gap: 6px; margin-top: 8px; }
.form-tabs button { border: 1px solid #d1d5db; background: #fff; border-radius: 999px; padding: 3px 12px; font-size: 12px; cursor: pointer; }
.form-tabs button.active { background: #3b6fe0; color: #fff; border-color: #3b6fe0; }
.section { margin-top: 18px; }
.section h4 { margin: 0 0 8px; font-size: 15px; }
.form-tag { color: #3b6fe0; font-size: 12px; font-weight: 600; }
.abilities { display: flex; flex-direction: column; gap: 6px; }
.ability-item { display: flex; flex-direction: column; background: #f0f4ff; border: 1px solid #dbe3ff; border-radius: 10px; padding: 8px 12px; }
.ability { font-weight: 700; font-size: 13.5px; }
.ability-desc { font-size: 12.5px; color: #4b5563; margin-top: 2px; line-height: 1.5; }
.stats { display: flex; flex-direction: column; gap: 6px; }
.stat { display: grid; grid-template-columns: 56px 48px 1fr; gap: 10px; align-items: center; background: #f8fafc; border-radius: 8px; padding: 6px 12px; font-size: 14px; }
.sl { color: #6b7280; font-weight: 700; } .sv { font-weight: 800; text-align: right; }
.bar { background: #e2e8f0; border-radius: 5px; height: 14px; overflow: hidden; }
.fill { height: 100%; border-radius: 5px; }
.fill.k-hp { background: linear-gradient(90deg,#ff7875,#d9363e); }
.fill.k-atk { background: linear-gradient(90deg,#ffa940,#d46b08); }
.fill.k-def { background: linear-gradient(90deg,#ffd666,#d48806); }
.fill.k-spa { background: linear-gradient(90deg,#69c0ff,#1890ff); }
.fill.k-spd { background: linear-gradient(90deg,#95de64,#389e0d); }
.fill.k-spe { background: linear-gradient(90deg,#b37feb,#531dab); }
.stat.total { font-weight: 800; }
.usage { margin-top: 18px; background: linear-gradient(180deg,#f5f7ff,#eef2ff); border: 1px solid #dbe3ff; border-radius: 14px; padding: 14px 16px; }
.usage h4 { margin: 0 0 10px; font-size: 15px; }
.u-sec { margin-bottom: 12px; }
.u-lbl { display: block; font-size: 12px; color: #5b6b8c; margin-bottom: 5px; font-weight: 800; letter-spacing: .5px; }
.u-row { display: grid; grid-template-columns: 110px 1fr 48px; gap: 8px; align-items: center; margin-bottom: 4px; font-size: 12.5px; }
.u-name { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; font-weight: 600; }
.u-bar { background: #e4e8f3; border-radius: 5px; height: 12px; overflow: hidden; }
.u-bar div { height: 100%; border-radius: 4px; }
.u-bar div.g1 { background: linear-gradient(90deg,#ff8787,#ef4444); }
.u-bar div.g2 { background: linear-gradient(90deg,#ffb74d,#f97316); }
.u-bar div.g3 { background: linear-gradient(90deg,#ffe066,#eab308); }
.u-bar div.g4 { background: linear-gradient(90deg,#81e6d9,#14b8a6); }
.u-val { text-align: right; font-weight: 800; color: #3b6fe0; }
.u-cols { display: grid; grid-template-columns: repeat(auto-fit, minmax(240px, 1fr)); gap: 10px; margin-bottom: 10px; }
.u-card { background: #fff; border-radius: 10px; padding: 10px 12px; box-shadow: 0 1px 3px rgba(59,110,224,.1); }
.ev-card { display: flex; flex-wrap: wrap; gap: 10px; background: #fff; border-radius: 10px; padding: 8px 12px; margin-bottom: 6px; font-size: 12.5px; box-shadow: 0 1px 3px rgba(59,110,224,.1); }
.ev-pct { font-weight: 800; color: #3b6fe0; }
.ev b { color: #64748b; font-weight: 700; margin-right: 3px; }
.u-team-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(130px, 1fr)); gap: 8px; }
.u-mate-card { display: flex; align-items: center; gap: 8px; background: #fff; border-radius: 10px; padding: 6px 10px; box-shadow: 0 1px 3px rgba(59,110,224,.12); border: 1px solid #e0e7ff; cursor: pointer; }
.u-mate-rank { font-weight: 800; color: #9ca3af; font-size: 12px; min-width: 16px; }
.u-mate-img { width: 34px; height: 34px; object-fit: contain; background: #f6f8fb; border-radius: 8px; }
.u-mate-name { font-size: 12.5px; font-weight: 600; }
.moves { display: grid; grid-template-columns: repeat(2, 1fr); gap: 8px; }
.move { display: flex; gap: 12px; align-items: flex-start; border-radius: 12px; padding: 10px 14px; font-size: 13px; border: 2px solid #cbd5e1; box-shadow: 0 1px 3px rgba(0,0,0,.06); }
.mv-type { color: #fff; font-size: 11px; padding: 4px 8px; border-radius: 8px; min-width: 32px; text-align: center; font-weight: 800; box-shadow: 0 1px 2px rgba(0,0,0,.2); }
.mv-main { flex: 1; min-width: 0; }
.mv-top { display: flex; gap: 8px; align-items: center; flex-wrap: wrap; }
.mn { font-weight: 800; font-size: 15px; }
.cat { font-size: 11px; font-weight: 700; border-radius: 5px; padding: 1px 8px; color: #fff; }
.c-物理 { background: #ef4444; }
.c-特殊 { background: #3b82f6; }
.c-状态 { background: #8b5cf6; }
.lv { font-size: 11px; color: #9ca3af; font-weight: 600; }
.mv-meta { display: flex; gap: 8px; margin-top: 5px; flex-wrap: wrap; align-items: center; }
.meta-chip { font-size: 11px; font-weight: 700; border: 1.5px solid; border-radius: 6px; padding: 1px 8px; }
.meta-chip.pw { font-size: 17px; font-weight: 900; border-width: 2px; border-radius: 8px; padding: 2px 12px; min-width: 40px; text-align: center; background: rgba(255,255,255,.6); }
.mv-tags { display: flex; gap: 5px; flex-wrap: wrap; margin-top: 5px; }
.etag { color: #fff; font-size: 10px; font-weight: 700; border-radius: 999px; padding: 2px 9px; }
.mv-desc { margin-top: 5px; font-size: 12.5px; color: #374151; line-height: 1.55; }
</style>
