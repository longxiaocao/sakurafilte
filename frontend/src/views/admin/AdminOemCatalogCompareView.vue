<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'

const { t } = useI18n()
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
  ['oemBrand', 'OEM Brand'], ['oemNo1Display', 'OEM NO 1'], ['oemNo3', 'OEM NO 3'], ['oem2', 'OEM 2'], ['mr1', 'MR.1'], ['type', t('pub.fields.type')],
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

// 与公开对比/旧后台对比同口径：slot=1 为主线图，无主图时回退第一张；无图返回 null 由模板显示占位
function primaryImage(item: OemCatalogCompareItem): string | null {
  const images = item.images
  if (!images || images.length === 0) return null
  const primary = images.find((img) => img.slot === 1 || img.isPrimary)
  return primary?.imageUrl || images.find((img) => img.imageUrl)?.imageUrl || null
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
    error.value = e?.response?.data?.detail || e?.message || t('admin.oemcatalogcompareview.load_failed')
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
      <el-button size="small" @click="router.push('/admin/products')">{{ t('admin.oemcatalogcompareview.back_to_products') }}</el-button>
      <h1 class="text-lg font-medium">{{ t('admin.oemcatalogcompareview.title') }}</h1>
      <span class="text-xs text-muted">{{ t('admin.oemcatalogcompareview.matched', { matched: items.length, total: oemNo1.length }) }}</span>
    </div>
    <div v-if="error" class="hairline p-4 text-red-600">{{ error }}</div>
    <div v-else-if="loading" class="hairline p-4 text-muted">{{ t('pub.loading') }}</div>
    <div v-else-if="oemNo1.length < 2" class="hairline p-4 text-muted">{{ t('admin.oemcatalogcompareview.need_two') }}</div>
    <div v-else>
      <div v-if="notFound.length" class="mb-3 border border-[var(--color-border)] p-3 text-sm" role="status" data-testid="oem-compare-not-found">
        <div class="mb-2 font-medium">{{ t('admin.oemcatalogcompareview.not_found', { count: notFound.length }) }}</div>
        <div class="flex flex-wrap gap-2">
          <code v-for="number in notFound" :key="number" class="break-all">{{ number }}</code>
        </div>
      </div>
      <div v-if="items.length < 2" class="hairline p-4 text-muted">{{ t('admin.oemcatalogcompareview.need_two_matched', { count: items.length }) }}</div>
      <div v-else class="hairline overflow-x-auto">
        <table class="w-full text-sm">
          <tbody>
            <!-- 主图行：与公开对比/旧后台对比同设计，有图显示 60x60 缩略图，无图显示占位 -->
            <tr class="border-b">
              <th class="text-left p-2 bg-[var(--color-bg-table-stripe)] whitespace-nowrap">{{ t('admin.oemcatalogcompareview.field_image') }}</th>
              <td v-for="item in items" :key="item.oemNo1 + '-image'" class="p-2 min-w-[160px]" data-testid="oem-compare-primary-image">
                <img
                  v-if="primaryImage(item)"
                  :src="primaryImage(item)!"
                  :alt="item.oemNo1Display"
                  class="w-12 h-12 object-contain rounded border"
                  loading="lazy"
                  @error="(e) => { const target = e.target as HTMLImageElement; if (target) target.style.display = 'none' }"
                />
                <span v-else class="text-muted">—</span>
              </td>
            </tr>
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
