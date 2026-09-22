<script setup>
import { ref, computed, watch, onMounted } from 'vue'
import AppIcon from '../components/AppIcon.vue'
import { typeColor } from '../theme/types'
const roster = ref([])
const atk = ref(null), def = ref(null), moves = ref([]), selMoves = ref([])
const atkLv = ref(50), defLv = ref(50)
const weather = ref(''), terrain = ref(''), item = ref(''), ability = ref(''), nature = ref('')
const atkBoost = ref(0), spaBoost = ref(0), defBoost = ref(0), spdBoost = ref(0)
const burned = ref(false), crit = ref(false)
// Stat Points 分配（Champions 规则：总预算 66、单项上限 32；常显，默认为最常见的 32/32/2 攻速配置）
const EV_NAMES = [['hp', 'HP'], ['atk', '攻击'], ['def', '防御'], ['spa', '特攻'], ['spd', '特防'], ['spe', '速度']]
const SP_MAX = 32, SP_BUDGET = 66
const atkEvs = ref({ hp: 2, atk: 32, def: 0, spa: 0, spd: 0, spe: 32 })
const defEvs = ref({ hp: 32, atk: 0, def: 17, spa: 0, spd: 17, spe: 0 })
const evTotal = e => Object.values(e).reduce((a, v) => a + (isNaN(+v) ? 0 : Math.max(0, +v)), 0)
// 单项超过 32 时钳制（Champions 单项上限）
function clampSp(e, k) { if (+e[k] > SP_MAX) e[k] = SP_MAX; if (+e[k] < 0) e[k] = 0 }
const results = ref([]), loading = ref(false)
const tab = ref('damage')
const teamText = ref(''), teamResult = ref(null), teamErr = ref('')

const ABIL_MAP = { '猛火':'blaze','茂盛':'overgrow','激流':'torrent','虫之预感':'swarm','适应力':'adaptability','毅力':'guts','太阳之力':'solar-power','大力士':'huge-power','有色眼镜':'tinted-lens' }
const ITEM_MAP = { '讲究头带':'choice-band','讲究眼镜':'choice-specs','生命宝珠':'life-orb','达人带':'expert-belt','力量头带':'muscle-band','博学眼镜':'wise-glasses','讲究围巾':'choice-scarf','文柚果':'sitrus-berry' }
const NAT_MAP = { '固执':'adamant','内敛':'modest','爽朗':'jolly','胆小':'timid','天真':'naive','急躁':'hasty' }

