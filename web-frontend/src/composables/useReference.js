import { ref } from 'vue'
import { api } from '../api'

/** 资料库加载：列表与详情各自用序号守卫，旧请求不会覆盖新选择。 */
export function useReference() {
  const items = ref([])
  const total = ref(0)
  const page = ref(1)
  const pageSize = ref(80)
  const facets = ref({})
  const available = ref(true)
  const note = ref('')
  const loading = ref(false)
  const error = ref('')
  const detail = ref(null)
  const detailLoading = ref(false)
  const detailError = ref('')
  let listSeq = 0
  let detailSeq = 0

  async function load(tab, filters = {}) {
    const mine = ++listSeq
    loading.value = true
    error.value = ''
    const params = { ...filters, page: page.value, pageSize: pageSize.value }
    try {
      const result = tab === 'moves'
        ? await api.referenceMoves(params)
        : tab === 'abilities'
          ? await api.referenceAbilities(params)
          : await api.referenceItems(params)
      if (mine !== listSeq) return
      items.value = result.items || []
      total.value = result.total || 0
      facets.value = result.facets || {}
      available.value = result.available !== false
      note.value = result.note || ''
    } catch (e) {
      if (mine !== listSeq) return
      items.value = []
      total.value = 0
      error.value = e.message || '资料加载失败'
    } finally {
      if (mine === listSeq) loading.value = false
    }
  }

  async function select(tab, key) {
    if (key === null || key === undefined) {
      detail.value = null
      return
    }
    const mine = ++detailSeq
    detailLoading.value = true
    detailError.value = ''
    try {
      const result = tab === 'moves'
        ? await api.referenceMove(key)
        : tab === 'abilities'
          ? await api.referenceAbility(key)
          : await api.referenceItem(key)
      if (mine !== detailSeq) return
      detail.value = result
    } catch (e) {
      if (mine !== detailSeq) return
      detail.value = null
      detailError.value = e.message || '详情加载失败'
    } finally {
      if (mine === detailSeq) detailLoading.value = false
    }
  }

  function clearDetail() {
    detailSeq++
    detail.value = null
    detailError.value = ''
  }

  return {
    items, total, page, pageSize, facets, available, note,
    loading, error, detail, detailLoading, detailError,
    load, select, clearDetail,
  }
}
