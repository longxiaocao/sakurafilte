<script setup lang="ts">
// Day 10+ P2.2: Type 字典管理页 (固定分类: air/oil/fuel/hydraulic/cabin/others)
//   - 默认按 sortOrder 排 (P2.3 联动: 拖动后前台产品页按 sortOrder 展示)
//   - 6 个固定值不允许硬删 (兜底 others)
// P1-1 DictManagerLayout 提取: 用 useDictManager + DictManagerLayout 替代手写 state + CRUD + 拖拽 + 模板
//   行数: 222 → ~55 (减少 75%)
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { ElMessage } from 'element-plus'
import { useDictManager } from '@/composables/useDictManager'
import DictManagerLayout from '@/components/DictManagerLayout.vue'
import {
  dictApi,
  type TypeItem,
  type TypeReorderItem,
  type UnclassifiedProductRow,
  type UnclassifiedSummaryRow,
} from '@/api'

const { t } = useI18n()

// 🔧 fix(切库 2026-10-01): 补 hydraulic — catalog 派生分类含 hydraulic (生产库 5,693 条),
//   缺失会导致后台误删/误改该分类
const FIXED_TYPES = ['hydraulic', 'air', 'fuel', 'oil', 'cabin', 'separator', 'breather', 'process', 'accessory', 'others']

const mgr = useDictManager<TypeItem, TypeReorderItem>({
  api: dictApi.types,
  emptyForm: () => ({ type: '', sortOrder: 0 }),
  rowToForm: (row) => ({ id: row.id, type: row.type, sortOrder: row.sortOrder }),
  validate: (form) => {
    const v = (form.type as string).trim()
    if (!v) return { ok: false, errMsg: t('admin.typesview.warning.type_cannot_be_empty') }
    if (v.length > 50) return { ok: false, errMsg: t('admin.typesview.warning.type_length') }
    return { ok: true }
  },
  formToCreatePayload: (form) => [(form.type as string).trim(), form.sortOrder],
  formToUpdatePayload: (form) => ({ type: (form.type as string).trim(), sortOrder: form.sortOrder }),
  // V24-F102 P0-1 修复后的硬编码模式 + 固定 5 值警告
  softDeleteMessage: (row) =>
    FIXED_TYPES.includes(row.type)
      ? `确定删除固定 Type "${row.type}" 吗? 建议保留 (作为 P2.3 兜底), 但仍支持软删恢复.`
      : `确定删除 "${row.type}" 吗? (软删除)`,
  // AdminTypesView 用专属 i18n key (与 common.action.sort_order_saved 略不同)
  reorderSuccessKey: 'admin.typesview.success.sort_order_saved_frontend',
})

// 列定义 (1 字段: type)
const columns = [
  { label: 'Type', width: '1fr', render: (row: TypeItem) => row.type },
]

// ===== 分类依据可观测 (迁移 059/060) =====
// WHY: 产品族由"名称表→正则→OEM 前缀家族共识"三级派生。名称无品类信息、前缀也无
//   家族共识的产品会静默落 others。若不在后台暴露, 每次都要有人扫全表才能发现;
//   这里给出分布 + 待裁决清单, 让"未归类"成为一个可见、可处理的状态。
// 060 补的是"为什么没归类": 38 条的一致特征是**类型证据为零**(名称只有 Filter /
//   Complete Filter, 无规格, 无机型适配), 不是"源表混进了竞品号"—— 所以这里给出
//   原因 + 源表行号 + 导出清单, 让人能按行去补, 而不是靠猜品类硬塞。
const summaryLoading = ref(false)
const summary = ref<{ total: number; unclassified: number } | null>(null)
const bySource = ref<Record<string, number>>({})
const unclassified = ref<UnclassifiedProductRow[]>([])
const reasons = ref<UnclassifiedSummaryRow[]>([])
const collapse = ref<string[]>([])

// 标签走 i18n: computed 保证语言切换后即时更新
const SOURCE_LABEL = computed<Record<string, string>>(() => ({
  name_table: t('admin.typesview.string.source_name_table'),
  regex: t('admin.typesview.string.source_regex'),
  prefix: t('admin.typesview.string.source_prefix'),
  unclassified: t('admin.typesview.string.source_unclassified'),
  unknown: t('admin.typesview.string.source_unknown'),
}))

// 缺失原因 → 说明 (与后端 catalog.unclassified_reason_of 的取值一一对应)
const REASON_LABEL = computed<Record<string, string>>(() => ({
  name_missing: t('admin.typesview.string.reason_name_missing'),
  name_generic: t('admin.typesview.string.reason_name_generic'),
}))
const REASON_HINT = computed<Record<string, string>>(() => ({
  name_missing: t('admin.typesview.string.hint_name_missing'),
  name_generic: t('admin.typesview.string.hint_name_generic'),
}))

