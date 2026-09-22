<script setup>
import { ref, computed, watch, onMounted } from 'vue'
import AppIcon from '../components/AppIcon.vue'
import { typeColor } from '../theme/types'
const emit = defineEmits(['select'])
const roster = ref([])
const attacker = ref(null), allMoves = ref([]), selMoves = ref([])
const atkPreset = ref('max'), defPreset = ref('bulky'), weather = ref('')
const atkBoost = ref(0)
const atkNature = ref(''), customOn = ref(false)
const evText = ref({ hp: '', atk: '', def: '', spa: '', spd: '', spe: '' })
const baseText = ref({ hp: '', atk: '', def: '', spa: '', spd: '', spe: '' })
const EV_NAMES = [['hp', 'HP'], ['atk', '攻击'], ['def', '防御'], ['spa', '特攻'], ['spd', '特防'], ['spe', '速度']]
const NATURES = [
  ['', '无性格修正'], ['adamant', '固执(攻↑特攻↓)'], ['modest', '内敛(特攻↑攻↓)'],
  ['jolly', '爽朗(速↑特攻↓)'], ['timid', '胆小(速↑攻↓)'], ['bold', '大胆(防↑攻↓)'],
  ['impish', '淘气(防↑特攻↓)'], ['calm', '温和(特防↑攻↓)'], ['careful', '慎重(特防↑攻↓)'],
  ['naive', '天真(速↑特防↓)'], ['hasty', '急躁(速↑防↓)'],
]
function numDict(d) {
  const out = {}
  let any = false
  for (const [k, v] of Object.entries(d)) if (v !== '' && v !== null && !isNaN(+v)) { out[k] = +v; any = true }
  return any ? out : null
}
const res = ref(null), tab = ref('not'), loading = ref(false)
async function load() {
  roster.value = (await fetch('http://localhost:5000/api/battle/roster').then(x => x.json())).items || []
}
async function pick(s) {
  attacker.value = s
  const d = await fetch(`http://localhost:5000/api/pokemon/${s.no}`).then(x => x.json())
  const seen = new Set(), list = []
  for (const k of ['learnableMoves', 'machineMoves', 'eggMoves'])
    for (const m of (d[k] || [])) {
      const pw = parseInt(m.power)
      if (pw > 0 && !seen.has(m.name)) { seen.add(m.name); list.push(m) }
    }
  // 默认选 op.gg 最常用 4 招，没有则本系高威力
  allMoves.value = list.slice(0, 24)
  let defNos = []
  try {
    const g = await fetch(`http://localhost:5000/api/battle/opgg-usage?no=${s.no}`).then(x => x.json())
    if (g && g.found) {
      const top = (g.data.moves || []).slice(0, 4)
      defNos = top.map(t => list.find(m => m.name === t.name)).filter(Boolean).map(m => m.moveNo)
    }
  } catch {}
  if (!defNos.length) {
    const types = (s.types || '').split(',')
    list.sort((a, b) => (types.includes(b.type) ? 1 : 0) - (types.includes(a.type) ? 1 : 0) || (parseInt(b.power) - parseInt(a.power)))
    defNos = list.slice(0, 4).map(m => m.moveNo)
  }
  selMoves.value = defNos.slice(0, 4)
}
async function run() {
  if (!attacker.value) return
  loading.value = true
  try {
    const body = {
      attackerNo: attacker.value.no, attackerForm: attacker.value.formIdx || 0,
      moveNos: selMoves.value, level: 50, atkPreset: atkPreset.value, defPreset: defPreset.value,
      weather: weather.value || null, atkBoost: +atkBoost.value,
    }
    if (customOn.value) {
      const evs = numDict(evText.value), base = numDict(baseText.value)
      if (evs) body.atkSp = Object.fromEntries(Object.entries(evs).map(([k, v]) => [k, Math.min(32, Math.max(0, v))]))
      if (atkNature.value) body.atkNature = atkNature.value
      if (base) body.atkBase = base
    }
    const d = await fetch('http://localhost:5000/api/battle/coverage-duel', {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body)
    }).then(x => x.json())
    res.value = d
  } catch {}
  loading.value = false
}
const koList = computed(() => (res.value?.targets || []).filter(t => t.win))
const notList = computed(() => (res.value?.targets || []).filter(t => !t.win))
const imgSrc = no => `http://localhost:5000/img/dex/${no}.png`
watch(selMoves, v => { if (v.length > 4) selMoves.value = v.slice(0, 4) })
onMounted(load)
</script>

