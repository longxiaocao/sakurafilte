<script setup lang="ts">
// 🔧 fix(审查): 产品对比面板组件 (从 PublicCompareView 抽取, 内嵌到高级搜索页)
//   V3(2026-08-26) 用户反馈:
//     - 6 个以内应一屏完整显示 (列宽自适应, 不需横向滚动)
//     - 删左右移按钮 (用户不需要)
//     - 加"只看不同项"开关 (diff-only): 只渲染有差异的字段行
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { buildProductUrl } from '@/utils/build-product-url'
import type { PublicProductDetail, PublicXrefInfo, MachineAppInfo } from '@/api/types'

const { t } = useI18n()

const props = defineProps<{ products: PublicProductDetail[] }>()
const emit = defineEmits<{
  (e: 'remove', idx: number): void
}>()

// V3(2026-08-26): 列宽根据产品数自适应 — 6 个以内一屏内
//   2 个 → 280px/列, 3 个 → 200px, 4 个 → 160px, 5 个 → 140px, 6 个 → 120px
const colWidth = computed(() => {
  const n = props.products.length || 1
  if (n <= 2) return 'minmax(220px, 1fr)'
  if (n === 3) return 'minmax(180px, 1fr)'
  if (n === 4) return 'minmax(150px, 1fr)'
  if (n === 5) return 'minmax(130px, 1fr)'
  return 'minmax(115px, 1fr)'  // 6
})
const gridStyle = computed(() => `120px repeat(${props.products.length}, ${colWidth.value})`)

// V3(2026-08-26): "只看不同项" — 过滤出至少一个值与其他产品不同的字段
const diffOnly = ref(false)
const visibleGroups = computed(() => {
  if (!diffOnly.value || props.products.length < 2) return fieldGroups.value
  // 对每个 group 内的字段: 收集各产品值, 若全等 (忽略 '—'/空) 则视为相同, 隐藏该字段
  return fieldGroups.value
    .map((g) => ({
      name: g.name,
      fields: g.fields.filter((f) => {
        const set = new Set(props.products.map((p) => normalize(valueOf(p, f))))
        return set.size > 1
      }),
    }))
    .filter((g) => g.fields.length > 0)
})
// 归一化: 空/破折号视为同值, 避免被误判为差异
function normalize(v: unknown): string {
  if (v === null || v === undefined || v === '' || v === '—') return ''
  return String(v).trim().toLowerCase()
}

const xrefSummary = (list: PublicXrefInfo[] | undefined) => {
  if (!list || list.length === 0) return ''
  const head = list.slice(0, 3).map((x) => `${x.oemBrand || ''} ${x.oemNo3 || ''}`.trim()).filter(Boolean)
  return head.length === 0 ? '' : head.join('; ') + (list.length > 3 ? ` (+${list.length - 3})` : '')
}

const machineSummary = (list: MachineAppInfo[] | undefined) => {
  if (!list || list.length === 0) return ''
  const head = list.slice(0, 2).map((m) => `${m.machineBrand || ''} ${m.machineModel || ''}`.trim()).filter(Boolean)
  return head.length === 0 ? '' : head.join('; ') + (list.length > 2 ? ` (+${list.length - 2})` : '')
}

// 公开对比主图: slot=1 优先, 其次第一张; 无图返回 undefined (前端占位)
function getPrimaryImage(p: PublicProductDetail): string | undefined {
  if (!p.images || p.images.length === 0) return undefined
  const primary = p.images.find((img) => img.slot === 1)
  const url = primary?.imageUrl || p.images[0]?.imageUrl
  return url || undefined
}

interface FieldDef {
  key: string
  label: string
  get: (p: PublicProductDetail) => string
}

interface FieldGroup {
  name: string
  fields: FieldDef[]
}

