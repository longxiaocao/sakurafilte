<script setup lang="ts">
// Day 10+ P2.2: Type 字典管理页 (固定分类: air/oil/fuel/hydraulic/cabin/others)
//   - 默认按 sortOrder 排 (P2.3 联动: 拖动后前台产品页按 sortOrder 展示)
//   - 6 个固定值不允许硬删 (兜底 others)
// P1-1 DictManagerLayout 提取: 用 useDictManager + DictManagerLayout 替代手写 state + CRUD + 拖拽 + 模板
//   行数: 222 → ~55 (减少 75%)
import { onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useDictManager } from '@/composables/useDictManager'
import DictManagerLayout from '@/components/DictManagerLayout.vue'
import { dictApi, type TypeItem, type TypeReorderItem, type UnclassifiedProductRow } from '@/api'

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

// ===== 分类依据可观测 (迁移 059) =====
// WHY: 产品族由"名称表→正则→OEM 前缀家族共识"三级派生。名称无品类信息、前缀也无
//   家族共识的产品会静默落 others。若不在后台暴露, 每次都要有人扫全表才能发现;
//   这里给出分布 + 待裁决清单, 让"未归类"成为一个可见、可处理的状态。
const summaryLoading = ref(false)
const summary = ref<{ total: number; unclassified: number } | null>(null)
const bySource = ref<Record<string, number>>({})
const unclassified = ref<UnclassifiedProductRow[]>([])
const collapse = ref<string[]>([])

const SOURCE_LABEL: Record<string, string> = {
  name_table: '名称表精确命中',
  regex: '正则兜底',
  prefix: 'OEM 前缀家族共识',
  unclassified: '待裁决',
  unknown: '未知',
}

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
  } catch {
    // 只读观测面板, 失败不阻塞字典管理
    summary.value = null
  } finally {
    summaryLoading.value = false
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
          <span class="text-sm font-medium">产品分类依据</span>
          <span v-if="summary" class="ml-3 text-xs text-gray-500" data-testid="family-summary-line">
            共 {{ summary.total.toLocaleString() }} 个产品 · 名称表 {{ (bySource.name_table ?? 0).toLocaleString() }}
            · 正则 {{ bySource.regex ?? 0 }} · 前缀推断 {{ bySource.prefix ?? 0 }}
            · 待裁决 {{ summary.unclassified }}
          </span>
          <span v-else class="ml-3 text-xs text-gray-400">{{ summaryLoading ? '统计中…' : '未取到分类统计' }}</span>
        </template>

        <div class="flex flex-wrap gap-x-4 gap-y-1 mb-2 text-xs" data-testid="family-source-breakdown">
          <span v-for="(cnt, src) in bySource" :key="src" class="text-gray-600 dark:text-[var(--color-text-secondary)]">
            <span class="font-medium">{{ SOURCE_LABEL[src] ?? src }}</span>
            <span class="ml-1 tabular-nums">{{ cnt.toLocaleString() }}</span>
          </span>
        </div>

        <div class="text-xs text-gray-500 mb-2 leading-relaxed">
          产品族按「名称表（717 条人工裁决）→ 正则兜底 → OEM 前缀家族共识（前缀 ≥90% 一致且样本 ≥30）」三级派生。
          下面这些产品名称不含任何品类信息、所属前缀也没有家族共识，因此保持「其他」，不做强行归类。
          多数为竞品自有编号被当成产品建档（无规格、无机型适配）。
        </div>

        <el-table :data="unclassified" size="small" border max-height="300" data-testid="unclassified-table">
          <el-table-column prop="oemNo" label="OEM 号" width="180" />
          <el-table-column label="产品名" min-width="140">
            <template #default="{ row }">
              <span :class="{ 'text-gray-400': !row.productName }">{{ row.productName || '(无名称)' }}</span>
            </template>
          </el-table-column>
          <el-table-column prop="brandCount" label="品牌数" width="80" align="center" />
          <el-table-column prop="xrefRows" label="交叉引用" width="90" align="center" />
          <el-table-column prop="appRows" label="机型适配" width="90" align="center" />
          <el-table-column label="规格" width="80" align="center">
            <template #default="{ row }">
              <span :class="row.specMissing ? 'text-gray-400' : 'text-green-600'">{{ row.specMissing ? '缺失' : '有' }}</span>
            </template>
          </el-table-column>
        </el-table>
        <div class="text-xs text-gray-400 mt-1">
          仅展示前 200 条（共 {{ summary?.unclassified ?? 0 }} 条）。来源视图 catalog.unclassified_products。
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