<template>
  <div class="cov">
    <header class="page-hd">
      <div class="ph-tx">
        <div class="kicker">COVERAGE</div>
        <h1>打击面计算器</h1>
        <p class="sub">两回合内能否击败对手，逐只给出最佳招式与剩余 HP</p>
      </div>
      <div class="ph-act">
        <button class="btn primary" :disabled="loading || !attacker" @click="run()">
          <AppIcon name="target" :size="15" />
          {{ loading ? '计算中…' : '计算打击面' }}
        </button>
      </div>
    </header>

    <div class="layout">
      <!-- ============ 左：配置区 ============ -->
      <div class="cfg">
        <!-- ① 攻击方 -->
        <section class="panel">
          <div class="panel-hd"><span class="dot"></span>攻击方</div>
          <div class="panel-bd">
            <select v-model="attacker" @change="pick(attacker)">
              <option :value="null" disabled>选择宝可梦（含形态）</option>
              <option v-for="s in roster" :key="s.no + '-' + s.formIdx" :value="s">{{ s.name }}</option>
            </select>
            <div v-if="attacker" class="atk-prev">
              <span class="atk-art">
                <img :src="imgSrc(attacker.no)" :alt="attacker.name" loading="lazy" @error="e => e.target.style.display='none'"/>
              </span>
              <div class="atk-meta">
                <div class="atk-nm">{{ attacker.name }}</div>
                <div class="chips">
                  <span
                    v-for="t in (attacker.types || '').split(',').filter(Boolean)" :key="t"
                    class="tchip" :style="{ background: typeColor(t) }"
                  >{{ t }}</span>
                </div>
              </div>
            </div>
            <p v-else class="mini-hint">尚未选择攻击方</p>
          </div>
        </section>

        <!-- ② 招式 -->
        <section class="panel">
          <div class="panel-hd">
            <span class="dot"></span>招式
            <span class="hd-note"><b class="num">{{ selMoves.length }}</b> / 4</span>
          </div>
          <div class="panel-bd">
            <div v-if="allMoves.length" class="moves">
              <label
                v-for="m in allMoves" :key="m.moveNo"
                class="mv-card" :class="{ on: selMoves.includes(m.moveNo) }"
              >
                <input class="mv-in" type="checkbox" :value="m.moveNo" v-model="selMoves"/>
                <span class="mv-ty" :style="{ background: typeColor(m.type) }"></span>
                <span class="mv-tx">
                  <b>{{ m.name }}</b>
                  <small>
                    <i :style="{ color: typeColor(m.type) }">{{ m.type }}</i>
                    <span>威力 <b class="num">{{ m.power }}</b></span>
                  </small>
                </span>
              </label>
            </div>
            <div v-else class="mini-hint">先选择攻击方，即可载入可用招式</div>
          </div>
        </section>

        <!-- ③ 参数 -->
        <section class="panel">
          <div class="panel-hd"><span class="dot"></span>参数</div>
          <div class="panel-bd">
            <div class="frm">
              <label class="fld"><span>攻方配置</span>
                <select v-model="atkPreset"><option value="max">满攻(SP32+10%)</option><option value="none">无 SP</option></select>
              </label>
              <label class="fld"><span>防守方</span>
                <select v-model="defPreset"><option value="bulky">耐久(SP32+双防17)</option><option value="hp32">HP32</option>
                  <option value="physwall">物盾(HP32+防32)</option><option value="spcwall">特盾(HP32+特防32)</option>
                  <option value="physical">物攻(HP32+攻32)</option><option value="special">特攻(HP32+特攻32)</option>
                  <option value="speedy">速攻(HP32+速32)</option><option value="none">无 SP</option></select>
              </label>
              <label class="fld"><span>天气</span>
                <select v-model="weather"><option value="">无</option><option value="sun">晴天</option><option value="rain">下雨</option></select>
              </label>
              <label class="fld"><span>强化</span>
                <select v-model="atkBoost"><option :value="0">无</option><option :value="1">+1</option><option :value="2">+2</option></select>
              </label>
            </div>

            <label class="custom-toggle">
              <input type="checkbox" v-model="customOn" />
              <span>自定义 SP / 性格 / 种族值</span>
              <AppIcon class="ct-chev" :name="customOn ? 'chev-down' : 'chev-right'" :size="14" />
            </label>

            <div v-if="customOn" class="custom-box">
              <label class="fld"><span>性格</span>
                <select v-model="atkNature">
                  <option v-for="[v, label] in NATURES" :key="v" :value="v">{{ label }}</option>
                </select>
              </label>
              <div class="mini-grid">
                <span class="mini-hd">SP(0-32)</span>
                <label v-for="[k, label] in EV_NAMES" :key="'ev-' + k">
                  {{ label }}<input v-model="evText[k]" type="number" min="0" max="32" placeholder="0" />
                </label>
              </div>
              <div class="mini-grid">
                <span class="mini-hd">种族值覆盖(留空=用图鉴值)</span>
                <label v-for="[k, label] in EV_NAMES" :key="'bs-' + k">
                  {{ label }}<input v-model="baseText[k]" type="number" min="1" max="255" placeholder="-" />
                </label>
              </div>
              <p class="mini-hint">规则：两回合内打不赢的对手都算「打不过」</p>
            </div>
          </div>
        </section>
      </div>

      <!-- ============ 右：结果区 ============ -->
      <div class="result">
        <section class="panel sum-bar">
          <div class="stats">
            <div class="stat">
              <span class="st-l">环境总数</span>
              <b class="num">{{ res?.targets?.length || 0 }}</b>
            </div>
            <div class="stat ok">
              <span class="st-l">能打过</span>
              <b class="num">{{ koList.length }}</b>
            </div>
            <div class="stat bad">
              <span class="st-l">打不过</span>
              <b class="num">{{ notList.length }}</b>
            </div>
          </div>
          <div v-if="res && res.targets && res.targets.length" class="meter" :title="'能打过 ' + koList.length + ' / ' + res.targets.length">
            <span class="m-ok" :style="{ width: (koList.length / res.targets.length * 100) + '%' }"></span>
            <span class="m-bad" :style="{ width: (notList.length / res.targets.length * 100) + '%' }"></span>
          </div>
          <div class="tabs">
            <button :class="{ on: tab === 'not', bad: tab === 'not' }" @click="tab = 'not'">打不过</button>
            <button :class="{ on: tab === 'ko', ok: tab === 'ko' }" @click="tab = 'ko'">打得过</button>
          </div>
        </section>

        <section class="panel list-wrap">
          <div v-if="res" class="panel-hd">
            <span class="dot"></span>{{ tab === 'ko' ? '打得过' : '打不过' }}
            <span class="hd-note"><b class="num">{{ (tab === 'ko' ? koList : notList).length }}</b> 只</span>
          </div>

          <div v-if="!res" class="empty-state">
            <div class="big">尚未计算打击面</div>
            <div>选择攻击方与最多 4 个招式，点击右上角「计算打击面」</div>
          </div>

          <div v-else-if="!(tab === 'ko' ? koList : notList).length" class="empty-state">
            <div class="big">{{ tab === 'ko' ? '没有能打过的对手' : '没有打不过的对手' }}</div>
            <div>换一组招式或调整参数再算一次</div>
          </div>

          <div v-else class="list">
            <div
              v-for="(t, idx) in (tab === 'ko' ? koList : notList)"
              :key="t.no + '-' + (t.formIdx || 0)"
              class="row" :class="{ lose: !t.win }"
              :style="{ '--pa': typeColor((t.types || '').split(',')[0]) }"
              @click="emit('select', t.no)"
            >
              <span class="rank num">{{ idx + 1 }}</span>
              <span class="art">
                <img :src="imgSrc(t.no)" :alt="t.nameZh" loading="lazy" @error="e => e.target.style.display='none'"/>
              </span>
              <span class="who">
                <span class="nm">{{ t.nameZh }}</span>
                <span class="chips">
                  <span v-for="ty in (t.types || '').split(',').filter(Boolean)" :key="ty" class="tchip" :style="{ background: typeColor(ty) }">{{ ty }}</span>
                </span>
              </span>
              <span class="mv">
                <span class="mv-l">最佳招式</span>
                <b>{{ t.bestMove }}</b>
              </span>
              <span class="hp">
                <span class="bar"><i :style="{ width: Math.min(100, t.myHpPct || 0) + '%' }"></i></span>
                <span class="hp-pct num">{{ t.win ? Math.round(t.myHpPct) + '%' : '—' }}</span>
              </span>
              <span class="turns num">{{ t.turns }} 回合</span>
              <span class="verdict" :class="t.win ? 'win' : 'lose'">{{ t.win ? '打得过' : '打不过' }}</span>
            </div>
          </div>
        </section>
      </div>
    </div>
  </div>