// 标签走 i18n: 必须用 computed 而非模块级常量, 否则语言切换后标签不更新
const fieldGroups = computed<FieldGroup[]>(() => [
  {
    name: t('pub.fields.basic'),
    fields: [
      { key: 'oemNoDisplay', label: t('pub.fields.oemNo'), get: (p) => p.oemNoDisplay ?? '' },
      { key: 'oem2', label: t('pub.fields.oem2'), get: (p) => p.oem2 ?? '' },
      { key: 'productName1', label: t('pub.fields.productName1'), get: (p) => p.productName1 ?? '' },
      { key: 'productName2', label: t('pub.fields.productName2'), get: (p) => p.productName2 ?? '' },
      { key: 'type', label: t('pub.fields.type'), get: (p) => p.type ?? '' }
    ]
  },
  {
    name: t('pub.fields.sizeMm'),
    fields: [
      { key: 'd1Mm', label: 'D1', get: (p) => (p.d1Mm !== undefined && p.d1Mm !== null ? String(p.d1Mm) : '') },
      { key: 'd2Mm', label: 'D2', get: (p) => (p.d2Mm !== undefined && p.d2Mm !== null ? String(p.d2Mm) : '') },
      { key: 'd3Mm', label: 'D3', get: (p) => (p.d3Mm !== undefined && p.d3Mm !== null ? String(p.d3Mm) : '') },
      { key: 'd4Mm', label: 'D4', get: (p) => (p.d4Mm !== undefined && p.d4Mm !== null ? String(p.d4Mm) : '') },
      { key: 'h1Mm', label: 'H1', get: (p) => (p.h1Mm !== undefined && p.h1Mm !== null ? String(p.h1Mm) : '') },
      { key: 'h2Mm', label: 'H2', get: (p) => (p.h2Mm !== undefined && p.h2Mm !== null ? String(p.h2Mm) : '') },
      { key: 'h3Mm', label: 'H3', get: (p) => (p.h3Mm !== undefined && p.h3Mm !== null ? String(p.h3Mm) : '') },
      { key: 'h4Mm', label: 'H4', get: (p) => (p.h4Mm !== undefined && p.h4Mm !== null ? String(p.h4Mm) : '') }
    ]
  },
  {
    name: t('pub.fields.performance'),
    fields: [
      { key: 'd7Thread', label: t('pub.fields.d7Thread'), get: (p) => p.d7Thread ?? '' },
      { key: 'd8Thread', label: t('pub.fields.d8Thread'), get: (p) => p.d8Thread ?? '' },
      { key: 'noCheckValves', label: t('pub.fields.noCheckValves'), get: (p) => (p.noCheckValves !== undefined && p.noCheckValves !== null ? String(p.noCheckValves) : '') },
      { key: 'noBypassValves', label: t('pub.fields.noBypassValves'), get: (p) => (p.noBypassValves !== undefined && p.noBypassValves !== null ? String(p.noBypassValves) : '') },
      { key: 'bypassValveLr', label: t('pub.fields.bypassLr'), get: (p) => (p.bypassValveLr !== undefined && p.bypassValveLr !== null ? String(p.bypassValveLr) : '') },
      { key: 'bypassValveHr', label: t('pub.fields.bypassHr'), get: (p) => (p.bypassValveHr !== undefined && p.bypassValveHr !== null ? String(p.bypassValveHr) : '') },
      { key: 'efficiency1', label: t('pub.fields.efficiency1'), get: (p) => p.efficiency1 ?? '' },
      { key: 'efficiency2', label: t('pub.fields.efficiency2'), get: (p) => p.efficiency2 ?? '' },
      { key: 'bypassPressure', label: t('pub.fields.bypassPressure'), get: (p) => (p.bypassPressure !== undefined && p.bypassPressure !== null ? String(p.bypassPressure) : '') },
      { key: 'collapsePressureBar', label: t('pub.fields.collapsePressureBar'), get: (p) => (p.collapsePressureBar !== undefined && p.collapsePressureBar !== null ? String(p.collapsePressureBar) : '') },
      { key: 'sealingMaterial', label: t('pub.fields.sealingMaterial'), get: (p) => p.sealingMaterial ?? '' },
      { key: 'tempRange', label: t('pub.fields.tempRange'), get: (p) => p.tempRange ?? '' }
    ]
  },
  {
    name: t('pub.fields.packaging'),
    fields: [
      { key: 'media', label: t('pub.fields.media'), get: (p) => p.media ?? '' },
      { key: 'mediaModel', label: t('pub.fields.mediaModel'), get: (p) => p.mediaModel ?? '' },
      { key: 'qtyPerCarton', label: t('pub.fields.qtyPerCarton'), get: (p) => (p.qtyPerCarton !== undefined && p.qtyPerCarton !== null ? String(p.qtyPerCarton) : '') },
      { key: 'weightKgs', label: t('pub.fields.weightKgs'), get: (p) => (p.weightKgs !== undefined && p.weightKgs !== null ? String(p.weightKgs) : '') },
      { key: 'cartonLengthMm', label: t('pub.fields.cartonLengthMm'), get: (p) => (p.cartonLengthMm !== undefined && p.cartonLengthMm !== null ? String(p.cartonLengthMm) : '') },
      { key: 'cartonWidthMm', label: t('pub.fields.cartonWidthMm'), get: (p) => (p.cartonWidthMm !== undefined && p.cartonWidthMm !== null ? String(p.cartonWidthMm) : '') },
      { key: 'cartonHeightMm', label: t('pub.fields.cartonHeightMm'), get: (p) => (p.cartonHeightMm !== undefined && p.cartonHeightMm !== null ? String(p.cartonHeightMm) : '') },
      { key: 'volumePerCartonM3', label: t('pub.fields.volumePerCartonM3'), get: (p) => (p.volumePerCartonM3 !== undefined && p.volumePerCartonM3 !== null ? String(p.volumePerCartonM3) : '') }
    ]
  },
  {
    name: t('pub.fields.crossRef'),
    fields: [
      { key: 'crossReferences', label: t('pub.fields.xref'), get: (p) => xrefSummary(p.crossReferences) },
      { key: 'machineApplications', label: t('pub.fields.machineApps'), get: (p) => machineSummary(p.machineApplications) }
    ]
  }
])

