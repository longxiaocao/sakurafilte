<script setup lang="ts">
// OemCatalogImportCard — 正式 OEM 目录导入 (staging -> clean -> catalog，ADR #68)
//   三份 Excel 分别上传 → 创建后台任务(暂存导入 → 清洗 → 发布目录) → 轮询任务快照展示报告。
//   WHY 不放在旧 ETL 触发表单里：旧链路 (EtlImportService) 直写 public 且以 MR.1 为主键，
//   与正式目录以 OEM NO 1 为锚点的模型冲突；本卡片只调用 /api/admin/oem-import/*，
//   不引用旧版 etlApi 的 upload/trigger。
import { computed, onBeforeUnmount, onMounted, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { ElMessage } from 'element-plus'
import { oemImportApi } from '@/api'
import type { OemImportJob, OemImportKind, OemImportUpload } from '@/api/types'

const { t } = useI18n()

const MAX_UPLOAD_BYTES = 100 * 1024 * 1024
const KINDS: OemImportKind[] = ['specs', 'oem-numbers', 'applications']
const TEMPLATE_FILE_NAMES: Record<OemImportKind, string> = {
  specs: 'sakurafilter-oem-specs-template.xlsx',
  'oem-numbers': 'sakurafilter-oem-numbers-template.xlsx',
  applications: 'sakurafilter-oem-applications-template.xlsx'
}
const KIND_LABEL_KEYS: Record<OemImportKind, string> = {
  specs: 'admin.etlview.oemImport.kindSpecs',
  'oem-numbers': 'admin.etlview.oemImport.kindOemNumbers',
  applications: 'admin.etlview.oemImport.kindApplications'
}

const uploads = reactive<Record<OemImportKind, OemImportUpload | null>>({
  specs: null,
  'oem-numbers': null,
  applications: null
})
const uploadingKind = ref<OemImportKind | null>(null)
const downloadingKind = ref<OemImportKind | null>(null)
const creating = ref(false)
const job = ref<OemImportJob | null>(null)
const localError = ref('')
const pollError = ref('')
let pollTimer: ReturnType<typeof setTimeout> | null = null
let unmounted = false

const isActive = computed(() => job.value?.status === 'queued' || job.value?.status === 'running')
const canStart = computed(
  () => KINDS.every((k) => uploads[k] !== null) && !isActive.value && !creating.value && uploadingKind.value === null
)
const steps = computed(() => [
  { key: 'stage', label: t('admin.etlview.oemImport.stepStage'), done: Boolean(job.value?.stage) },
  { key: 'clean', label: t('admin.etlview.oemImport.stepClean'), done: Boolean(job.value?.clean) },
  { key: 'publish', label: t('admin.etlview.oemImport.stepPublish'), done: Boolean(job.value?.publish) }
])

function stopPolling() {
  if (pollTimer) {
    clearTimeout(pollTimer)
    pollTimer = null
  }
}

async function downloadTemplate(kind: OemImportKind) {
  downloadingKind.value = kind
  try {
    const blob = await oemImportApi.template(kind)
    const url = URL.createObjectURL(blob)
    const a = document.createElement('a')
    a.href = url
    a.download = TEMPLATE_FILE_NAMES[kind]
    document.body.appendChild(a)
    a.click()
    a.remove()
    URL.revokeObjectURL(url)
  } catch (e: any) {
    localError.value = e?.response?.data?.detail || e?.message || t('admin.etlview.oemImport.templateFailed')
  } finally {
    downloadingKind.value = null
  }
}

async function onPickFile(kind: OemImportKind, raw?: File) {
  if (!raw) return
  if (!raw.name.toLowerCase().endsWith('.xlsx')) {
    ElMessage.error(t('admin.etlview.oemImport.onlyXlsx'))
    return
  }
  if (raw.size > MAX_UPLOAD_BYTES) {
    ElMessage.error(t('admin.etlview.oemImport.tooLarge'))
    return
  }
  uploadingKind.value = kind
  localError.value = ''
  try {
    const r = await oemImportApi.upload(kind, raw)
    uploads[kind] = r
  } catch (e: any) {
    localError.value = e?.response?.data?.error || e?.response?.data?.detail || e?.message || t('admin.etlview.oemImport.uploadFailed')
  } finally {
    uploadingKind.value = null
  }
}

async function pollJob(jobId: string) {
  if (unmounted) return
  try {
    const r = await oemImportApi.job(jobId)
    job.value = r
    pollError.value = ''
    if (r.status === 'queued' || r.status === 'running') {
      pollTimer = setTimeout(() => void pollJob(jobId), 1500)
      return
    }
    if (r.status === 'succeeded') {
      ElMessage.success(t('admin.etlview.oemImport.success'))
      uploads.specs = null
      uploads['oem-numbers'] = null
      uploads.applications = null
    }
  } catch (e: any) {
    if (unmounted) return
    pollError.value = e?.response?.data?.detail || e?.message || t('admin.etlview.oemImport.pollFailed')
    pollTimer = setTimeout(() => void pollJob(jobId), 3000)
  }
}

async function startImport() {
  if (!KINDS.every((k) => uploads[k])) {
    ElMessage.error(t('admin.etlview.oemImport.selectAllFirst'))
    return
  }
  creating.value = true
  localError.value = ''
  try {
    const created = await oemImportApi.createJob({
      specsUploadId: uploads.specs!.uploadId,
      oemNumbersUploadId: uploads['oem-numbers']!.uploadId,
      applicationsUploadId: uploads.applications!.uploadId
    })
    job.value = created
    stopPolling()
    pollTimer = setTimeout(() => void pollJob(created.jobId), 800)
  } catch (e: any) {
    if (e?.response?.status === 409) {
      localError.value = t('admin.etlview.oemImport.busyConflict')
    } else {
      localError.value = e?.response?.data?.detail || e?.response?.data?.error || e?.message || t('admin.etlview.oemImport.createFailed')
    }
  } finally {
    creating.value = false
  }
}

function statusTagType(status: OemImportJob['status']): 'info' | 'warning' | 'success' | 'danger' {
  if (status === 'succeeded') return 'success'
  if (status === 'failed') return 'danger'
  if (status === 'running') return 'warning'
  return 'info'
}

function statusLabel(status: OemImportJob['status']): string {
  if (status === 'succeeded') return t('admin.etlview.oemImport.statusSucceeded')
  if (status === 'failed') return t('admin.etlview.oemImport.statusFailed')
  if (status === 'running') return t('admin.etlview.oemImport.statusRunning')
  return t('admin.etlview.oemImport.statusQueued')
}

function sourceLabel(sourceKind: string): string {
  if (sourceKind === 'specs') return t('admin.etlview.oemImport.sourceSpecs')
  if (sourceKind === 'oem-numbers') return t('admin.etlview.oemImport.sourceOemNumbers')
  if (sourceKind === 'applications') return t('admin.etlview.oemImport.sourceApplications')
  return sourceKind
}

onMounted(async () => {
  try {
    const latest = await oemImportApi.latestJob()
    if (latest?.job) {
      job.value = latest.job
      if (latest.job.status === 'queued' || latest.job.status === 'running') {
        pollTimer = setTimeout(() => void pollJob(latest.job!.jobId), 800)
      }
    }
  } catch {
    // 最近任务仅用于刷新后恢复展示，失败不阻塞新导入
  }
})

onBeforeUnmount(() => {
  unmounted = true
  stopPolling()
})
</script>

<template>
  <el-card shadow="never" class="mb-3" data-testid="oem-import-card">
    <template #header>
      <div class="flex flex-wrap items-center gap-2">
        <span class="font-semibold">{{ t('admin.etlview.oemImport.title') }}</span>
        <el-tag size="small" type="success" effect="plain">{{ t('admin.etlview.oemImport.formalBadge') }}</el-tag>
      </div>
    </template>

    <p class="text-sm text-[var(--color-text-secondary)] mb-1">{{ t('admin.etlview.oemImport.subtitle') }}</p>
    <p class="text-xs text-[var(--color-text-muted)] mb-3">{{ t('admin.etlview.oemImport.legacyNote') }}</p>

    <div class="grid grid-cols-1 md:grid-cols-3 gap-3">
      <div
        v-for="kind in KINDS"
        :key="kind"
        class="rounded-lg border border-[var(--color-border)] p-3"
        :data-testid="`oem-import-kind-${kind}`"
      >
        <div class="flex items-center justify-between gap-2 mb-2">
          <span class="text-sm font-medium">{{ t(KIND_LABEL_KEYS[kind]) }}</span>
          <!-- WHY 不用 link 按钮：link 高度仅 18px，不满足 WCAG 2.5.8 触控目标 24px 下限（mobile-viewport 审计） -->
          <el-button
            type="primary"
            plain
            :loading="downloadingKind === kind"
            :data-testid="`oem-import-template-${kind}`"
            @click="downloadTemplate(kind)"
          >
            {{ t('admin.etlview.oemImport.downloadTemplate') }}
          </el-button>
        </div>
        <div class="text-xs text-[var(--color-text-muted)] mb-2">{{ t('admin.etlview.oemImport.uploadHint') }}</div>
        <el-upload
          accept=".xlsx"
          :auto-upload="false"
          :show-file-list="false"
          :on-change="(f: any) => onPickFile(kind, f.raw)"
        >
          <el-button size="small" :loading="uploadingKind === kind" :data-testid="`oem-import-upload-${kind}`">
            {{
              uploadingKind === kind
                ? t('admin.etlview.oemImport.uploading')
                : uploads[kind]
                  ? t('admin.etlview.oemImport.replaceFile')
                  : t('admin.etlview.oemImport.uploadFile')
            }}
          </el-button>
        </el-upload>
        <div
          v-if="uploads[kind]"
          class="mt-2 text-xs text-[var(--color-text-secondary)] break-all"
          :data-testid="`oem-import-file-${kind}`"
        >
          {{ t('admin.etlview.oemImport.uploaded', { name: uploads[kind]!.fileName }) }}
        </div>
      </div>
    </div>

    <div class="mt-3 flex flex-wrap items-center gap-3">
      <el-button
        type="primary"
        :disabled="!canStart"
        :loading="creating"
        data-testid="oem-import-start"
        @click="startImport"
      >
        {{ creating ? t('admin.etlview.oemImport.starting') : t('admin.etlview.oemImport.start') }}
      </el-button>
      <span v-if="isActive" class="text-xs text-[var(--color-text-muted)]">{{ t('admin.etlview.oemImport.running') }}</span>
      <span v-if="job" class="text-xs text-[var(--color-text-muted)]" data-testid="oem-import-job-status">
        {{ t('admin.etlview.oemImport.jobId') }}: {{ job.jobId.slice(0, 8) }} · {{ t('admin.etlview.oemImport.batchId') }}: {{ job.batchId ?? '-' }}
      </span>
    </div>

    <el-alert
      v-if="localError || pollError"
      class="mt-3"
      type="error"
      :closable="false"
      :title="localError || pollError"
      data-testid="oem-import-error"
    />

    <div v-if="job" class="mt-3 rounded-lg border border-[var(--color-border)] p-3" data-testid="oem-import-result">
      <div class="flex flex-wrap items-center gap-2 mb-2">
        <el-tag size="small" :type="statusTagType(job.status)" data-testid="oem-import-status">{{ statusLabel(job.status) }}</el-tag>
        <span
          v-for="step in steps"
          :key="step.key"
          class="text-xs px-2 py-0.5 rounded border"
          :class="
            step.done
              ? 'border-[var(--color-border)] text-[var(--color-text)]'
              : 'border-dashed border-[var(--color-border)] text-[var(--color-text-muted)]'
          "
        >
          {{ step.done ? '✓' : '○' }} {{ step.label }}
        </span>
      </div>

      <el-alert v-if="job.status === 'failed' && job.error" type="error" :closable="false" :title="t('admin.etlview.oemImport.failed', { msg: job.error })" />

      <div v-if="job.stage" class="mt-3">
        <div class="text-sm font-medium mb-1">{{ t('admin.etlview.oemImport.stageTitle') }}</div>
        <el-table :data="job.stage.sources" size="small" border>
          <el-table-column :label="t('admin.etlview.oemImport.colSource')">
            <template #default="{ row }">{{ sourceLabel(row.sourceKind) }}</template>
          </el-table-column>
          <el-table-column prop="sourceRows" :label="t('admin.etlview.oemImport.colSourceRows')" width="110" />
          <el-table-column prop="stagedRows" :label="t('admin.etlview.oemImport.colStagedRows')" width="100" />
          <el-table-column prop="duplicateRows" :label="t('admin.etlview.oemImport.colDuplicateRows')" width="100" />
          <el-table-column prop="blankOemRows" :label="t('admin.etlview.oemImport.colBlankOemRows')" width="110" />
          <el-table-column prop="issueRows" :label="t('admin.etlview.oemImport.colIssueRows')" width="100" />
        </el-table>
      </div>

      <div v-if="job.clean" class="mt-3 text-sm" data-testid="oem-import-clean">
        <span class="font-medium">{{ t('admin.etlview.oemImport.cleanTitle') }}：</span>
        <span>{{ t('admin.etlview.oemImport.cleanProducts') }} {{ job.clean.productSpecsRows }}</span>
        <span> · {{ t('admin.etlview.oemImport.cleanConflicts') }} {{ job.clean.productSpecConflictRows }}</span>
        <span> · {{ t('admin.etlview.oemImport.cleanOemNumbers') }} {{ job.clean.oemNumbersRows }}</span>
        <span> · {{ t('admin.etlview.oemImport.cleanApplications') }} {{ job.clean.applicationsRows }}</span>
      </div>

      <div v-if="job.publish" class="mt-2 text-sm" data-testid="oem-import-publish">
        <span class="font-medium">{{ t('admin.etlview.oemImport.publishTitle') }}：</span>
        <span>{{ t('admin.etlview.oemImport.publishProducts') }} {{ job.publish.oemProductRows }}</span>
        <span> · {{ t('admin.etlview.oemImport.publishXrefs') }} {{ job.publish.crossReferenceRows }}</span>
        <span> · {{ t('admin.etlview.oemImport.publishApps') }} {{ job.publish.machineApplicationRows }}</span>
      </div>
    </div>
  </el-card>
</template>