async function load() {
  roster.value = (await fetch('http://localhost:5000/api/battle/roster').then(x => x.json())).items || []
}
async function pickAtk(s) {
  atk.value = s
  const d = await fetch(`http://localhost:5000/api/pokemon/${s.no}`).then(x => x.json())
  const seen = new Set(), list = []
  for (const k of ['learnableMoves', 'machineMoves', 'eggMoves'])
    for (const m of (d[k] || []))
      if (parseInt(m.power) > 0 && !seen.has(m.name)) { seen.add(m.name); list.push(m) }
  moves.value = list
  let defNos = []
  try {
    const g = await fetch(`http://localhost:5000/api/battle/opgg-usage?no=${s.no}`).then(x => x.json())
    if (g && g.found) {
      const u = g.data
      defNos = (u.moves || []).slice(0, 4).map(t => list.find(m => m.name === t.name)).filter(Boolean).map(m => m.moveNo)
      const ab = (u.abilities || [])[0]; if (ab && ABIL_MAP[ab.name]) ability.value = ABIL_MAP[ab.name]
      const it = (u.items || [])[0]; if (it && ITEM_MAP[it.name]) item.value = ITEM_MAP[it.name]
      const na = (u.natures || [])[0]; if (na && NAT_MAP[na.name]) nature.value = NAT_MAP[na.name]
    }
  } catch {}
  if (!defNos.length) defNos = list.slice(0, 4).map(m => m.moveNo)
  selMoves.value = defNos.slice(0, 4)
  calc()
}
const canCalc = computed(() => atk.value && def.value && selMoves.value.length)
let calcSeq = 0
async function calc() {
  if (!canCalc.value) return
  const seq = ++calcSeq
  loading.value = true
  const base = {
    attackerNo: atk.value.no, attackerForm: atk.value.formIdx || 0,
    defenderNo: def.value.no, defenderForm: def.value.formIdx || 0,
    level: +atkLv.value, defenderLevel: +defLv.value,
    weather: weather.value || null, terrain: terrain.value || null,
    item: item.value || null, ability: ability.value || null, nature: nature.value || null,
    atkBoost: +atkBoost.value, spaBoost: +spaBoost.value, defBoost: +defBoost.value, spdBoost: +spdBoost.value,
    attackerBurned: burned.value, crit: crit.value,
    atkSp: { ...atkEvs.value }, defSp: { ...defEvs.value }
  }
  const outs = []
  for (const m of selMoves.value.slice(0, 4)) {
    try {
      const r = await fetch('http://localhost:5000/api/battle/damage', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ ...base, moveNo: m }) }).then(x => x.json())
      outs.push(r)
    } catch {}
  }
  if (seq !== calcSeq) return
  results.value = outs
  loading.value = false
}
watch(selMoves, v => { if (v.length > 4) selMoves.value = v.slice(0, 4) })
watch([atk, def, selMoves, atkLv, defLv, weather, terrain, item, ability, nature, atkBoost, spaBoost, defBoost, spdBoost, burned, crit, atkEvs, defEvs], calc, { deep: true })
onMounted(load)
async function importTeam() {
  teamErr.value = ''
  try {
    teamResult.value = await fetch('http://localhost:5000/api/battle/team/import', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ text: teamText.value }) }).then(x => x.json())
  } catch (e) { teamErr.value = '导入失败' }
}
function verdictOf(r) {
  if (!r) return null
  return r.guaranteedKo ? { t: '必定一击必杀', k: 'bad' } : r.possibleKo ? { t: '有概率一击必杀', k: 'hot' } : r.hpPercentMax >= 50 ? { t: '2 回合内击杀', k: 'mid' } : r.hpPercentMax >= 34 ? { t: '3 回合内击杀', k: 'low' } : { t: '难以击杀', k: 'ok' }
}
</script>

