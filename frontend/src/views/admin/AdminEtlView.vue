<script setup lang="ts">
// AdminEtlView — 数据导入与索引运维页（ADR #71：legacy JSONL ETL 入口退役后收口）
//
// 保留内容:
//   1. 正式 OEM 目录导入卡片 (OemCatalogImportCard → /api/admin/oem-import/*，staging -> clean -> catalog)
//   2. Meilisearch 索引全量重建卡片（/api/admin/etl/reindex-all + /reindex/status 轮询）
//   3. 告警状态卡片（EtlAlertStatus → /api/admin/alerts/*）
//
// 已下线（返回 404）:
//   旧版模板下载 / 上传 / 触发 / 取消 / 暂停 / 恢复 / 进度 SSE / 历史审计 / reason_code 饼图
import { ref, computed, onMounted, onBeforeUnmount } from 'vue'
import { useI18n } from 'vue-i18n'
import { ElMessage, ElMessageBox } from 'element-plus'
import { etlApi } from '@/api'
import type { ReindexStatus } from '@/api/types'
import EtlAlertStatus from '@/components/EtlAlertStatus.vue'
import OemCatalogImportCard from '@/components/OemCatalogImportCard.vue'

const { t } = useI18n()

// ===== Meilisearch 全量重建 =====
const reindexing = ref(false)
const statusLoading = ref(false)
const statusError = ref<string | null>(null)
const status = ref<ReindexStatus | null>(null)
const lastActionMessage = ref<string | null>(null)
let pollTimer: number | null = null

const isRunning = computed(() => reindexing.value || !!status.value?.inProgress)
const canTrigger = computed(() => !isRunning.value)

function statusLabel(s?: string): string {
  switch (s) {
    case 'running':
      return t('admin.etlview.reindex_status_running')
    case 'completed':
      return t('admin.etlview.reindex_status_completed')
    case 'failed':
      return t('admin.etlview.reindex_status_failed')
    case 'cancelled':
      return t('admin.etlview.reindex_status_cancelled')
    default:
      return t('admin.etlview.reindex_status_idle')
  }
}

function statusTagType(s?: string): 'primary' | 'success' | 'danger' | 'warning' | 'info' {
  if (s === 'running') return 'primary'
  if (s === 'completed') return 'success'
  if (s === 'failed') return 'danger'
  if (s === 'cancelled') return 'warning'
  return 'info'
}

function fmt(n?: number | null): string {
  if (n === undefined || n === null) return '-'
  return n.toLocaleString()
}

function fmtElapsed(sec?: number | null): string {
  if (sec === undefined || sec === null) return '-'
  return `${sec.toFixed(1)}s`
}

async function fetchStatus(showError = false): Promise<void> {
  statusLoading.value = true
  try {
    const r = await etlApi.reindexStatus()
    status.value = r
    statusError.value = null
    if (r.inProgress) {
      schedulePoll()
    } else {
      stopPoll()
    }
  } catch (e: any) {
    if (showError) {
      statusError.value = e?.response?.data?.detail || e?.message || t('admin.etlview.unknown_error')
    }
  } finally {
    statusLoading.value = false
  }
}

function schedulePoll(): void {
  if (pollTimer !== null) return
  pollTimer = window.setInterval(() => {
    fetchStatus(false)
  }, 2000)
}

function stopPoll(): void {
  if (pollTimer !== null) {
    clearInterval(pollTimer)
    pollTimer = null
  }
}

async function doReindexAll(): Promise<void> {
  try {
    await ElMessageBox.confirm(
      t('admin.etlview.reindex_confirm_body'),
      t('admin.etlview.danger_confirm_title'),
      { type: 'warning', confirmButtonText: t('admin.etlview.reindex_confirm'), cancelButtonText: t('common.cancel') }
    )
  } catch {
    return
  }
  reindexing.value = true
  lastActionMessage.value = null
  try {
    const r = await etlApi.reindexAll()
    lastActionMessage.value = r.message || t('admin.etlview.reindex_triggered')
    ElMessage.success(t('admin.etlview.reindex_triggered'))
    // 立即拉一次状态并开始轮询直到任务结束
    await fetchStatus(true)
    schedulePoll()
  } catch (err: any) {
    const code = err?.response?.status
    if (code === 409) {
      ElMessage.warning(t('admin.etlview.reindex_busy'))
      await fetchStatus(false)
      schedulePoll()
    } else {
      const msg = err?.response?.data?.error || err?.response?.data?.detail || err?.message || t('admin.etlview.unknown_error')
      statusError.value = msg
      ElMessage.error(t('admin.etlview.reindex_failed_detail', { error: msg }))
    }
  } finally {
    reindexing.value = false
  }
}

