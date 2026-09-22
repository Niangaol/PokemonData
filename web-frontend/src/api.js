const BASE = 'http://localhost:5000/api';

async function request(path, options = {}) {
  const resp = await fetch(BASE + path, {
    headers: { 'Content-Type': 'application/json', ...(options.headers || {}) },
    ...options,
  });
  if (!resp.ok) {
    const text = await resp.text().catch(() => '');
    throw new Error(text || `HTTP ${resp.status}`);
  }
  return resp.json();
}

export const api = {
  // Pokemon
  list(params = {}) {
    const q = new URLSearchParams();
    Object.entries(params).forEach(([k, v]) => {
      if (v !== null && v !== undefined && v !== '') q.set(k, v);
    });
    return request(`/pokemon?${q.toString()}`);
  },
  detail(no) {
    return request(`/pokemon/${no}`);
  },
  toggleFavorite(no) {
    return request(`/pokemon/${no}/favorite`, { method: 'POST' });
  },
  // Tags
  getTags() { return request('/tags'); },
  getPokemonTags(no) { return request(`/tags/pokemon/${no}`); },
  setPokemonTags(no, names) {
    return request(`/tags/pokemon/${no}`, { method: 'POST', body: JSON.stringify({ names }) });
  },
  // Notes
  getNote(no) { return request(`/notes/${no}`); },
  setNote(no, note) {
    return request(`/notes/${no}`, { method: 'POST', body: JSON.stringify({ note }) });
  },
  // Settings
  status() { return request('/settings/status'); },
  importData() { return request('/settings/import', { method: 'POST' }); },
  checkUpdate() { return request('/settings/update/check', { method: 'POST' }); },
  applyUpdate() { return request('/settings/update/apply', { method: 'POST' }); },
  updateAll(skipDownload = false) {
    return request('/settings/update-all', { method: 'POST', body: JSON.stringify({ skipDownload }) });
  },
  deriveData() { return request('/settings/derive', { method: 'POST' }); },
  getAiConfig() { return request('/settings/ai-config'); },
  saveAiConfig(cfg) {
    return request('/settings/ai-config', { method: 'POST', body: JSON.stringify(cfg) });
  },
  // Chat
  chatStatus() { return request('/chat/status'); },
  chatModels() { return request('/chat/models'); },
  getChatHistory() { return request('/chat/history'); },
  saveChatHistory(messages) {
    return request('/chat/history', { method: 'POST', body: JSON.stringify({ messages }) });
  },
  clearChatHistory() { return request('/chat/history', { method: 'DELETE' }); },
  imageUrl(no) { return `${BASE}/pokemon/${no}/image`; },
  async chatStream(messages, model, onEvent, signal) {
    const resp = await fetch(`${BASE}/chat/stream`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ model, messages }),
      signal,
    });
    if (!resp.ok || !resp.body) throw new Error(`HTTP ${resp.status}`);

    const reader = resp.body.getReader();
    const decoder = new TextDecoder();
    let buffer = '';
    while (true) {
      const { done, value } = await reader.read();
      if (done) break;
      buffer += decoder.decode(value, { stream: true });
      const lines = buffer.split('\n\n');
      buffer = lines.pop();
      for (const line of lines) {
        if (line.startsWith('data: ')) {
          const payload = line.slice(6).trim();
          if (!payload) continue;
          try {
            const obj = JSON.parse(payload);
            onEvent(obj);
          } catch { /* ignore malformed */ }
        }
      }
    }
  },
};
