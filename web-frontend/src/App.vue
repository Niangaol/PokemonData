<script setup>
import { ref, computed, watch, nextTick, onMounted, onUnmounted } from 'vue'
import AppIcon from './components/AppIcon.vue'
import PokedexView from './views/PokedexView.vue'
import DetailDrawer from './views/DetailDrawer.vue'
import LibraryView from './views/LibraryView.vue'
import ChatView from './views/ChatView.vue'
import SettingsView from './views/SettingsView.vue'
import SpeedView from './views/SpeedView.vue'
import BattleView from './views/BattleView.vue'
import CoverageView from './views/CoverageView.vue'
import RankView from './views/RankView.vue'
import { TYPE_ORDER, typeColor } from './theme/types'

const VALID = ['chat', 'pokedex', 'library', 'battle', 'coverage', 'speed', 'rank', 'settings']
const initial = (location.hash || '').replace('#', '')
const activePage = ref(VALID.includes(initial) ? initial : 'chat')
const selectedNo = ref(null)
const stageRef = ref(null)

const NAV = [
  { key: 'chat',     icon: 'agent',  label: '对话' },
  { key: 'pokedex',  icon: 'book',   label: '图鉴' },
  { key: 'library',  icon: 'layers', label: '资料库' },
  { key: 'battle',   icon: 'sword',  label: '伤害' },
  { key: 'coverage', icon: 'target', label: '打击面' },
  { key: 'speed',    icon: 'bolt',   label: '速度线' },
  { key: 'rank',     icon: 'trophy', label: '排行榜' },
]

const VIEWS = {
  pokedex: PokedexView,
  library: LibraryView,
  speed: SpeedView,
  battle: BattleView,
  coverage: CoverageView,
  rank: RankView,
  chat: ChatView,
  settings: SettingsView,
}

const currentView = computed(() => VIEWS[activePage.value])

function syncFromLocation() {
  const page = (location.hash || '').replace('#', '')
  if (VALID.includes(page) && page !== activePage.value) activePage.value = page
}

function goPage(page) {
  if (page !== activePage.value) {
    activePage.value = page
    if (location.hash !== '#' + page) history.pushState(null, '', '#' + page)
  }
  selectedNo.value = null
}

function openDetail(no) {
  if (no) selectedNo.value = no
}

function closeDrawer() {
  selectedNo.value = null
}

watch(activePage, () => {
  nextTick(() => stageRef.value?.scrollTo({ top: 0 }))
})

onMounted(() => {
  window.addEventListener('popstate', syncFromLocation)
  window.addEventListener('hashchange', syncFromLocation)
})
onUnmounted(() => {
  window.removeEventListener('popstate', syncFromLocation)
  window.removeEventListener('hashchange', syncFromLocation)
})
</script>

<template>
  <a class="skip" href="#main">跳到内容</a>
  <div class="shell">
    <header class="masthead">
      <div class="mast-inner">
        <button class="brand" @click="goPage('pokedex')" aria-label="回到图鉴首页">
          <span class="brand-mark" aria-hidden="true">
            <svg viewBox="0 0 40 40" fill="none">
              <circle cx="20" cy="20" r="15.5" stroke="currentColor" stroke-width="1.6" />
              <path d="M20 4.5v7M20 28.5v7M4.5 20h7M28.5 20h7" stroke="currentColor" stroke-width="1.6" />
              <path d="M8.4 20a11.6 11.6 0 0 1 23.2 0" stroke="var(--signal)" stroke-width="2.6" />
              <circle cx="20" cy="20" r="4.4" fill="var(--signal)" />
              <circle cx="20" cy="20" r="1.7" fill="var(--dark)" />
            </svg>
          </span>
          <span class="brand-tx">
            <span class="brand-word">CHAMPIONS</span>
            <span class="brand-sub">冠军分析台 · POKÉDEX</span>
          </span>
        </button>

        <nav class="nav" aria-label="主导航">
          <button
            v-for="item in NAV" :key="item.key"
            class="nav-btn" :class="{ on: activePage === item.key }"
            :aria-current="activePage === item.key ? 'page' : undefined"
            @click="goPage(item.key)"
          >
            <AppIcon :name="item.icon" :size="15" :stroke="1.8" />
            <span>{{ item.label }}</span>
          </button>
        </nav>

        <div class="mast-right">
          <span class="local"><i></i> LOCAL DATA</span>
          <button
            class="gear" :class="{ on: activePage === 'settings' }"
            aria-label="设置" title="设置"
            @click="goPage('settings')"
          >
            <AppIcon name="gear" :size="17" />
          </button>
        </div>
      </div>
      <div class="spectrum" aria-hidden="true">
        <span v-for="t in TYPE_ORDER" :key="t" :style="{ background: typeColor(t) }"></span>
      </div>
    </header>

    <main id="main" ref="stageRef" class="stage" :class="{ flush: activePage === 'chat' }">
      <Transition name="page" mode="out-in">
        <component
          :is="currentView" :key="activePage"
          @select="openDetail"
        />
      </Transition>
    </main>

    <DetailDrawer v-if="selectedNo" :no="selectedNo" @close="closeDrawer" @select="openDetail" />
  </div>
