<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'

const { t } = useI18n()
import { ElMessage } from 'element-plus'
import { Refresh } from '@element-plus/icons-vue'
import { oemCatalogApi } from '@/api'
import type { OemQualityConflict, OemQualityMissingOem } from '@/api/types'

const activeTab = ref('conflicts')
const loading = ref(false)
const error = ref('')
const filters = reactive({ batchId: 1 as number | undefined, classification: '', sourceKind: '' })
const conflictRows = ref<OemQualityConflict[]>([])
const missingRows = ref<OemQualityMissingOem[]>([])
const conflictTotal = ref(0)
const missingTotal = ref(0)
const conflictPage = ref(1)
const missingPage = ref(1)
const pageSize = 25

function detailOf(errorValue: unknown): string {
  if (typeof errorValue === 'object' && errorValue !== null && 'response' in errorValue) {
    const data = (errorValue as { response?: { data?: { detail?: unknown } } }).response?.data
    if (typeof data?.detail === 'string') return data.detail
  }
  return t('admin.oemqualityview.load_failed')
}

async function loadConflicts() {
  loading.value = true; error.value = ''
  try {
    const result = await oemCatalogApi.conflicts({ batchId: filters.batchId, classification: filters.classification || undefined, page: conflictPage.value, pageSize })
    conflictRows.value = result.items; conflictTotal.value = result.total
  } catch (e) { error.value = detailOf(e); ElMessage.error(error.value) } finally { loading.value = false }
}

async function loadMissing() {
  loading.value = true; error.value = ''
  try {
    const result = await oemCatalogApi.missingOem({ batchId: filters.batchId, sourceKind: filters.sourceKind || undefined, page: missingPage.value, pageSize })
    missingRows.value = result.items; missingTotal.value = result.total
  } catch (e) { error.value = detailOf(e); ElMessage.error(error.value) } finally { loading.value = false }
}

function loadActive() {
  if (activeTab.value === 'conflicts') loadConflicts()
  else loadMissing()
}
function resetAndLoad() { conflictPage.value = 1; missingPage.value = 1; loadActive() }
function payloadPreview(payload: Record<string, unknown> | null) {
  if (!payload) return '-'
  const values = Object.entries(payload).filter(([, value]) => value !== null && value !== '')
  return values.slice(0, 3).map(([key, value]) => `${key}: ${String(value)}`).join(' | ') || '-'
}

onMounted(loadConflicts)
</script>

<template>
  <main class="p-4 max-w-7xl mx-auto" data-testid="oem-quality-page">
    <div class="flex items-start justify-between gap-3 mb-4">
      <div><h1 class="text-lg font-medium">{{ t('admin.oemqualityview.title') }}</h1><p class="text-sm text-[var(--color-text-muted)]">{{ t('admin.oemqualityview.subtitle') }}</p></div>
      <el-button :loading="loading" circle aria-:label="t('common.refresh')" @click="loadActive"><el-icon><Refresh /></el-icon></el-button>
    </div>
    <section class="hairline p-3 mb-3 flex flex-wrap gap-2 items-center">
      <el-input-number v-model="filters.batchId" :min="1" controls-position="right" :placeholder="t('admin.oemqualityview.batch')" @change="resetAndLoad" />
      <template v-if="activeTab === 'conflicts'"><el-select v-model="filters.classification" clearable :placeholder="t('admin.oemqualityview.conflict_type')" @change="resetAndLoad"><el-option :label="t('admin.oemqualityview.only_format_diff')" value="format_only" /><el-option :label="t('admin.oemqualityview.real_conflict')" value="value_conflict" /></el-select></template>
      <template v-else><el-select v-model="filters.sourceKind" clearable :placeholder="t('admin.oemqualityview.filter_source')" @change="resetAndLoad"><el-option :label="t('admin.oemqualityview.tab_app')" value="applications" /><el-option :label="t('admin.oemqualityview.tab_xref')" value="oem-numbers" /><el-option :label="t('admin.oemqualityview.tab_spec')" value="specs" /></el-select></template>
      <el-button @click="resetAndLoad">{{ t('admin.oemqualityview.apply') }}</el-button>
    </section>
    <el-alert v-if="error" type="error" :closable="false" show-icon class="mb-3">{{ error }}</el-alert>
    <el-tabs v-model="activeTab" @tab-change="loadActive">
      <el-tab-pane :label="t('admin.oemqualityview.col_spec_conflict')" name="conflicts"><div class="text-xs text-[var(--color-text-muted)] mb-2">{{ t('admin.oemqualityview.conflict_total', { total: conflictTotal }) }}</div><el-table v-loading="loading" :data="conflictRows" row-key="id" size="small"><el-table-column prop="oemNo1" label="OEM NO 1" width="150" /><el-table-column prop="fieldName" :label="t('admin.oemqualityview.col_field')" width="150" /><el-table-column :label="t('admin.oemqualityview.col_category')" width="120"><template #default="{ row }"><el-tag :type="row.classification === 'format_only' ? 'info' : 'warning'">{{ row.classification === 'format_only' ? t('admin.oemqualityview.only_format_diff') : t('admin.oemqualityview.real_conflict') }}</el-tag></template></el-table-column><el-table-column :label="t('admin.oemqualityview.col_candidates')" min-width="260"><template #default="{ row }">{{ row.candidateValues.join(' / ') }}</template></el-table-column><el-table-column prop="sourceRowCount" :label="t('admin.oemqualityview.col_source_row')" width="90" align="right" /></el-table><div class="flex justify-end mt-3"><el-pagination v-model:current-page="conflictPage" :page-size="pageSize" :total="conflictTotal" layout="total, prev, pager, next" @current-change="loadConflicts" /></div></el-tab-pane>
      <el-tab-pane :label="t('admin.oemqualityview.col_missing_oem')" name="missing"><div class="text-xs text-[var(--color-text-muted)] mb-2">{{ t('admin.oemqualityview.missing_total', { total: missingTotal }) }}</div><el-table v-loading="loading" :data="missingRows" row-key="id" size="small"><el-table-column prop="sourceKind" :label="t('admin.oemqualityview.col_source')" width="130" /><el-table-column prop="sourceRowNo" :label="t('admin.oemqualityview.col_source_row')" width="90" /><el-table-column prop="issueMessage" :label="t('admin.oemqualityview.col_issue')" min-width="250" /><el-table-column :label="t('admin.oemqualityview.col_raw')" min-width="360"><template #default="{ row }"><span class="text-xs">{{ payloadPreview(row.rawPayload) }}</span></template></el-table-column><el-table-column prop="createdAt" :label="t('admin.oemqualityview.col_time')" width="180" /></el-table><div class="flex justify-end mt-3"><el-pagination v-model:current-page="missingPage" :page-size="pageSize" :total="missingTotal" layout="total, prev, pager, next" @current-change="loadMissing" /></div></el-tab-pane>
    </el-tabs>
  </main>
</template>