<template>
  <div class="lab page-wrap">
    <header class="page-hd">
      <div class="ph-tx">
        <div class="kicker">DAMAGE LAB</div>
        <h1>伤害计算器</h1>
        <p class="sub">选择攻守双方与招式，自动估算伤害区间与击杀结论</p>
      </div>
      <div class="ph-act">
        <div class="seg">
          <button :class="{ on: tab === 'damage' }" @click="tab = 'damage'">
            <AppIcon name="sword" :size="14" /> 伤害计算
          </button>
          <button :class="{ on: tab === 'team' }" @click="tab = 'team'">
            <AppIcon name="users" :size="14" /> 配队工具
          </button>
        </div>
      </div>
    </header>

    <!-- ── 配队工具 ── -->
    <section v-if="tab === 'team'" class="panel team-panel">
      <div class="panel-hd"><span class="dot"></span> Showdown 队伍导入</div>
      <div class="pbody">
        <textarea
          v-model="teamText"
          class="team-input"
          spellcheck="false"
          placeholder="粘贴 Showdown 队伍格式：&#10;Charizard @ Choice Scarf&#10;Ability: Blaze&#10;- Flamethrower&#10;- Air Slash"
        ></textarea>

        <div class="team-act">
          <button class="btn primary" @click="importTeam()">
            <AppIcon name="plus" :size="15" /> 导入队伍
          </button>
          <span class="team-note">支持 Showdown 导出文本，未标注等级按 50 级处理</span>
        </div>

        <div v-if="teamErr" class="msg bad">
          <AppIcon name="info" :size="15" /> {{ teamErr }}
        </div>

        <div v-if="teamResult" class="team-res">
          <div class="sec-title">解析结果</div>
          <div v-if="(teamResult.parsed || []).length" class="mon-row">
            <span v-for="m in (teamResult.parsed || [])" :key="m.no + m.name" class="mon-chip">
              <b>{{ m.nameZh }}</b>
              <em class="num">Lv.{{ m.level || 50 }}</em>
            </span>
          </div>
          <div v-else class="msg">未识别到宝可梦，请检查格式</div>
          <div v-if="teamResult.errors && teamResult.errors.length" class="msg bad">
            <AppIcon name="info" :size="15" /> {{ teamResult.errors.join('; ') }}
          </div>
        </div>
      </div>
    </section>

    <!-- ── 伤害计算 ── -->
    <div v-if="tab === 'damage'" class="layout">
      <div class="cfg">
        <!-- 攻击方 -->
        <section class="panel">
          <div class="panel-hd"><span class="dot"></span> 攻击方</div>
          <div class="pbody">
            <select v-model="atk" @change="pickAtk(atk)">
              <option :value="null" disabled>选择宝可梦</option>
              <option v-for="s in roster" :key="s.no + '-' + s.formIdx" :value="s">{{ s.name }}</option>
            </select>

            <template v-if="moves.length">
              <div class="glabel">招式 · 最多选 4 个</div>
              <div class="moves-chips">
                <label
                  v-for="m in moves" :key="m.moveNo"
                  class="mc" :class="{ on: selMoves.includes(m.moveNo) }"
                  :style="{ '--tc': typeColor(m.type) }"
                >
                  <input type="checkbox" :value="m.moveNo" v-model="selMoves" />
                  <span class="mc-tx">
                    <b>{{ m.name }}</b>
                    <small>
                      <span class="tchip" :style="{ background: typeColor(m.type) }">{{ m.type }}</span>
                      <em class="num">威力 {{ m.power }}</em>
                    </small>
                  </span>
                  <span class="mc-ck"><AppIcon name="check" :size="12" :stroke="2.8" /></span>
                </label>
              </div>
            </template>

            <div class="glabel">等级与状态</div>
            <div class="field-row">
              <label class="fld">
                <span class="fl">等级</span>
                <input class="num" type="number" v-model.number="atkLv" min="1" max="100" />
              </label>
              <label class="tog"><input type="checkbox" v-model="crit" /> 会心</label>
              <label class="tog"><input type="checkbox" v-model="burned" /> 灼伤</label>
            </div>

            <div class="glabel">能力等级</div>
            <div class="field-row">
              <label class="fld">
                <span class="fl">物攻</span>
                <select v-model.number="atkBoost"><option v-for="b in [-6,-5,-4,-3,-2,-1,0,1,2,3,4,5,6]" :key="b" :value="b">{{ b > 0 ? '+' : '' }}{{ b }}</option></select>
              </label>
              <label class="fld">
                <span class="fl">特攻</span>
                <select v-model.number="spaBoost"><option v-for="b in [-6,-5,-4,-3,-2,-1,0,1,2,3,4,5,6]" :key="b" :value="b">{{ b > 0 ? '+' : '' }}{{ b }}</option></select>
              </label>
              <label class="fld">
                <span class="fl">物防</span>
                <select v-model.number="defBoost"><option v-for="b in [-6,-5,-4,-3,-2,-1,0,1,2,3,4,5,6]" :key="'d'+b" :value="b">{{ b > 0 ? '+' : '' }}{{ b }}</option></select>
              </label>
              <label class="fld">
                <span class="fl">特防</span>
                <select v-model.number="spdBoost"><option v-for="b in [-6,-5,-4,-3,-2,-1,0,1,2,3,4,5,6]" :key="'spd'+b" :value="b">{{ b > 0 ? '+' : '' }}{{ b }}</option></select>
              </label>
            </div>

            <div class="glabel">天气与场地</div>
            <div class="field-row">
              <label class="fld">
                <span class="fl">天气</span>
                <select v-model="weather">
                  <option value="">无</option>
                  <option value="sun">晴天</option>
                  <option value="rain">下雨</option>
                  <option value="sand">沙暴</option>
                  <option value="hail">冰雹</option>
                </select>
              </label>
              <label class="fld">
                <span class="fl">场地</span>
                <select v-model="terrain">
                  <option value="">无</option>
                  <option value="electric">电气</option>
                  <option value="grassy">青草</option>
                  <option value="psychic">精神</option>
                  <option value="misty">薄雾</option>
                </select>
              </label>
            </div>

            <div class="glabel">道具与特性</div>
            <div class="field-row">
              <label class="fld">
                <span class="fl">道具</span>
                <select v-model="item">
                  <option value="">无</option>
                  <option value="choice-band">讲究头带</option>
                  <option value="choice-specs">讲究眼镜</option>
                  <option value="life-orb">生命宝珠</option>
                  <option value="expert-belt">达人带</option>
                  <option value="muscle-band">力量头带</option>
                  <option value="wise-glasses">博学眼镜</option>
                </select>
              </label>
              <label class="fld">
                <span class="fl">特性</span>
                <select v-model="ability">
                  <option value="">无</option>
                  <option value="blaze">猛火</option>
                  <option value="overgrow">茂盛</option>
                  <option value="torrent">激流</option>
                  <option value="swarm">虫之预感</option>
                  <option value="adaptability">适应力</option>
                  <option value="guts">毅力</option>
                  <option value="solar-power">太阳之力</option>
                  <option value="huge-power">大力士</option>
                  <option value="tinted-lens">有色眼镜</option>
                </select>
              </label>
            </div>

            <div class="glabel">性格</div>
            <div class="field-row">
              <label class="fld wide">
                <select v-model="nature">
                  <option value="">无修正</option>
                  <option value="adamant">固执 +攻-特攻</option>
                  <option value="modest">内敛 +特攻-攻</option>
                  <option value="jolly">爽朗 +速-特攻</option>
                  <option value="timid">胆小 +速-攻</option>
                </select>
              </label>
            </div>

            <div class="ev-block">
              <div class="ev-hd">
                <span>SP 分配 <em class="sp-note">Stat Points · 单项上限 32</em></span>
                <span
                  class="ev-total num" :class="{ over: evTotal(atkEvs) > SP_BUDGET }"
                  title="已按最常见的攻速配置预填，可修改"
                >合计 {{ evTotal(atkEvs) }} / {{ SP_BUDGET }}</span>
              </div>
              <div class="ev-grid">
                <label v-for="[k, label] in EV_NAMES" :key="'ae' + k" class="ev-cell" :class="'k-' + k">
                  <span class="ev-lb">{{ label }}</span>
                  <input class="num" type="number" v-model.number="atkEvs[k]" min="0" :max="SP_MAX" step="1" @change="clampSp(atkEvs, k)" />
                </label>
              </div>
            </div>
          </div>
        </section>

        <!-- 防守方 -->
        <section class="panel">
          <div class="panel-hd"><span class="dot teal"></span> 防守方</div>
          <div class="pbody">
            <select v-model="def">
              <option :value="null" disabled>选择宝可梦</option>
              <option v-for="s in roster" :key="s.no + '-' + s.formIdx" :value="s">{{ s.name }}</option>
            </select>

            <div class="field-row">
              <label class="fld">
                <span class="fl">等级</span>
                <input class="num" type="number" v-model.number="defLv" min="1" max="100" />
              </label>
            </div>

            <div v-if="def" class="def-info">
              <span v-for="t in (def.types || '').split(',').filter(Boolean)" :key="t" class="tchip" :style="{ background: typeColor(t) }">{{ t }}</span>
            </div>

            <div v-if="def" class="ev-block">
              <div class="ev-hd">
                <span>SP 分配 <em class="sp-note">Stat Points · 单项上限 32</em></span>
                <span
                  class="ev-total num" :class="{ over: evTotal(defEvs) > SP_BUDGET }"
                  title="已按常见耐久配置预填"
                >合计 {{ evTotal(defEvs) }} / {{ SP_BUDGET }}</span>
              </div>
              <div class="ev-grid">
                <label v-for="[k, label] in EV_NAMES" :key="'de' + k" class="ev-cell" :class="'k-' + k">
                  <span class="ev-lb">{{ label }}</span>
                  <input class="num" type="number" v-model.number="defEvs[k]" min="0" :max="SP_MAX" step="1" @change="clampSp(defEvs, k)" />
                </label>
              </div>
            </div>

            <div v-if="!def" class="msg">
              <AppIcon name="shield" :size="16" /> 选择防守方后开始计算
            </div>
          </div>
        </section>
      </div>

      <!-- 结果 -->
      <div class="result-pane">
        <template v-if="results.length">
          <div class="sec-title">伤害结果</div>
          <div class="results">
            <article v-for="r in results" :key="r.move" class="panel res">
              <div class="res-hd">
                <span class="mv">{{ r.move }}</span>
                <span class="tchip" :style="{ background: typeColor(r.moveType) }">{{ r.moveType }}</span>
                <span class="cat">{{ r.category }}</span>
                <span class="eff num" :class="{ resist: r.effectiveness < 1, super: r.effectiveness > 1 }">{{ r.effectivenessText }} ×{{ r.effectiveness }}</span>
                <span v-if="verdictOf(r)" class="vd" :class="verdictOf(r).k">{{ verdictOf(r).t }}</span>
              </div>

              <div class="dmg">
                <span class="big num">{{ r.minDamage }}<i>~</i>{{ r.maxDamage }}</span>
                <span class="pct num">{{ r.hpPercentMin }}% ~ {{ r.hpPercentMax }}%</span>
              </div>

              <div class="stats">
                <span>对方 HP <b class="num">{{ r.defenderMaxHp }}</b></span>
                <span>攻方输出 <b class="num">{{ r.atkUsed }}</b></span>
                <span>守方防御 <b class="num">{{ r.defUsed }}</b></span>
              </div>

              <div class="bar-row">
                <div class="track" :class="{ ko: r.maxDamage >= r.defenderMaxHp }">
                  <span class="fill" :style="{ width: Math.min(100, r.maxDamage / r.defenderMaxHp * 100) + '%' }">
                    <i :style="{ width: Math.min(100, r.minDamage / (r.maxDamage || 1) * 100) + '%' }"></i>
                  </span>
                </div>
                <span class="bar-label num">{{ r.hpPercentMax }}%</span>
              </div>

              <div class="mods" v-if="r.mods">
                <span v-for="(v, k) in r.mods" :key="k" class="m">{{ v }}</span>
              </div>
            </article>
          </div>
        </template>

        <div v-else-if="loading" class="pane-state">
          <span class="spinner"></span> 计算中…
        </div>
        <div v-else class="pane-state">
          <AppIcon name="target" :size="28" />
          <span>选择攻击方、招式与防守方后自动计算</span>
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.lab { max-width: 1240px; }