async function loadFamilyObservability() {
  summaryLoading.value = true
  try {
    const [sum, unc] = await Promise.all([
      dictApi.types.familySummary(),
      dictApi.types.unclassified(200),
    ])
    summary.value = { total: sum.total, unclassified: sum.unclassified }
    const agg: Record<string, number> = {}
    for (const row of sum.items) agg[row.source] = (agg[row.source] ?? 0) + row.products
    bySource.value = agg
    unclassified.value = unc.items
    reasons.value = unc.reasons ?? []
  } catch {
    // 只读观测面板, 失败不阻塞字典管理
    summary.value = null
  } finally {
    summaryLoading.value = false
  }
}

async function onExportUnclassified() {
  try {
    const blob = await dictApi.types.unclassifiedExport()
    const a = document.createElement('a')
    a.href = URL.createObjectURL(blob)
    a.download = `unclassified-products-${new Date().toISOString().slice(0, 10)}.csv`
    a.click()
    URL.revokeObjectURL(a.href)
  } catch {
    ElMessage.error(t('admin.typesview.string.export_failed'))
  }
}

// 补录后重跑派生 (迁移 061): 派生函数此前只在迁移里跑过, 补录完没有收敛路径
const refreshing = ref(false)
async function onRefreshFamilies() {
  refreshing.value = true
  try {
    const res = await dictApi.types.refreshFamilies()
    await loadFamilyObservability()
    ElMessage.success(t('admin.typesview.string.families_refreshed', { count: res.changed }))
  } catch {
    ElMessage.error(t('admin.typesview.string.families_refresh_failed'))
  } finally {
    refreshing.value = false
  }
}

onMounted(loadFamilyObservability)
</script>

