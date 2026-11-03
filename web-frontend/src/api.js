const ENV_BASE = (import.meta.env.VITE_API_BASE || '').replace(/\/+$/, '')
export const API_BASE = ENV_BASE
const API = API_BASE + '/api'

async function request(path, options = {}) {
  const resp = await fetch(API + path, {
    ...options,
    headers: {
      ...(options.body ? { 'Content-Type': 'application/json' } : {}),
      ...(options.headers || {}),
    },
  })
  if (!resp.ok) {
    const text = await resp.text().catch(() => '')
    let message = text
    try { message = JSON.parse(text)?.message || text } catch { /* keep raw text */ }
    throw new Error(message || `HTTP ${resp.status}`)
  }
  return resp.json()
}

const post = (path, body, options = {}) => request(path, { method: 'POST', body: JSON.stringify(body ?? {}), ...options })
const get = path => request(path)

/** Resolve a server-relative asset path (works in dev proxy and single-process production). */
export function assetUrl(path) {
  if (!path) return ''
  if (/^https?:\/\//i.test(path) || path.startsWith('data:')) return path
  return API_BASE + (path.startsWith('/') ? path : '/' + path)
}

export const api = {
  base: API_BASE,
  asset: assetUrl,

  // ---- Pokédex ----
  list(params = {}) {
    const q = new URLSearchParams()
    Object.entries(params).forEach(([k, v]) => {
      if (v !== null && v !== undefined && v !== '') q.set(k, v)
    })
    return get(`/pokemon?${q.toString()}`)
  },
  detail(no) { return get(`/pokemon/${no}`) },
  toggleFavorite(no) { return post(`/pokemon/${no}/favorite`) },
  imageUrl(no) { return API + `/pokemon/${no}/image` },
  sprite(no, path) { return path ? assetUrl(path) : API + `/pokemon/${no}/image` },

  // ---- tags / notes ----
  getTags() { return get('/tags') },
  getPokemonTags(no) { return get(`/tags/pokemon/${no}`) },
  setPokemonTags(no, names) { return post(`/tags/pokemon/${no}`, { names }) },
  getNote(no) { return get(`/notes/${no}`) },
  setNote(no, note) { return post(`/notes/${no}`, { note }) },

  // ---- settings / data ----
  status() { return get('/settings/status') },
  importData() { return post('/settings/import') },
  checkUpdate() { return post('/settings/update/check') },
  applyUpdate() { return post('/settings/update/apply') },
  updateAll(skipDownload = false) { return post('/settings/update-all', { skipDownload }) },
  deriveData() { return post('/settings/derive') },
  getAiConfig() { return get('/settings/ai-config') },
  saveAiConfig(cfg) { return post('/settings/ai-config', cfg) },

  // ---- reference library ----
  referenceMoves(params = {}) {
    const q = new URLSearchParams()
    Object.entries(params).forEach(([k, v]) => {
      if (v !== null && v !== undefined && v !== '' && v !== false) q.set(k, v)
    })
    return get(`/reference/moves?${q.toString()}`)
  },
  referenceMove(no) { return get(`/reference/moves/${no}`) },
  referenceAbilities(params = {}) {
    const q = new URLSearchParams()
    Object.entries(params).forEach(([k, v]) => {
      if (v !== null && v !== undefined && v !== '' && v !== false) q.set(k, v)
    })
    return get(`/reference/abilities?${q.toString()}`)
  },
  referenceAbility(id) { return get(`/reference/abilities/${encodeURIComponent(id)}`) },
  referenceItems(params = {}) {
    const q = new URLSearchParams()
    Object.entries(params).forEach(([k, v]) => {
      if (v !== null && v !== undefined && v !== '' && v !== false) q.set(k, v)
    })
    return get(`/reference/items?${q.toString()}`)
  },
  referenceItem(key) { return get(`/reference/items/${encodeURIComponent(key)}`) },
  combatOptions() { return get('/reference/combat-options') },

  // ---- battle / champions ----
  roster() { return get('/battle/roster') },
  damage(payload, signal) { return post('/battle/damage', payload, { signal }) },
  coverage(payload, signal) { return post('/battle/coverage', payload, { signal }) },
  coverageDuel(payload, signal) { return post('/battle/coverage-duel', payload, { signal }) },
  teamImport(text) { return post('/battle/team/import', { text }) },
  abilities() { return get('/battle/abilities') },
  battleSearchPokemon(q) { return get(`/battle/search/pokemon?q=${encodeURIComponent(q)}`) },
  battleSearchMoves(q, no) {
    return get(`/battle/search/moves?q=${encodeURIComponent(q)}${no ? `&no=${no}` : ''}`)
  },
  usage(no) { return get(`/battle/usage?no=${no}`) },
  opggUsage(no) { return get(`/battle/opgg-usage?no=${no}`) },
  opggDouble() { return get('/battle/opgg-double') },
  speedAll() { return get('/battle/speed') },
  refreshBattle() { return post('/battle/refresh') },

  // ---- championslab ----
  clabRank() { return get('/battle/clab-rank') },
  clabSpeed() { return get('/battle/clab-speed') },
  clabUsage(no) { return get(`/battle/clab-usage?no=${no}`) },
  clabCorePairs(no) { return get(`/battle/clab-core-pairs?no=${no}`) },
  clabMeta() { return get('/battle/clab-meta') },

  // ---- chat ----
  chatStatus() { return get('/chat/status') },
  chatModels() { return get('/chat/models') },
  chatTools() { return get('/chat/tools') },
  getChatHistory() { return get('/chat/history') },
  saveChatHistory(messages) { return post('/chat/history', { messages }) },
  clearChatHistory() { return request('/chat/history', { method: 'DELETE' }) },

  async chatStream(messages, model, onEvent, signal) {
    const resp = await fetch(`${API}/chat/stream`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ model, messages }),
      signal,
    })
    if (!resp.ok || !resp.body) throw new Error(`HTTP ${resp.status}`)

    const reader = resp.body.getReader()
    const decoder = new TextDecoder()
    let buffer = ''
    while (true) {
      const { done, value } = await reader.read()
      if (done) break
      buffer += decoder.decode(value, { stream: true })
      const lines = buffer.split('\n\n')
      buffer = lines.pop()
      for (const line of lines) {
        if (!line.startsWith('data: ')) continue
        const payload = line.slice(6).trim()
        if (!payload) continue
        try { onEvent(JSON.parse(payload)) } catch { /* ignore malformed frame */ }
      }
    }
  },
}
