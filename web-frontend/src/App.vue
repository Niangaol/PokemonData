<script setup>
import { ref, computed } from 'vue'
import AppIcon from './components/AppIcon.vue'
import PokedexView from './views/PokedexView.vue'
import DetailDrawer from './views/DetailDrawer.vue'
import ChatView from './views/ChatView.vue'
import SettingsView from './views/SettingsView.vue'
import SpeedView from './views/SpeedView.vue'
import BattleView from './views/BattleView.vue'
import CoverageView from './views/CoverageView.vue'
import RankView from './views/RankView.vue'

const VALID = ['chat', 'pokedex', 'battle', 'coverage', 'speed', 'rank', 'settings']
const initial = (location.hash || '').replace('#', '')
const activePage = ref(VALID.includes(initial) ? initial : 'chat')
const selectedNo = ref(null)

const PRIMARY = [
  { key: 'chat',    icon: 'chat', title: '对话', sub: 'Agent 查询助手', tone: 'teal' },
  { key: 'pokedex', icon: 'book', title: '图鉴', sub: '209 只冠军可用',  tone: 'brand' },
]
const TOOLS = [
  { key: 'battle',   icon: 'sword',  title: '伤害计算' },
  { key: 'coverage', icon: 'target', title: '打击面' },
  { key: 'speed',    icon: 'bolt',   title: '速度线' },
  { key: 'rank',     icon: 'trophy', title: '排行榜' },
]

const VIEWS = { pokedex: PokedexView, speed: SpeedView, battle: BattleView, coverage: CoverageView, rank: RankView, chat: ChatView, settings: SettingsView }
const currentView = computed(() => VIEWS[activePage.value])

function goPage(page) {
  activePage.value = page
  if (location.hash.replace('#', '') !== page) history.replaceState(null, '', '#' + page)
}
function openDetail(no) { selectedNo.value = no }
function closeDrawer() { selectedNo.value = null }
</script>

<template>
  <div class="shell">
    <aside class="rail">
      <div class="brand">
        <svg class="ball" viewBox="0 0 32 32" aria-hidden="true">
          <circle cx="16" cy="16" r="13" fill="#efe8dc" />
          <path d="M3 16A13 13 0 0 0 29 16Z" fill="#c8452f" />
          <path d="M3 16h26" stroke="#241d15" stroke-width="2.6" stroke-linecap="round" />
          <circle cx="16" cy="16" r="5.2" fill="#241d15" />
          <circle cx="16" cy="16" r="2.5" fill="#efe8dc" />
          <circle cx="16" cy="16" r="13" fill="none" stroke="#241d15" stroke-width="2" />
        </svg>
        <div class="brand-tx">
          <div class="brand-en">POKÉDEX</div>
          <div class="brand-zh">宝可梦冠军图鉴</div>
        </div>
      </div>

      <div class="primary">
        <button
          v-for="p in PRIMARY" :key="p.key"
          class="tile" :class="[p.tone, { on: activePage === p.key }]"
          @click="goPage(p.key)"
        >
          <span class="tile-ic"><AppIcon :name="p.icon" :size="19" /></span>
          <span class="tile-tx">
            <b>{{ p.title }}</b>
            <small>{{ p.sub }}</small>
          </span>
          <span class="tile-mark"></span>
        </button>
      </div>

      <div class="group">工具箱</div>
      <nav class="tools">
        <button
          v-for="t in TOOLS" :key="t.key"
          class="tool" :class="{ on: activePage === t.key }"
          @click="goPage(t.key)"
        >
          <AppIcon :name="t.icon" :size="16" />
          <span>{{ t.title }}</span>
        </button>
      </nav>

      <div class="rail-foot">
        <button class="tool" :class="{ on: activePage === 'settings' }" @click="goPage('settings')">
          <AppIcon name="gear" :size="16" />
          <span>设置</span>
        </button>
        <div class="local">
          <span class="pulse"></span>
          <span>本机自托管 · 离线可用</span>
        </div>
      </div>
    </aside>

    <main class="stage" :class="{ flush: activePage === 'chat' }">
      <component :is="currentView" @select="openDetail" />
    </main>

    <DetailDrawer v-if="selectedNo" :no="selectedNo" @close="closeDrawer" @select="openDetail" />
  </div>
</template>

<style scoped>
.shell { display: flex; height: 100vh; overflow: hidden; }

