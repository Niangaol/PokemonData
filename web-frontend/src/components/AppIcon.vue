<script setup>
import { computed } from 'vue'

const props = defineProps({
  name: { type: String, required: true },
  size: { type: [Number, String], default: 18 },
  stroke: { type: [Number, String], default: 1.7 },
})

// 手绘线性图标集：统一 24 视框、圆头圆角、1.7 描边
const ICONS = {
  chat: '<path d="M20.5 12.1c0 4.05-3.8 7.3-8.5 7.3-1.03 0-2.02-.16-2.93-.45L4.2 20.6l1.35-3.9C4.3 15.35 3.5 13.8 3.5 12.1c0-4.05 3.8-7.3 8.5-7.3s8.5 3.25 8.5 7.3Z"/><path d="M8.6 12h.01M12 12h.01M15.4 12h.01"/>',
  book: '<path d="M4 5.6A2.1 2.1 0 0 1 6.1 3.5H11v17H6.1A2.1 2.1 0 0 1 4 18.4V5.6Z"/><path d="M20 5.6a2.1 2.1 0 0 0-2.1-2.1H13v17h4.9A2.1 2.1 0 0 0 20 18.4V5.6Z"/><path d="M12 3.5v17"/>',
  sword: '<path d="M20.6 3.4h-3.1L9.3 11.6l3.1 3.1 8.2-8.2V3.4Z"/><path d="m9.6 12.4-6 6 2 2 6-6"/><path d="m6.4 15.6 2 2"/>',
  target: '<circle cx="12" cy="12" r="8.4"/><circle cx="12" cy="12" r="3.6"/><path d="M12 1.8v3.2M12 19v3.2M1.8 12H5M19 12h3.2"/>',
  bolt: '<path d="M13.6 2.4 5.2 13.4h4.9L8.6 21.6 17.6 10.6h-4.9l.9-8.2Z"/>',
  trophy: '<path d="M7 3.8h10v4.4a5 5 0 0 1-10 0V3.8Z"/><path d="M7 5.3H4.4v1.5a3 3 0 0 0 3 3M17 5.3h2.6v1.5a3 3 0 0 1-3 3"/><path d="M12 13.2v3.9M8.4 20.4h7.2"/>',
  gear: '<circle cx="12" cy="12" r="3.2"/><path d="m19.5 13.1.1-1.1-.1-1.1 1.9-1.4-1.9-3.2-2.2.9a7.6 7.6 0 0 0-1.7-1L15.2 3.3h-3.7l-.4 2.5c-.6.25-1.18.6-1.7 1l-2.2-.9-1.9 3.2 1.9 1.4-.1 1.1.1 1.1-1.9 1.4 1.9 3.2 2.2-.9c.52.4 1.1.75 1.7 1l.4 2.5h3.7l.4-2.5a7.6 7.6 0 0 0 1.7-1l2.2.9 1.9-3.2-1.9-1.4Z"/>',
  search: '<circle cx="10.6" cy="10.6" r="6.6"/><path d="m15.6 15.6 4.6 4.6"/>',
  heart: '<path d="M12 20.2S4.2 15.3 4.2 10.2a4.5 4.5 0 0 1 7.8-3 4.5 4.5 0 0 1 7.8 3c0 5.1-7.8 10-7.8 10Z"/>',
  filter: '<path d="M3.4 5.4h17.2l-6.6 7.6v6.2l-4 1.8v-8L3.4 5.4Z"/>',
  'chev-down': '<path d="m6.2 9.6 5.8 5.8 5.8-5.8"/>',
  'chev-up': '<path d="m6.2 14.4 5.8-5.8 5.8 5.8"/>',
  'chev-right': '<path d="m9.6 6.2 5.8 5.8-5.8 5.8"/>',
  'chev-left': '<path d="m14.4 6.2-5.8 5.8 5.8 5.8"/>',
  close: '<path d="M6.2 6.2 17.8 17.8M17.8 6.2 6.2 17.8"/>',
  send: '<path d="M20.8 3.4 3.4 10.6l6.6 2.4 2.4 6.6 8.4-16.2Z"/><path d="m10 13 4.6-4.6"/>',
  refresh: '<path d="M20.2 12a8.2 8.2 0 1 1-2.5-5.9"/><path d="M20.8 3.6v4.6h-4.6"/>',
  agent: '<rect x="6.2" y="7.4" width="11.6" height="10.2" rx="3.2"/><path d="M12 3.4v4M9.4 11.6h.01M14.6 11.6h.01M3.4 11.5v2M20.6 11.5v2M9.4 14.6h5.2"/>',
  grid: '<rect x="3.6" y="3.6" width="7" height="7" rx="2"/><rect x="13.4" y="3.6" width="7" height="7" rx="2"/><rect x="3.6" y="13.4" width="7" height="7" rx="2"/><rect x="13.4" y="13.4" width="7" height="7" rx="2"/>',
  rows: '<path d="M3.8 6.4h16.4M3.8 12h16.4M3.8 17.6h16.4"/>',
  star: '<path d="m12 3.2 2.7 5.5 6 .9-4.35 4.25 1.03 6-5.38-2.83-5.38 2.83 1.03-6L3.3 9.6l6-.9L12 3.2Z"/>',
  shield: '<path d="M12 3.3 19.2 5.9v6c0 4.1-3 7.3-7.2 8.8-4.2-1.5-7.2-4.7-7.2-8.8v-6L12 3.3Z"/>',
  layers: '<path d="m12 3.3 8.6 4.5L12 12.3 3.4 7.8 12 3.3Z"/><path d="m3.9 12 8.1 4.3 8.1-4.3"/><path d="m3.9 16 8.1 4.3 8.1-4.3"/>',
  info: '<circle cx="12" cy="12" r="8.4"/><path d="M12 10.8v5.4M12 7.9h.01"/>',
  check: '<path d="m4.8 12.4 4.9 4.9 9.5-10.6"/>',
  plus: '<path d="M12 5.2v13.6M5.2 12h13.6"/>',
  minus: '<path d="M5.2 12h13.6"/>',
  sort: '<path d="M7.2 4.6v14.8M7.2 19.4 4 16.2M7.2 19.4l3.2-3.2"/><path d="M16.8 19.4V4.6M16.8 4.6 13.6 7.8M16.8 4.6l3.2 3.2"/>',
  users: '<circle cx="9.2" cy="8.4" r="3.4"/><path d="M3.6 19.6c0-3.1 2.5-5.2 5.6-5.2s5.6 2.1 5.6 5.2"/><path d="M16 5.6a3.4 3.4 0 0 1 0 6.4M17.4 14.6c1.9.6 3.2 2.2 3.2 4.4"/>',
  copy: '<rect x="8.6" y="8.6" width="11.8" height="11.8" rx="2.6"/><path d="M15.4 5.6a2.6 2.6 0 0 0-2.6-2.6H6.2A2.6 2.6 0 0 0 3.6 5.6v6.6a2.6 2.6 0 0 0 2.6 2.6"/>',
  expand: '<path d="M14.4 3.6h6v6M9.6 20.4h-6v-6M20.4 3.6l-7 7M3.6 20.4l7-7"/>',
  chart: '<path d="M4 20h16"/><path d="M7.4 20V11M12 20V4.6M16.6 20v-6.4"/>',
  keyboard: '<rect x="2.6" y="6.4" width="18.8" height="11.2" rx="2.6"/><path d="M6.4 10h.01M9.8 10h.01M13.2 10h.01M16.6 10h.01M8 13.8h8"/>',
  spark: '<path d="M12 3.4 13.7 8.4 18.6 10 13.7 11.7 12 16.6 10.3 11.7 5.4 10 10.3 8.4 12 3.4Z"/><path d="M18.4 15.4l.7 2 2 .7-2 .7-.7 2-.7-2-2-.7 2-.7.7-2Z"/>',
  dot: '<circle cx="12" cy="12" r="3"/>',
  swap: '<path d="M4.6 8.4h13M14.4 5.2l3.2 3.2-3.2 3.2"/><path d="M19.4 15.6h-13M9.6 12.4 6.4 15.6l3.2 3.2"/>',
  scale: '<path d="M12 4.2v15.6M6.4 19.8h11.2"/><path d="M4 9.2h16"/><path d="M6.8 9.2 4.4 14.6a2.9 2.9 0 0 0 4.8 0L6.8 9.2Z"/><path d="M17.2 9.2l-2.4 5.4a2.9 2.9 0 0 0 4.8 0l-2.4-5.4Z"/>',
  terminal: '<rect x="3.2" y="4.6" width="17.6" height="14.8" rx="2.2"/><path d="m7.2 9.2 2.8 2.8-2.8 2.8M12.6 15.4h4.2"/>',
  sliders: '<path d="M4.2 7.2h9.6M17.6 7.2h2.2M4.2 12h3.2M11.2 12h8.6M4.2 16.8h11.6M19.6 16.8h.2"/><circle cx="15.6" cy="7.2" r="1.8"/><circle cx="9.2" cy="12" r="1.8"/><circle cx="17.6" cy="16.8" r="1.8"/>',
  database: '<ellipse cx="12" cy="5.8" rx="7.2" ry="2.8"/><path d="M4.8 5.8v12.4c0 1.55 3.22 2.8 7.2 2.8s7.2-1.25 7.2-2.8V5.8"/><path d="M4.8 12c0 1.55 3.22 2.8 7.2 2.8s7.2-1.25 7.2-2.8"/>',
  cpu: '<rect x="7.2" y="7.2" width="9.6" height="9.6" rx="1.6"/><path d="M9.8 3.4v3.8M14.2 3.4v3.8M9.8 16.8v3.8M14.2 16.8v3.8M3.4 9.8h3.8M3.4 14.2h3.8M16.8 9.8h3.8M16.8 14.2h3.8"/>',
  flag: '<path d="M5.4 20.6V4.2M5.4 4.8h11.8l-2.2 4.1 2.2 4.1H5.4"/>',
}

const filled = computed(() => props.name === 'heart-filled' || props.name === 'star-filled')
const realName = computed(() => props.name.replace('-filled', ''))
</script>

<template>
  <svg
    class="app-ico"
    :width="size" :height="size" viewBox="0 0 24 24"
    :fill="filled ? 'currentColor' : 'none'"
    :stroke="filled ? 'none' : 'currentColor'"
    :stroke-width="stroke" stroke-linecap="round" stroke-linejoin="round"
    v-html="ICONS[realName] || ICONS.dot"
  />
</template>

<style scoped>
.app-ico { display: block; flex: none; }
</style>