/* ---------- 配置列 ---------- */
.layout { display: grid; grid-template-columns: 424px minmax(0, 1fr); gap: 14px; align-items: start; }
.cfg { display: flex; flex-direction: column; gap: 12px; }
.pbody { padding: 13px 14px 15px; display: flex; flex-direction: column; gap: 11px; }
.pbody select { width: 100%; }
.dot.teal { background: var(--teal); }

.glabel {
  font-size: 10.5px; font-weight: 750; letter-spacing: .14em;
  text-transform: uppercase; color: var(--ink-3);
  margin: 3px 0 -3px;
}

.field-row { display: flex; flex-wrap: wrap; gap: 9px 14px; align-items: center; }
.fld { display: flex; align-items: center; gap: 7px; min-width: 0; }
.fld .fl { font-size: 11.5px; color: var(--ink-3); letter-spacing: .04em; white-space: nowrap; }
.fld input[type="number"] { width: 64px; padding: 6px 8px; text-align: center; }
.fld select { width: auto; min-width: 70px; padding: 6px 26px 6px 10px; font-size: 12.5px; background-position: right 8px center; }
.fld.wide { flex: 1; }
.fld.wide select { width: 100%; }
.tog {
  display: inline-flex; align-items: center; gap: 6px;
  font-size: 12px; color: var(--ink-2); cursor: pointer; user-select: none;
}