</template>

<style scoped>
.shell {
  display: flex;
  flex-direction: column;
  height: 100vh;
  min-height: 0;
}

.skip {
  position: fixed;
  top: -60px;
  left: 16px;
  z-index: 200;
  padding: 8px 14px;
  background: var(--surface);
  color: var(--ink);
  border: 2px solid var(--signal);
  font-weight: 700;
  text-decoration: none;
}
.skip:focus { top: 12px; }

/* ---------- masthead ---------- */
.masthead {
  flex: none;
  position: relative;
  z-index: 30;
  background: var(--dark);
  color: var(--dark-ink);
  box-shadow: 0 1px 0 rgba(255, 255, 255, .07);
}

.mast-inner {
  display: flex;
  align-items: center;
  gap: 26px;
  height: 68px;
  max-width: 1480px;
  margin: 0 auto;
  padding: 0 clamp(18px, 3vw, 40px);
}

.brand {
  display: flex;
  align-items: center;
  gap: 11px;
  flex: none;
  padding: 0;
  border: 0;
  background: transparent;
  color: inherit;
  cursor: pointer;
  text-align: left;
}

.brand-mark {
  width: 38px;
  height: 38px;
  display: flex;
  align-items: center;
  justify-content: center;
  color: #e7eee8;
  border: 1px solid var(--dark-line);
  background: var(--dark-2);
}
.brand-mark svg { width: 29px; height: 29px; display: block; }

.brand-tx { display: flex; flex-direction: column; gap: 3px; }
.brand-word {
  font-family: var(--font-disp);
  font-stretch: 87.5%;
  font-size: 17px;
  font-weight: 700;
  line-height: 1;
  letter-spacing: .17em;
  color: #f4f7f1;
}
.brand-sub {
  font-family: var(--font-mono);
  font-size: 9.5px;
  line-height: 1;
  color: var(--dark-muted);
  letter-spacing: .08em;
}

.nav {
  display: flex;
  align-self: stretch;
  gap: 2px;
  min-width: 0;
}

.nav-btn {
  position: relative;
  display: inline-flex;
  align-items: center;
  gap: 7px;
  padding: 0 12px;
  border: 0;
  background: transparent;
  color: var(--dark-muted);
  font-size: 12.5px;
  font-weight: 650;
  cursor: pointer;
  white-space: nowrap;
  transition: color .15s, background .15s;
}
.nav-btn:hover { color: var(--dark-ink); background: rgba(255, 255, 255, .045); }
.nav-btn.on { color: #fff; background: rgba(255, 255, 255, .055); }
.nav-btn.on::after {
  content: "";
  position: absolute;
  left: 12px;
  right: 12px;
  bottom: 0;
  height: 2px;
  background: var(--signal);
}

.mast-right {
  margin-left: auto;
  display: flex;
  align-items: center;
  gap: 14px;
  flex: none;
}
.local {
  display: inline-flex;
  align-items: center;
  gap: 7px;
  font-family: var(--font-mono);
  font-size: 9.5px;
  letter-spacing: .1em;
  color: var(--dark-muted);
}
.local i {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: #6fd39d;
  box-shadow: 0 0 0 3px rgba(111, 211, 157, .12);
}
.gear {
  width: 34px;
  height: 34px;
  display: flex;
  align-items: center;
  justify-content: center;
  border: 1px solid var(--dark-line);
  background: transparent;
  color: var(--dark-muted);
  cursor: pointer;
  transition: color .15s, border-color .15s, background .15s;
}
.gear:hover { color: var(--dark-ink); background: var(--dark-2); }
.gear.on { color: #fff; border-color: var(--signal); background: var(--dark-2); }

.spectrum { display: flex; height: 3px; }
.spectrum span { flex: 1; }

/* ---------- stage ---------- */
.stage {
  flex: 1;
  min-height: 0;
  overflow-y: auto;
  overflow-x: hidden;
}
.stage.flush { overflow: hidden; }

@media (max-width: 1120px) {
  .nav-btn { padding: 0 9px; }
  .local { display: none; }
}

@media (max-width: 920px) {
  .mast-inner {
    height: auto;
    flex-wrap: wrap;
    gap: 8px 16px;
    padding-top: 10px;
    padding-bottom: 0;
  }
  .nav {
    order: 3;
    width: 100%;
    height: 42px;
    overflow-x: auto;
    border-top: 1px solid var(--dark-line);
    scrollbar-width: none;
    mask-image: linear-gradient(90deg, #000 90%, transparent 100%);
    -webkit-mask-image: linear-gradient(90deg, #000 90%, transparent 100%);
  }
  .nav::-webkit-scrollbar { display: none; }
  .nav-btn { padding: 0 12px; }
  .nav-btn.on::after { left: 12px; right: 12px; }
  .mast-right { margin-left: auto; }
  .stage { scroll-behavior: smooth; }
}

@media (max-width: 520px) {
  .brand-sub { display: none; }
  .brand-mark { width: 34px; height: 34px; }
  .brand-mark svg { width: 26px; height: 26px; }
  .brand-word { font-size: 15px; letter-spacing: .13em; }
  .mast-inner { padding-top: 9px; }
}
</style>