/* ================= 侧栏 ================= */
.rail {
  width: 236px; flex: none; display: flex; flex-direction: column;
  padding: 18px 13px 14px;
  background:
    radial-gradient(360px 240px at 0% 0%, rgba(200, 69, 47, .16), transparent 70%),
    radial-gradient(300px 260px at 110% 100%, rgba(29, 90, 102, .20), transparent 70%),
    linear-gradient(180deg, #211b15 0%, #17130f 100%);
  color: #efe8dc;
  box-shadow: inset -1px 0 0 rgba(255,255,255,.05), 2px 0 22px -12px rgba(0,0,0,.5);
  z-index: 5;
}

.brand { display: flex; align-items: center; gap: 11px; padding: 4px 6px 18px; }
.ball { width: 34px; height: 34px; flex: none; filter: drop-shadow(0 3px 8px rgba(200,69,47,.35)); }
.brand-en {
  font-family: var(--font-disp); font-size: 17px; font-weight: 700;
  letter-spacing: .18em; line-height: 1.1; color: #f6f0e6;
}
.brand-zh { font-size: 10.5px; color: #8d8175; letter-spacing: .12em; margin-top: 2px; }

/* —— 两大主功能 —— */
.primary { display: flex; flex-direction: column; gap: 8px; }
.tile {
  position: relative; display: flex; align-items: center; gap: 11px;
  padding: 11px 12px 11px 11px; border-radius: 13px; cursor: pointer; text-align: left;
  border: 1px solid rgba(255,255,255,.07);
  background: rgba(255,255,255,.035);
  color: #ddd5c8;
  transition: background .18s, border-color .18s, transform .14s, box-shadow .18s;
}
.tile:hover { background: rgba(255,255,255,.075); transform: translateX(2px); }
.tile-ic {
  width: 34px; height: 34px; flex: none; border-radius: 10px;
  display: flex; align-items: center; justify-content: center; color: #fff;
  box-shadow: 0 3px 10px -4px rgba(0,0,0,.7), inset 0 1px 0 rgba(255,255,255,.28);
}
.tile.teal .tile-ic { background: linear-gradient(145deg, #2f7d8c, #1b4f59); }
.tile.brand .tile-ic { background: linear-gradient(145deg, #dd5b3f, #b03620); }
.tile-tx { display: flex; flex-direction: column; min-width: 0; }
.tile-tx b { font-size: 14.5px; font-weight: 750; color: #f2ece1; letter-spacing: .02em; }
.tile-tx small { font-size: 10.5px; color: #8d8175; margin-top: 1px; white-space: nowrap; }
.tile-mark {
  position: absolute; left: 0; top: 50%; width: 3px; height: 0; border-radius: 0 3px 3px 0;
  transform: translateY(-50%); background: #efe8dc; transition: height .2s;
}
.tile.on { border-color: rgba(255,255,255,.16); background: rgba(255,255,255,.085); }
.tile.on .tile-mark { height: 22px; }
.tile.on .tile-tx b { color: #fff; }
.tile.on .tile-tx small { color: #b3a89a; }

/* —— 次级工具 —— */
.group {
  margin: 20px 8px 8px; font-size: 10px; font-weight: 700;
  letter-spacing: .22em; color: #6e655b; text-transform: uppercase;
}
.tools { display: flex; flex-direction: column; gap: 2px; flex: 1; }
.tool {
  position: relative; display: flex; align-items: center; gap: 10px;
  padding: 8px 11px 8px 13px; border: 0; border-radius: 9px; cursor: pointer;
  background: transparent; color: #a99f92; font-size: 13px; font-weight: 600;
  text-align: left; transition: background .15s, color .15s;
}
.tool:hover { background: rgba(255,255,255,.055); color: #e6ded1; }
.tool.on { background: rgba(255,255,255,.085); color: #fff; }
.tool.on::before {
  content: ""; position: absolute; left: 3px; top: 50%; transform: translateY(-50%);
  width: 3px; height: 15px; border-radius: 3px; background: var(--brand);
}

.rail-foot { padding-top: 10px; border-top: 1px solid rgba(255,255,255,.07); }
.local {
  display: flex; align-items: center; gap: 7px; padding: 10px 8px 2px;
  font-size: 10.5px; color: #6e655b; letter-spacing: .04em;
}
.pulse {
  width: 6px; height: 6px; border-radius: 50%; background: #4e9e6a;
  box-shadow: 0 0 0 3px rgba(78,158,106,.16);
}

/* ================= 内容区 ================= */
.stage { flex: 1; min-width: 0; overflow-y: auto; overflow-x: hidden; }
.stage.flush { overflow: hidden; }

@media (max-width: 900px) {
  .rail { width: 74px; padding: 16px 10px; }
  .brand-tx, .tile-tx, .tool span, .local span:last-child { display: none; }
  .brand { justify-content: center; padding-bottom: 14px; }
  .tile { justify-content: center; padding: 11px 8px; }
  .tile-mark { display: none; }
  .tool { justify-content: center; padding: 9px 0; }
  .group { text-align: center; letter-spacing: .1em; margin-left: 0; margin-right: 0; }
}
</style>