/* ---------- 招式多选卡 ---------- */
.moves-chips {
  display: grid; grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 6px; max-height: 316px; overflow: auto; padding-right: 3px;
}
.mc {
  position: relative; display: flex; align-items: center;
  padding: 7px 10px 7px 12px; cursor: pointer; overflow: hidden;
  background: var(--card-2); border: 1px solid var(--line); border-radius: var(--r-sm);
  transition: border-color .15s, background .15s, box-shadow .15s, transform .12s;
}
.mc::before {
  content: ""; position: absolute; left: 0; top: 0; bottom: 0; width: 3px;
  background: var(--tc, var(--line-2)); opacity: .9;
}
.mc input { display: none; }
.mc:hover { border-color: var(--line-2); transform: translateY(-1px); box-shadow: var(--sh-1); }
.mc.on {
  background: var(--brand-soft); border-color: var(--brand);
  box-shadow: var(--sh-1);
}
.mc-tx { display: flex; flex-direction: column; gap: 3px; min-width: 0; flex: 1; padding-right: 13px; }
.mc-tx b {
  font-size: 12.5px; font-weight: 700;
  white-space: nowrap; overflow: hidden; text-overflow: ellipsis;
}
.mc-tx small { display: flex; align-items: center; gap: 6px; }
.mc-tx .tchip { min-width: 30px; padding: 0 6px; font-size: 10px; letter-spacing: .02em; }
.mc-tx em { font-style: normal; font-size: 10.5px; color: var(--ink-3); }
.mc-ck {
  position: absolute; right: 7px; top: 7px; color: var(--brand);
  opacity: 0; transform: scale(.6); transition: opacity .14s, transform .14s;
}
.mc.on .mc-ck { opacity: 1; transform: none; }

