<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'

const { t } = useI18n()
import { useRoute } from 'vue-router'
import { ElMessage } from 'element-plus'
import { Refresh, Search } from '@element-plus/icons-vue'
import { oemCatalogApi } from '@/api'
import type { OemCatalogProduct, OemCatalogProductDetail, OemCatalogSummary, OemCatalogCrossReference, OemCatalogApplication } from '@/api/types'

const route = useRoute()
const loading = ref(false)
const detailLoading = ref(false)
const summary = ref<OemCatalogSummary | null>(null)
const rows = ref([] as Awaited<ReturnType<typeof oemCatalogApi.list>>['items'])
const total = ref(0)
const page = ref(1)
const pageSize = 50
const requestedOemNo1 = typeof route.query.oemNo1 === 'string' ? route.query.oemNo1 : ''
const query = ref(requestedOemNo1)
const pendingDetailOemNo1 = ref(requestedOemNo1)
const drawerOpen = ref(false)
const detail = ref<OemCatalogProductDetail | null>(null)
const detailTab = ref('xrefs')
const xrefRows = ref<OemCatalogCrossReference[]>([])
const xrefTotal = ref(0)
const xrefPage = ref(1)
const applicationRows = ref<OemCatalogApplication[]>([])
const applicationTotal = ref(0)
const applicationPage = ref(1)
const detailListPageSize = 20
const xrefLoading = ref(false)
const applicationLoading = ref(false)
const readOnlyCatalog = true

const specEntries = computed(() => Object.entries(detail.value?.specPayload ?? {}).filter(([, value]) => value !== null && value !== ''))
function errorDetail(error: unknown, fallback: string): string {
  if (typeof error === 'object' && error !== null && 'response' in error) {
    const response = (error as { response?: { data?: { detail?: unknown } } }).response
    if (typeof response?.data?.detail === 'string') return response.data.detail
  }
  return fallback
}

async function load() {
  loading.value = true
  try {
    const [nextSummary, result] = await Promise.all([
      oemCatalogApi.summary(),
      oemCatalogApi.list({ q: query.value.trim() || undefined, page: page.value, pageSize })
    ])
    summary.value = nextSummary
    rows.value = result.items
    total.value = result.total
    if (pendingDetailOemNo1.value) {
      const requested = pendingDetailOemNo1.value
      const matched = result.items.find((item) =>
        item.oemNo1 === requested || item.oemNo1Display === requested
      )
      if (matched) {
        pendingDetailOemNo1.value = ''
        await openDetail(matched.oemNo1)
      }
    }
  } catch (error: unknown) {
    ElMessage.error(errorDetail(error, t('admin.oemcatalogview.unavailable')))
  } finally {
    loading.value = false
  }
}

function search() { page.value = 1; load() }
async function openDetail(oemNo1: string) {
  drawerOpen.value = true
  detail.value = null
  detailTab.value = 'xrefs'
  xrefRows.value = []
  xrefTotal.value = 0
  xrefPage.value = 1
  applicationRows.value = []
  applicationTotal.value = 0
  applicationPage.value = 1
  detailLoading.value = true
  try {
    detail.value = await oemCatalogApi.detail(oemNo1)
    xrefTotal.value = detail.value.crossReferenceCount
    applicationTotal.value = detail.value.machineApplicationCount
    await loadXrefs()
  }
  catch (error: unknown) { ElMessage.error(errorDetail(error, t('admin.oemcatalogview.detail_load_failed'))) }
  finally { detailLoading.value = false }
}
async function loadXrefs() {
  if (!detail.value) return
  xrefLoading.value = true
  try {
    const result = await oemCatalogApi.xrefs(detail.value.oemNo1, { page: xrefPage.value, pageSize: detailListPageSize })
    xrefRows.value = result.items
    xrefTotal.value = result.total
  } catch (error: unknown) { ElMessage.error(errorDetail(error, t('admin.oemcatalogview.xref_load_failed'))) }
  finally { xrefLoading.value = false }
}
async function loadApplications() {
  if (!detail.value) return
  applicationLoading.value = true
  try {
    const result = await oemCatalogApi.applications(detail.value.oemNo1, { page: applicationPage.value, pageSize: detailListPageSize })
    applicationRows.value = result.items
    applicationTotal.value = result.total
  } catch (error: unknown) { ElMessage.error(errorDetail(error, t('admin.oemcatalogview.machine_load_failed'))) }
  finally { applicationLoading.value = false }
}
function onDetailTabChange(tab: string | number) {
  detailTab.value = String(tab)
  if (detailTab.value === 'xrefs' && !xrefRows.value.length && xrefTotal.value > 0) loadXrefs()
  if (detailTab.value === 'applications' && !applicationRows.value.length && applicationTotal.value > 0) loadApplications()
}
function closeDetail() {
  drawerOpen.value = false
  detail.value = null
  xrefRows.value = []
  applicationRows.value = []
}