<template>
  <div>
    <!-- 分类依据可观测: 让"未归类"可见可处理, 而不是靠人扫全表 -->
    <el-collapse v-model="collapse" class="mb-3">
      <el-collapse-item name="family" data-testid="family-observability">
        <template #title>
          <span class="text-sm font-medium">{{ t('admin.typesview.string.basis_title') }}</span>
          <span v-if="summary" class="ml-3 text-xs text-gray-500" data-testid="family-summary-line">
            {{ t('admin.typesview.string.basis_summary', {
              total: summary.total.toLocaleString(),
              nameTable: (bySource.name_table ?? 0).toLocaleString(),
              regex: bySource.regex ?? 0,
              prefix: bySource.prefix ?? 0,
              unclassified: summary.unclassified
            }) }}
          </span>
          <span v-else class="ml-3 text-xs text-gray-400">{{ summaryLoading ? t('admin.typesview.string.counting') : t('admin.typesview.string.no_summary') }}</span>
        </template>

        <div class="flex flex-wrap gap-x-4 gap-y-1 mb-2 text-xs" data-testid="family-source-breakdown">
          <span v-for="(cnt, src) in bySource" :key="src" class="text-gray-600 dark:text-[var(--color-text-secondary)]">
            <span class="font-medium">{{ SOURCE_LABEL[src] ?? src }}</span>
            <span class="ml-1 tabular-nums">{{ cnt.toLocaleString() }}</span>
          </span>
        </div>

        <!-- 缺口原因分布 (迁移 060): 直接回答"要补什么、补多少" -->
        <div
          v-if="reasons.length"
          class="flex flex-wrap items-center gap-x-4 gap-y-1 mb-2 text-xs"
          data-testid="unclassified-reason-summary"
        >
          <span class="text-gray-500">{{ t('admin.typesview.string.unclassified_reason_label') }}</span>
          <span v-for="r in reasons" :key="r.reason" class="text-gray-600 dark:text-[var(--color-text-secondary)]">
            <span class="font-medium">{{ REASON_LABEL[r.reason] ?? r.reason }}</span>
            <span class="ml-1 tabular-nums">{{ r.products }}</span>
            <span class="ml-1 text-gray-400">({{ REASON_HINT[r.reason] ?? t('admin.typesview.string.need_manual') }})</span>
          </span>
        </div>

        <div class="text-xs text-gray-500 mb-2 leading-relaxed">
          {{ t('admin.typesview.string.basis_paragraph1') }}
          <br />
          {{ t('admin.typesview.string.basis_paragraph2a') }}<strong>{{ t('admin.typesview.string.basis_paragraph2b') }}</strong>{{ t('admin.typesview.string.basis_paragraph2c') }}
          {{ t('admin.typesview.string.basis_paragraph3') }}
        </div>

        <div class="mb-2 flex items-center gap-2">
          <el-button
            size="small"
            type="primary"
            plain
            :disabled="!unclassified.length"
            data-testid="unclassified-export"
            @click="onExportUnclassified"
          >
            {{ t('admin.typesview.string.export_csv') }}
          </el-button>
          <el-button
            size="small"
            :loading="refreshing"
            data-testid="refresh-families"
            @click="onRefreshFamilies"
          >
            {{ t('admin.typesview.string.refresh_families') }}
          </el-button>
          <span class="text-xs text-gray-400">
            {{ t('admin.typesview.string.refresh_families_hint') }}
          </span>
        </div>

        <el-table :data="unclassified" size="small" border max-height="300" data-testid="unclassified-table">
          <el-table-column prop="oemNo" :label="t('admin.typesview.string.col_oem')" width="170" />
          <el-table-column :label="t('admin.typesview.string.col_product_name')" min-width="130">
            <template #default="{ row }">
              <span :class="{ 'text-gray-400': !row.productName }">{{ row.productName || t('admin.typesview.string.no_name') }}</span>
            </template>
          </el-table-column>
          <el-table-column :label="t('admin.typesview.string.col_reason')" width="140" data-testid="unclassified-reason">
            <template #default="{ row }">
              <el-tag
                v-if="row.unclassifiedReason"
                size="small"
                :type="row.unclassifiedReason === 'name_missing' ? 'danger' : 'warning'"
                effect="plain"
              >
                {{ REASON_LABEL[row.unclassifiedReason] ?? row.unclassifiedReason }}
              </el-tag>
              <span v-else class="text-gray-400">-</span>
            </template>
          </el-table-column>
          <el-table-column :label="t('admin.typesview.string.col_source_row')" width="100" align="right">
            <template #default="{ row }">
              <span class="tabular-nums text-gray-600 dark:text-[var(--color-text-secondary)]">
                {{ row.sourceRow ?? '-' }}
              </span>
            </template>
          </el-table-column>
          <el-table-column prop="brands" :label="t('admin.typesview.string.col_brands')" min-width="150" show-overflow-tooltip />
          <el-table-column prop="brandCount" :label="t('admin.typesview.string.col_brand_count')" width="80" align="center" />
          <el-table-column prop="xrefRows" :label="t('admin.typesview.string.col_xref_rows')" width="90" align="center" />
          <el-table-column prop="appRows" :label="t('admin.typesview.string.col_app_rows')" width="90" align="center" />
          <el-table-column :label="t('admin.typesview.string.col_spec')" width="70" align="center">
            <template #default="{ row }">
              <span :class="row.specMissing ? 'text-gray-400' : 'text-green-600'">{{ row.specMissing ? t('admin.typesview.string.spec_missing') : t('admin.typesview.string.spec_present') }}</span>
            </template>
          </el-table-column>
        </el-table>
        <div class="text-xs text-gray-400 mt-1">
          {{ t('admin.typesview.string.footer_hint', { total: summary?.unclassified ?? 0 }) }}
        </div>
      </el-collapse-item>
    </el-collapse>

    <DictManagerLayout
    :mgr="mgr"
    :columns="columns"
    :title="t('dict.pageTitles.types.title')"
    :subtitle="t('dict.pageTitles.types.subtitle')"
    dialog-title-create-key="admin.typesview.title.add_type"
    dialog-title-edit-key="admin.typesview.title.edit_type"
    dialog-width="480px"
    dialog-label-width="100px"
    :empty-text="t('admin.typesview.string.add_type') + t('dict.empty_start')"
    :search-placeholder="t('admin.typesview.placeholder.search_type')"
    :create-button-text="t('admin.typesview.string.add_type')"
    :bulk-api="dictApi.types"
    bulk-template="value,sortOrder,deleted&#10;hydraulic,1,0&#10;air,2,0&#10;fuel,3,0&#10;oil,4,0&#10;cabin,5,0&#10;separator,6,0&#10;breather,7,0&#10;process,8,0&#10;accessory,9,0&#10;others,10,0"
  >
    <template #dialog-form="{ form }">
      <el-form-item label="Type" required>
        <el-input
          v-model="form.type"
          :placeholder="t('admin.typesview.placeholder.e_g_oil_fuel')"
          maxlength="50"
          show-word-limit
        />
      </el-form-item>
      <el-form-item :label="t('common.action.sort_order')">
        <el-input-number v-model="form.sortOrder" :min="0" :step="10" style="width: 100%" />
      </el-form-item>
    </template>
  </DictManagerLayout>
  </div>
</template>