</template>

<style scoped>
.cov { padding: 0 26px 40px; max-width: 1560px; margin: 0 auto; }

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
.ph-act { margin-left: auto; display: flex; align-items: center; gap: 8px; }

/* ---------- 布局 ---------- */
.layout { display: grid; grid-template-columns: 372px minmax(0, 1fr); gap: 16px; align-items: start; }
.cfg { display: flex; flex-direction: column; gap: 12px; }
.panel-bd { padding: 13px 15px 15px; }
.hd-note { margin-left: auto; font-size: 11.5px; font-weight: 650; letter-spacing: 0; color: var(--ink-3); }
.hd-note b { color: var(--ink); font-size: 12.5px; }

/* ---------- ① 攻击方 ---------- */
.panel-bd > select { width: 100%; }
.atk-prev {
  display: flex; align-items: center; gap: 12px; margin-top: 12px;
  padding: 10px 12px; border-radius: var(--r-sm);
  background: var(--card-2); border: 1px solid var(--line);
}
.atk-art {
  width: 56px; height: 56px; flex: none; display: flex; align-items: center; justify-content: center;
  border-radius: var(--r-sm); background: var(--card); border: 1px solid var(--line);
}
.atk-art img { width: 48px; height: 48px; object-fit: contain; filter: drop-shadow(0 3px 6px rgba(60,45,30,.16)); }
.atk-meta { min-width: 0; }
.atk-nm { font-size: 15px; font-weight: 750; letter-spacing: .01em; }
.chips { display: flex; flex-wrap: wrap; gap: 4px; margin-top: 5px; }

