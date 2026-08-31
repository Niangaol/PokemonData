<script setup>
import { ref } from 'vue'
import PokedexView from './views/PokedexView.vue'
import DetailDrawer from './views/DetailDrawer.vue'
import ChatView from './views/ChatView.vue'
import SettingsView from './views/SettingsView.vue'
import SpeedView from './views/SpeedView.vue'
import BattleView from './views/BattleView.vue'
import CoverageView from './views/CoverageView.vue'
import RankView from './views/RankView.vue'

const activePage = ref('pokedex')
const selectedNo = ref(null)

function goPage(page) { activePage.value = page }
function openDetail(no) { selectedNo.value = no }
function closeDrawer() { selectedNo.value = null }
</script>

<template>
  <div class="layout">
    <aside class="sidebar">
      <div class="logo">
        <div class="logo-title">PokemonDex</div>
        <div class="logo-sub">宝可梦图鉴</div>
      </div>
      <nav>
        <button :class="{ active: activePage === 'pokedex' }" @click="goPage('pokedex')">📖 图鉴</button>
        <button :class="{ active: activePage === 'speed' }" @click="goPage('speed')">⚡ 速度线</button>
        <button :class="{ active: activePage === 'battle' }" @click="goPage('battle')">⚔️ 对战</button>
        <button :class="{ active: activePage === 'coverage' }" @click="goPage('coverage')">🎯 打击面</button>
        <button :class="{ active: activePage === 'rank' }" @click="goPage('rank')">🏆 排名</button>
        <button :class="{ active: activePage === 'chat' }" @click="goPage('chat')">🤖 AI 助手</button>
        <button :class="{ active: activePage === 'settings' }" @click="goPage('settings')">⚙️ 设置</button>
      </nav>
      <div class="footer">本机自托管</div>
    </aside>

    <main class="content">
      <PokedexView v-if="activePage === 'pokedex'" @select="openDetail" />
      <SpeedView v-else-if="activePage === 'speed'" @select="openDetail" />
      <BattleView v-else-if="activePage === 'battle'" />
      <CoverageView v-else-if="activePage === 'coverage'" @select="openDetail" />
      <RankView v-else-if="activePage === 'rank'" @select="openDetail" />
      <ChatView v-else-if="activePage === 'chat'" />
      <SettingsView v-else-if="activePage === 'settings'" />
    </main>

    <!-- 详情抽屉（覆盖在列表上方） -->
    <DetailDrawer v-if="selectedNo" :no="selectedNo" @close="closeDrawer" @select="openDetail" />
  </div>
</template>

<style>
* { box-sizing: border-box; margin: 0; }
body { font-family: -apple-system, "Segoe UI", "Microsoft YaHei", sans-serif; background: #f3f5f9; }
.layout { display: flex; height: 100vh; }
.sidebar {
  width: 220px; background: #fff; border-right: 1px solid #e5e7eb;
  display: flex; flex-direction: column; padding: 20px 12px;
}
.logo { text-align: center; margin-bottom: 24px; }
.logo-title { font-size: 22px; font-weight: 700; color: #1f2430; }
.logo-sub { font-size: 12px; color: #6b7280; margin-top: 4px; }
nav { display: flex; flex-direction: column; gap: 6px; flex: 1; }
nav button {
  text-align: left; padding: 12px 16px; border: none; border-radius: 8px;
  background: transparent; font-size: 15px; cursor: pointer; color: #1f2430;
}
nav button:hover { background: #e8eaef; }
nav button.active { background: #3b6fe0; color: #fff; }
.footer { font-size: 11px; color: #9ca3af; text-align: center; }
.content { flex: 1; overflow: auto; }
</style>