function valueOf(p: PublicProductDetail, field: FieldDef): string {
  return field.get(p)
}

// 差异高亮: 该行所有产品值相同时不高亮, 有差异时高亮
function cellClass(values: string[]) {
  const distinct = new Set(values.map((v) => v || '—'))
  return distinct.size > 1 ? 'diff' : ''
}

</script>

<template>
  <!-- V3(2026-08-26) 用户反馈: 6 个以内应一屏完整显示, 可选"只看不同项". 重写交互:
       - 删左右移按钮 (用户不需要列序调换)
       - 加 "只看不同项" 开关 (diff-only): 只渲染有差异的字段行, 列保持全部
       - 列宽自适应产品数 (css): 2 个 → 280px/列, 3 个 → 200px, 4-6 个 → 120px, 一屏内
  -->
  <div class="p-3 border-b flex items-center justify-between gap-2 flex-wrap hairline">
    <label class="flex items-center gap-2 text-sm cursor-pointer">
      <el-switch v-model="diffOnly" />
      <span>{{ t('compare.panel.diffOnly') }}</span>
      <span class="text-xs text-[var(--color-text-muted)]">{{ t('compare.panel.diffOnly_hint') }}</span>
    </label>
    <span class="text-xs text-[var(--color-text-muted)]">{{ t('compare.panel.productCount', { n: products.length }) }}</span>
  </div>
  <div class="compare-grid-wrap hairline">
    <div
      class="compare-grid"
      :style="gridStyle"
    >
      <div class="compare-header-cell field-name-cell sticky-left">{{ t('pub.field') }}</div>
      <div v-for="(p, idx) in products" :key="p.id" class="compare-header-cell product-cell">
        <div class="flex items-start justify-between gap-1">
          <div class="flex-1 min-w-0">
            <div class="font-medium text-sm truncate" :title="p.oemNoDisplay">
              <a
                :href="buildProductUrl({
                  productName1: p.productName1,
                  productName2: p.productName2,
                  oemBrand: p.crossReferences?.[0]?.oemBrand,
                  oemNo3: p.crossReferences?.[0]?.oemNo3,
                  oemNoDisplay: p.oemNoDisplay
                })"
                class="hover:underline"
              >{{ p.oemNoDisplay }}</a>
            </div>
            <div class="text-xs text-muted truncate" :title="p.oem2 || ''">{{ p.oem2 || '—' }}</div>
            <!-- 公开对比主图缩略图 (60x60px); 无图时不渲染, 不占位 -->
            <!--   WHY 客户反馈: 对比只有文字难直观比较, 与后台 AdminCompareView 主图缩略图对齐 -->
            <!--   hover 大图预览 (el-popover trigger=hover): 鼠标移到缩略图上弹出放大图, 移开恢复
                 placement=right 跟随鼠标列; popper 默认 teleport 到 body, 不受外层横向滚动容器裁切 -->
            <el-popover
              v-if="getPrimaryImage(p)"
              trigger="hover"
              placement="right"
              :width="320"
              popper-class="compare-zoom-popper"
              :show-after="180"
              :aria-label="t('pub.zoomPreview', { oem: p.oemNoDisplay })"
            >
              <template #reference>
                <img
                  :src="getPrimaryImage(p)!"
                  :alt="p.oemNoDisplay"
                  class="compare-thumb"
                  loading="lazy"
                  @error="(e) => { const t = e.target as HTMLImageElement; if (t) t.style.display = 'none' }"
                />
              </template>
              <div class="compare-zoom">
                <img :src="getPrimaryImage(p)!" :alt="t('pub.zoomPreview', { oem: p.oemNoDisplay })" class="compare-zoom-img" />
              </div>
            </el-popover>
          </div>
          <!-- V3(2026-08-26): 移除按钮 (用户反馈之前看到 2 个红叉是模板多写 1 个) -->
          <el-button size="small" text class="no-print shrink-0" @click="emit('remove', idx)" :title="t('pub.removeColumn')" :aria-label="t('pub.removeColumn')" style="padding: 0 4px; height: 18px; color: #d00">×</el-button>
        </div>
      </div>

      <template v-for="group in visibleGroups" :key="group.name">
        <div class="group-name-cell hairline-t" :style="{ gridColumn: `1 / span ${products.length + 1}` }">
          {{ group.name }}
        </div>
        <template v-for="field in group.fields" :key="(group.name + '.' + field.key)">
          <div class="field-name-cell sticky-left">{{ field.label }}</div>
          <div
            v-for="p in products"
            :key="p.id + '.' + field.key"
            :class="['data-cell', cellClass(products.map((pp) => valueOf(pp, field)))]"
          >
            {{ valueOf(p, field) || '—' }}
          </div>
        </template>
      </template>
    </div>
  </div>