onMounted(load)
</script>

<template>
  <main class="p-4 max-w-7xl mx-auto" data-testid="oem-catalog-page">
    <div class="flex items-start justify-between gap-3 mb-4">
      <div><h1 class="text-lg font-medium">{{ t('admin.oemcatalogview.title') }}</h1><p class="text-sm text-[var(--color-text-muted)]">{{ t('admin.oemcatalogview.subtitle') }}</p></div>
      <el-button :loading="loading" circle aria-:label="t('common.refresh')" @click="load"><el-icon><Refresh /></el-icon></el-button>
    </div>
    <section v-if="summary" class="grid grid-cols-2 md:grid-cols-3 xl:grid-cols-6 gap-px bg-[var(--color-border)] hairline mb-4">
      <div v-for="item in [ ['OEM', summary.oemProductCount], [t('admin.oemcatalogview.sum_spec'), summary.productWithSpecCount], [t('admin.oemcatalogview.sum_xref'), summary.crossReferenceCount], [t('admin.oemcatalogview.sum_machine'), summary.machineApplicationCount], [t('admin.oemcatalogview.sum_mr1'), summary.activeMr1MappingCount], [t('admin.oemcatalogview.sum_batch'), summary.lastPublishedBatchId ?? '-'] ]" :key="item[0]" class="bg-[var(--color-bg)] p-3">
        <div class="text-xs text-[var(--color-text-muted)]">{{ item[0] }}</div><div class="font-mono text-base mt-1">{{ item[1] }}</div>
      </div>
    </section>
    <section class="hairline p-3">
      <div class="flex gap-2 mb-3"><el-input v-model="query" data-testid="oem-catalog-search" clearable :placeholder="t('admin.oemcatalogview.search_placeholder')" @keyup.enter="search"><template #prefix><el-icon><Search /></el-icon></template></el-input><el-button type="primary" @click="search">{{ t('pub.search') }}</el-button></div>
      <el-table v-loading="loading" :data="rows" row-key="oemNo1" @row-click="(row: OemCatalogProduct) => openDetail(row.oemNo1)">
        <el-table-column prop="oemNo1Display" label="OEM NO 1" min-width="170"><template #default="{ row }"><span class="font-mono">{{ row.oemNo1Display }}</span></template></el-table-column>
        <el-table-column prop="crossReferenceCount" :label="t('admin.oemcatalogview.col_xref')" width="90" align="right" /><el-table-column prop="machineApplicationCount" :label="t('admin.oemcatalogview.col_machine')" width="90" align="right" />
        <el-table-column prop="activeMr1" label="MR.1" width="130"><template #default="{ row }"><span v-if="!row.activeMr1">{{ t('admin.oemcatalogview.mr1_empty') }}</span><span v-else>{{ row.activeMr1 }}</span></template></el-table-column>
        <el-table-column :label="t('admin.oemcatalogview.col_conflict')" width="75" align="right"><template #default="{ row }">{{ row.specConflictFieldCount || '-' }}</template></el-table-column>
      </el-table>
      <div class="flex justify-end mt-3"><el-pagination v-model:current-page="page" :page-size="pageSize" :total="total" layout="total, prev, pager, next" @current-change="load" /></div>
    </section>
    <el-drawer v-model="drawerOpen" size="min(760px, 96vw)" :title="t('admin.oemcatalogview.detail_title')" @close="closeDetail"><el-skeleton v-if="detailLoading" :rows="8" animated /><template v-else-if="detail"><div class="font-mono text-lg">{{ detail.oemNo1Display }}</div><div class="grid grid-cols-3 gap-2 my-4 text-sm"><div>{{ t('admin.oemcatalogview.col_xref') }}<br><b>{{ detail.crossReferenceCount }}</b></div><div>{{ t('admin.oemcatalogview.col_machine') }}<br><b>{{ detail.machineApplicationCount }}</b></div><div>MR.1<br><b>{{ detail.activeMr1 || t('admin.oemcatalogview.currently_empty') }}</b></div></div><el-alert v-if="readOnlyCatalog" type="info" :closable="false" :title="t('admin.oemcatalogview.readonly_alert')" class="mb-4" /><el-alert v-if="detail.specConflictFieldCount" type="warning" :closable="false" :title="t('admin.oemcatalogview.spec_conflict_alert', { count: detail.specConflictFieldCount })" class="mb-3" /><el-tabs v-model="detailTab" @tab-change="onDetailTabChange"><el-tab-pane :label="t('admin.oemcatalogview.col_xref')" name="xrefs"><el-table v-loading="xrefLoading" :data="xrefRows" size="small"><el-table-column prop="productName1" :label="t('admin.oemcatalogview.col_product_name')" min-width="150" /><el-table-column prop="oemBrand" :label="t('admin.oemcatalogview.col_oem_brand')" min-width="110" /><el-table-column prop="oemNo3" label="OEM NO 3" min-width="130" /><el-table-column prop="sourceRowNos" :label="t('admin.oemcatalogview.col_source_row')" min-width="100"><template #default="{ row }">{{ row.sourceRowNos.join(', ') }}</template></el-table-column><el-table-column prop="mergedSourceRowCount" :label="t('admin.oemcatalogview.col_merged_rows')" width="90" align="right" /></el-table><div class="flex justify-end mt-2"><el-pagination v-model:current-page="xrefPage" :page-size="detailListPageSize" :total="xrefTotal" layout="total, prev, pager, next" @current-change="loadXrefs" /></div></el-tab-pane><el-tab-pane :label="t('admin.oemcatalogview.tab_machine')" name="applications"><el-table v-loading="applicationLoading" :data="applicationRows" size="small"><el-table-column prop="machineBrand" :label="t('admin.oemcatalogview.col_machine_brand')" min-width="110" /><el-table-column prop="machineModel" :label="t('admin.oemcatalogview.col_machine_model')" min-width="120" /><el-table-column prop="modelName" :label="t('admin.oemcatalogview.col_model_name')" min-width="120" /><el-table-column prop="engineBrand" :label="t('admin.oemcatalogview.col_engine_brand')" min-width="110" /><el-table-column prop="engineModel" :label="t('admin.oemcatalogview.col_engine_model')" min-width="120" /><el-table-column prop="productionDate" :label="t('admin.oemcatalogview.col_production_date')" min-width="100" /><el-table-column prop="power" :label="t('admin.oemcatalogview.col_power')" min-width="80" /><el-table-column prop="sourceRowNo" :label="t('admin.oemcatalogview.col_source_row')" width="80" align="right" /></el-table><div class="flex justify-end mt-2"><el-pagination v-model:current-page="applicationPage" :page-size="detailListPageSize" :total="applicationTotal" layout="total, prev, pager, next" @current-change="loadApplications" /></div></el-tab-pane></el-tabs><el-descriptions :title="t('admin.oemcatalogview.spec_title')" :column="1" border class="mt-4"><el-descriptions-item v-for="[key, value] in specEntries" :key="key" :label="key">{{ value }}</el-descriptions-item><el-descriptions-item v-if="!specEntries.length" :label="t('admin.oemcatalogview.spec_title')">{{ t('admin.oemcatalogview.currently_empty') }}</el-descriptions-item></el-descriptions></template></el-drawer>
  </main>
</template>