/* ---------- ② 招式 ---------- */
.moves {
  display: grid; grid-template-columns: 1fr 1fr; gap: 7px;
  max-height: 300px; overflow-y: auto; padding-right: 2px;
}
.mv-card {
  position: relative; display: flex; align-items: stretch; gap: 8px;
  padding: 7px 26px 7px 8px; cursor: pointer; overflow: hidden;
  border: 1.5px solid var(--line); border-radius: var(--r-sm);
  background: var(--card-2);
  transition: border-color .15s, background .15s, box-shadow .15s;
}
.mv-card:hover { border-color: var(--line-2); background: var(--card); }
.mv-card.on {
  border-color: var(--brand); background: var(--brand-soft);
  box-shadow: 0 0 0 2px rgba(200, 69, 47, .13);
}
.mv-ty { width: 3px; flex: none; border-radius: 99px; }
.mv-tx { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
.mv-tx b {
  font-size: 12.5px; font-weight: 700;
  white-space: nowrap; overflow: hidden; text-overflow: ellipsis;
}
.mv-tx small { display: flex; align-items: center; gap: 6px; font-size: 10.5px; color: var(--ink-3); }
.mv-tx small i { font-style: normal; font-weight: 700; letter-spacing: .02em; }
.mv-tx small b { font-size: 11px; color: var(--ink-2); }
.mv-in { position: absolute; top: 7px; right: 7px; }

/* ---------- ③ 参数 ---------- */
.frm { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
.fld { display: flex; flex-direction: column; gap: 5px; min-width: 0; }
.fld > span { font-size: 10.5px; font-weight: 750; letter-spacing: .08em; color: var(--ink-3); }
.fld select { width: 100%; }
.custom-toggle {
  display: flex; align-items: center; gap: 8px; cursor: pointer;
  margin-top: 13px; padding-top: 12px; border-top: 1px dashed var(--line-2);
  font-size: 12.5px; font-weight: 650; color: var(--ink-2);
}
.ct-chev { margin-left: auto; color: var(--ink-3); }
.custom-box {
  display: flex; flex-direction: column; gap: 11px;
  margin-top: 11px; padding: 12px;
  border-radius: var(--r-sm); background: var(--card-2); border: 1px solid var(--line);
  animation: fade-up .2s ease both;
}
.mini-grid { display: grid; grid-template-columns: repeat(3, 1fr); gap: 8px; }
.mini-hd {
  grid-column: 1 / -1; font-size: 10px; font-weight: 750;
  letter-spacing: .1em; text-transform: uppercase; color: var(--ink-3);
}
.mini-grid label { display: flex; flex-direction: column; gap: 3px; font-size: 11px; color: var(--ink-3); }
.mini-grid input { width: 100%; padding: 5px 8px; font-size: 12px; }
.mini-hint { margin: 8px 0 0; font-size: 11.5px; color: var(--ink-3); }
.custom-box .mini-hint { margin: 0; }

/* ---------- 结果：汇总仪表条 ---------- */
.result { display: flex; flex-direction: column; gap: 12px; min-width: 0; }
.sum-bar { display: flex; align-items: center; gap: 16px; flex-wrap: wrap; padding: 12px 15px; }
.stats { display: flex; align-items: stretch; gap: 9px; }
.stat {
  display: flex; flex-direction: column; gap: 1px; min-width: 92px;
  padding: 6px 13px; border-radius: var(--r-sm);
  background: var(--card-2); border: 1px solid var(--line);
}
.st-l { font-size: 10px; font-weight: 750; letter-spacing: .1em; color: var(--ink-3); }
.stat b { font-size: 20px; line-height: 1.15; color: var(--ink); }
.stat.ok { background: var(--ok-soft); border-color: rgba(47, 125, 79, .3); }
.stat.ok b, .stat.ok .st-l { color: var(--ok); }
.stat.bad { background: var(--bad-soft); border-color: rgba(192, 57, 43, .3); }
.stat.bad b, .stat.bad .st-l { color: var(--bad); }
.meter {
  flex: 1; min-width: 130px; display: flex; height: 9px;
  border-radius: 99px; overflow: hidden;
  background: var(--paper-2); box-shadow: var(--sh-inset);
}
.meter span { display: block; height: 100%; transition: width .3s ease; }
.m-ok { background: var(--ok); }
.m-bad { background: var(--bad); }
.tabs {
  margin-left: auto; display: flex; gap: 2px; padding: 2px;
  background: var(--paper-2); border: 1px solid var(--line); border-radius: 9px;
}
.tabs button {
  padding: 6px 14px; border: 0; border-radius: 7px; cursor: pointer;
  background: transparent; color: var(--ink-3);
  font-size: 12px; font-weight: 700;
  transition: background .15s, color .15s, box-shadow .15s;
}
.tabs button:hover { color: var(--ink); }
.tabs button.on { background: var(--card); color: var(--ink); box-shadow: var(--sh-1); }
.tabs button.on.bad { color: var(--bad); }
.tabs button.on.ok { color: var(--ok); }

/* ---------- 结果：列表 ---------- */
.list-wrap { overflow: hidden; }
.list { display: flex; flex-direction: column; gap: 5px; padding: 11px; }
.row {
  position: relative; display: grid; align-items: center; gap: 12px;
  grid-template-columns: 28px 42px minmax(118px, 1fr) minmax(94px, .78fr) minmax(104px, .92fr) 62px 76px;
  padding: 7px 13px 7px 11px;
  border: 1px solid var(--line); border-radius: var(--r-sm);
  background: var(--card); cursor: pointer;
  transition: transform .14s, box-shadow .18s, border-color .18s, background .18s;
}
.row::before {
  content: ""; position: absolute; left: 0; top: 9px; bottom: 9px; width: 3px;
  border-radius: 0 3px 3px 0; background: var(--pa, var(--line-2));
  opacity: 0; transition: opacity .16s;
}
.row:hover {
  transform: translateX(3px);
  border-color: var(--pa, var(--line-2));
  background: var(--card-2);
  box-shadow: 0 8px 20px -14px rgba(60, 45, 30, .34);
  box-shadow: 0 8px 20px -14px color-mix(in srgb, var(--pa) 34%, transparent);
}
.row:hover::before { opacity: 1; }
.rank { text-align: center; font-size: 11.5px; font-weight: 700; color: var(--ink-3); }
.art { display: flex; align-items: center; justify-content: center; }
.art img { width: 38px; height: 38px; object-fit: contain; }
.who { display: flex; flex-direction: column; min-width: 0; }
.nm { font-size: 14px; font-weight: 700; }
.mv { display: flex; flex-direction: column; min-width: 0; }
.mv-l { font-size: 10px; letter-spacing: .06em; color: var(--ink-3); }
.mv b {
  font-size: 12.5px; font-weight: 700; color: var(--ink-2);
  white-space: nowrap; overflow: hidden; text-overflow: ellipsis;
}
.hp { display: flex; align-items: center; gap: 8px; }
.bar {
  flex: 1; height: 8px; border-radius: 99px; overflow: hidden;
  background: var(--paper-2); box-shadow: var(--sh-inset);
}
.bar i { display: block; height: 100%; border-radius: 99px; background: var(--ok); transition: width .3s ease; }
.row.lose .bar i { background: var(--ink-4); }
.hp-pct { min-width: 36px; text-align: right; font-size: 11.5px; color: var(--ink-3); }
.turns { text-align: right; font-size: 12px; color: var(--ink-2); }
.verdict {
  justify-self: end; padding: 3px 10px; border-radius: 99px;
  font-size: 11.5px; font-weight: 750; white-space: nowrap;
}
.verdict.win { background: var(--ok-soft); color: var(--ok); box-shadow: inset 0 0 0 1px rgba(47, 125, 79, .26); }
.verdict.lose { background: var(--bad-soft); color: var(--bad); box-shadow: inset 0 0 0 1px rgba(192, 57, 43, .26); }

/* ---------- 响应式 ---------- */
@media (max-width: 1180px) {
  .layout { grid-template-columns: 330px minmax(0, 1fr); }
  .row { grid-template-columns: 26px 38px minmax(104px, 1fr) minmax(88px, .8fr) 96px 58px 72px; gap: 9px; }
}
@media (max-width: 940px) {
  .layout { grid-template-columns: minmax(0, 1fr); }
  .moves { grid-template-columns: 1fr 1fr 1fr; }
}
@media (max-width: 760px) {
  .cov { padding: 0 14px 32px; }
  .moves { grid-template-columns: 1fr 1fr; }
  .row { grid-template-columns: 24px 36px minmax(0, 1fr) 88px 68px; }
  .mv, .hp { display: none; }
}
</style>
