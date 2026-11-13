<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { oemCatalogApi } from '@/api'
import type { OemCatalogCompareItem } from '@/api/types'
import { mapCatalogCompareResults } from '@/utils/oemCatalogCompare'

const route = useRoute()
const router = useRouter()
const loading = ref(false)
const error = ref('')
const items = ref<OemCatalogCompareItem[]>([])
const notFound = ref<string[]>([])
const fields = [
  ['oemBrand', 'OEM Brand'], ['oemNo1Display', 'OEM NO 1'], ['oemNo3', 'OEM NO 3'], ['oem2', 'OEM 2'], ['mr1', 'MR.1'], ['type', '类型'],
  ['h1Mm', 'H1'], ['h2Mm', 'H2'], ['h3Mm', 'H3'], ['h4Mm', 'H4'], ['d1Mm', 'D1'], ['d2Mm', 'D2'], ['d3Mm', 'D3'], ['d4Mm', 'D4'],
  ['d7Thread', 'D7'], ['d8Thread', 'D8'], ['media', 'Media'], ['mediaModel', 'MediaModel']
] as const

const oemNo1 = computed(() => {
  const raw = route.query.oemNo1
  return (Array.isArray(raw) ? raw : [raw]).filter((v): v is string => typeof v === 'string').slice(0, 6)
})

function display(item: OemCatalogCompareItem, key: string) {
  const value = item[key as keyof OemCatalogCompareItem]
  return value === null || value === undefined || value === '' ? '—' : String(value)
}

async function load() {
  if (oemNo1.value.length < 2) return
  loading.value = true
  error.value = ''
  try {
    const result = await oemCatalogApi.compare(oemNo1.value)
    const mapped = mapCatalogCompareResults(oemNo1.value, result.items)
    items.value = mapped.items
    notFound.value = mapped.notFound
  } catch (e: any) {
    error.value = e?.response?.data?.detail || e?.message || 'OEM 目录对比加载失败'
    ElMessage.error(error.value)
  } finally {
    loading.value = false
  }
}

onMounted(load)
</script>

<template>
  <div class="p-3 w-full">
    <div class="flex items-center gap-2 mb-3">
      <el-button size="small" @click="router.push('/admin/products')">返回产品管理</el-button>
      <h1 class="text-lg font-medium">OEM 目录批量对比</h1>
      <span class="text-xs text-muted">{{ items.length }} / {{ oemNo1.length }} 个目录记录已匹配</span>
    </div>
    <div v-if="error" class="hairline p-4 text-red-600">{{ error }}</div>
    <div v-else-if="loading" class="hairline p-4 text-muted">加载中…</div>
    <div v-else-if="oemNo1.length < 2" class="hairline p-4 text-muted">至少需要选择 2 个 OEM 目录记录才能开始对比。</div>
    <div v-else>
      <div v-if="notFound.length" class="mb-3 border border-[var(--color-border)] p-3 text-sm" role="status" data-testid="oem-compare-not-found">
        <div class="mb-2 font-medium">未匹配 {{ notFound.length }} 个 OEM 编号</div>
        <div class="flex flex-wrap gap-2">
          <code v-for="number in notFound" :key="number" class="break-all">{{ number }}</code>
        </div>
      </div>
      <div v-if="items.length < 2" class="hairline p-4 text-muted">当前只匹配到 {{ items.length }} 个目录记录，至少需要 2 个匹配项才能对比。</div>
      <div v-else class="hairline overflow-x-auto">
        <table class="w-full text-sm">
          <tbody>
            <tr v-for="[key, label] in fields" :key="key" class="border-b">
              <th class="text-left p-2 bg-[var(--color-bg-table-stripe)] whitespace-nowrap">{{ label }}</th>
              <td v-for="item in items" :key="item.oemNo1 + key" class="p-2 min-w-[160px]">{{ display(item, key) }}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>
  </div>
</template>