/* ---------- 努力值 ---------- */
.ev-block {
  margin-top: 2px; padding: 10px 11px 11px;
  background: var(--card-2); border: 1px solid var(--line); border-radius: var(--r-sm);
}
.sp-note { font-style: normal; font-size: 10px; color: var(--ink-4); font-weight: 600; margin-left: 4px; }
.ev-hd {
  display: flex; align-items: center; justify-content: space-between; gap: 8px;
  font-size: 11.5px; font-weight: 700; color: var(--ink-2); margin-bottom: 9px;
}
.ev-total { font-size: 12px; color: var(--ok); cursor: help; }
.ev-total.over { color: var(--bad); }
.ev-grid { display: grid; grid-template-columns: repeat(6, minmax(0, 1fr)); gap: 5px; }
.ev-cell { display: flex; flex-direction: column; align-items: center; gap: 4px; min-width: 0; }
.ev-lb { font-size: 10.5px; font-weight: 700; letter-spacing: .02em; white-space: nowrap; }
.ev-cell.k-hp .ev-lb { color: #cf4b4b; }
.ev-cell.k-atk .ev-lb { color: #dd8a2b; }
.ev-cell.k-def .ev-lb { color: #c9a52f; }
.ev-cell.k-spa .ev-lb { color: #3d86c9; }
.ev-cell.k-spd .ev-lb { color: #3f9a63; }
.ev-cell.k-spe .ev-lb { color: #8f63c9; }
.ev-cell input[type="number"] {
  width: 100%; padding: 5px 2px; text-align: center; font-size: 12px;
  border-radius: var(--r-xs);
}

.def-info { display: flex; gap: 6px; flex-wrap: wrap; }

/* ---------- 结果列 ---------- */
.result-pane { display: flex; flex-direction: column; gap: 10px; }
.results { display: flex; flex-direction: column; gap: 10px; }
.res { padding: 13px 15px 14px; animation: fade-up .2s ease-out; }

.res-hd { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
.mv { font-size: 15.5px; font-weight: 750; letter-spacing: .01em; }
.cat { font-size: 11.5px; color: var(--ink-3); }
.eff { font-size: 12px; font-weight: 700; color: var(--ink-2); }
.eff.resist { color: var(--ok); }
.eff.super { color: var(--bad); }
.vd {
  margin-left: auto; padding: 4px 12px; border-radius: 99px;
  font-size: 11.5px; font-weight: 800; letter-spacing: .02em; color: #fff;
  box-shadow: var(--sh-1);
}
.vd.bad { background: var(--bad); }
.vd.hot { background: #d9641c; }
.vd.mid { background: var(--warn); }
.vd.low { background: var(--gold); }
.vd.ok { background: var(--ok); }

.dmg { display: flex; align-items: baseline; gap: 12px; flex-wrap: wrap; margin: 10px 0 2px; }
.dmg .big { font-size: 28px; font-weight: 750; color: var(--ink); line-height: 1.1; }
.dmg .big i { font-style: normal; font-size: 17px; color: var(--ink-4); margin: 0 5px; }
.pct { font-size: 13.5px; font-weight: 700; color: var(--brand); }

.stats { display: flex; gap: 14px; flex-wrap: wrap; margin: 7px 0 2px; }
.stats span { font-size: 11.5px; color: var(--ink-3); }
.stats b { color: var(--ink-2); font-size: 12.5px; }

.bar-row { display: flex; align-items: center; gap: 10px; margin: 10px 0 2px; }
.track {
  flex: 1; height: 12px; border-radius: 99px; overflow: hidden;
  background: var(--paper-2); box-shadow: var(--sh-inset);
}
.fill { display: block; height: 100%; border-radius: 99px; background: rgba(200, 69, 47, .30); }
.fill i { display: block; height: 100%; border-radius: 99px; background: var(--brand); }
.track.ko .fill { background: rgba(192, 57, 43, .30); }
.track.ko .fill i { background: var(--bad); }
.bar-label { font-size: 12.5px; font-weight: 700; color: var(--ink-2); min-width: 46px; text-align: right; }

.mods { display: flex; flex-wrap: wrap; gap: 6px; margin-top: 11px; padding-top: 10px; border-top: 1px dashed var(--line); }
.mods .m {
  padding: 2px 10px; border-radius: 99px; font-size: 11px;
  background: var(--paper-2); color: var(--ink-2); border: 1px solid var(--line);
}

.pane-state {
  display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 10px;
  padding: 76px 20px; color: var(--ink-3); font-size: 13.5px;
  background: var(--card); border: 1px dashed var(--line-2); border-radius: var(--r-md);
}
.pane-state .app-ico { color: var(--ink-4); }

/* ---------- 配队工具 ---------- */
.team-panel { max-width: 820px; }
.team-input {
  width: 100%; min-height: 168px; resize: vertical;
  font-family: var(--font-mono); font-size: 12.5px; line-height: 1.6;
}
.team-act { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; }
.team-note { font-size: 11.5px; color: var(--ink-3); }
.team-res { display: flex; flex-direction: column; gap: 10px; margin-top: 2px; }
.mon-row { display: flex; flex-wrap: wrap; gap: 7px; }
.mon-chip {
  display: inline-flex; align-items: center; gap: 8px;
  padding: 5px 13px; border-radius: 99px;
  background: var(--brand-soft); border: 1px solid rgba(200, 69, 47, .24);
  font-size: 12.5px; font-weight: 700; color: var(--brand-ink);
}
.mon-chip em { font-style: normal; font-size: 11px; font-weight: 600; color: var(--ink-3); }

.msg {
  display: flex; align-items: center; gap: 7px;
  font-size: 12.5px; color: var(--ink-3);
}
.msg.bad { color: var(--bad); }

@media (max-width: 1180px) {
  .layout { grid-template-columns: 1fr; }
  .moves-chips { max-height: 260px; }
}
@media (max-width: 720px) {
  .moves-chips { grid-template-columns: 1fr; }
  .ev-grid { gap: 4px; }
  .ev-cell input[type="number"] { padding: 5px 0; font-size: 11px; }
}
</style>