onMounted(() => {
  fetchStatus(false)
})

onBeforeUnmount(() => {
  stopPoll()
})
</script>

<template>
  <div class="p-3 max-w-screen-2xl mx-auto" data-testid="admin-etl-view">
    <h1 class="text-lg font-medium mb-3">{{ t('admin.etlview.page_title') }}</h1>

    <!-- 1. 正式 OEM 目录导入 (staging -> clean -> catalog, ADR #68) -->
    <OemCatalogImportCard class="mb-3" />

    <!-- 2. 旧版 JSONL ETL 下线说明 (ADR #71) -->
    <el-alert type="info" :closable="false" class="mb-3" data-testid="etl-legacy-retired-notice">
      <template #title>
        <span class="font-medium">{{ t('admin.etlview.stage_retired_title') }}</span>
      </template>
      <div class="text-sm text-[var(--color-text-secondary)]">
        {{ t('admin.etlview.stage_retired_desc') }}
      </div>
    </el-alert>

    <!-- 3. Meilisearch 索引全量重建 -->
    <el-card shadow="never" class="mb-3">
      <template #header>
        <div class="flex items-center gap-2">
          <span class="font-semibold">{{ t('admin.etlview.reindex_section_title') }}</span>
          <el-tag size="small" type="danger">DANGER</el-tag>
          <el-tag size="small" :type="statusTagType(status?.status)" data-testid="etl-reindex-status-tag">
            {{ statusLabel(status?.status) }}
          </el-tag>
          <div class="flex-1" />
          <el-button size="small" :loading="statusLoading" @click="fetchStatus(true)">
            {{ t('common.action.refresh') }}
          </el-button>
        </div>
      </template>

      <el-alert
        type="warning"
        :closable="false"
        class="mb-3"
        :title="t('admin.etlview.string.full_rebuild_alert_title')"
        :description="t('admin.etlview.string.full_rebuild_alert_desc')"
      />

      <div class="flex items-center gap-3 mb-3">
        <el-button
          data-testid="etl-reindex-btn"
          type="danger"
          :loading="reindexing || isRunning"
          :disabled="!canTrigger"
          @click="doReindexAll"
        >
          {{ t('admin.etlview.reindex_confirm') }}
        </el-button>
        <span v-if="isRunning" class="text-xs text-[var(--color-text-muted)]">
          {{ t('admin.etlview.reindex_progress', { indexed: fmt(status?.indexed), total: fmt(status?.rowsTotal) }) }}
        </span>
      </div>

      <el-alert
        v-if="statusError"
        class="mb-3"
        :title="statusError"
        type="error"
        :closable="false"
      />

      <el-alert
        v-if="status?.status === 'failed' && status?.lastError"
        class="mb-3"
        :title="status.lastError"
        type="error"
        :closable="false"
      />

      <el-alert
        v-if="lastActionMessage && !isRunning"
        class="mb-3"
        :title="lastActionMessage"
        type="success"
        :closable="false"
        data-testid="etl-reindex-triggered-msg"
      />

      <el-descriptions v-if="status && status.status !== 'idle'" :column="4" size="small" border>
        <el-descriptions-item label="status">{{ statusLabel(status.status) }}</el-descriptions-item>
        <el-descriptions-item label="indexed">{{ fmt(status.indexed) }}</el-descriptions-item>
        <el-descriptions-item label="rowsTotal">{{ fmt(status.rowsTotal) }}</el-descriptions-item>
        <el-descriptions-item label="elapsed">{{ fmtElapsed(status.elapsedSec) }}</el-descriptions-item>
      </el-descriptions>
    </el-card>

    <!-- 4. 告警状态 (alerts 子系统，与 legacy ETL 无关) -->
    <el-card shadow="never" class="mb-3">
      <template #header>
        <div class="flex items-center gap-2">
          <span class="font-semibold">{{ t('admin.etlview.section.alert_status') }}</span>
        </div>
      </template>
      <EtlAlertStatus />
    </el-card>
  </div>
</template>