</template>

<style scoped>
/* 复用 AdminCompareView 样式 — Musk 极简风, 无阴影, 1px 边框, 颜色走 CSS 变量 (适配浅/深色) */
.compare-grid-wrap { overflow-x: auto; }
.compare-grid { display: grid; min-width: 100%; }
.compare-header-cell { padding: 8px; font-size: 12px; font-weight: 500; border-bottom: 1px solid var(--color-border); }
.field-name-cell { color: var(--color-text-muted); background: var(--color-bg-soft); position: sticky; left: 0; z-index: 1; }
.product-cell { background: var(--color-bg-elevated, var(--color-bg)); }
.group-name-cell { grid-column: 1 / -1; padding: 6px 8px; font-size: 12px; font-weight: 500; color: var(--color-text-muted); background: var(--color-bg-hover); }
.data-cell { padding: 6px 8px; font-size: 12px; border-bottom: 1px solid var(--color-border); word-break: break-word; }
.data-cell.diff { background: rgba(64, 158, 255, 0.08); color: var(--color-accent); font-weight: 500; }
.sticky-left { position: sticky; left: 0; }
.compare-thumb { width: 60px; height: 60px; object-fit: contain; border: 1px solid var(--color-border); border-radius: 4px; margin-top: 6px; }
/* hover 放大预览浮层 (teleport 到 body, 顶层): 轻边框无重度阴影, 极简栈疲劳 — 图片等比 contain 不裁切 */
.compare-zoom-popper.el-popover { padding: 8px; border: 1px solid var(--color-border); border-radius: 8px; box-shadow: none; }
.compare-zoom { width: 304px; height: 304px; display: flex; align-items: center; justify-content: center; }
.compare-zoom-img { max-width: 304px; max-height: 304px; object-fit: contain; border-radius: 4px; }
</style>
