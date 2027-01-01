<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import { computed } from 'vue'

const { t } = useI18n()
// V2 Task 4.5.2: 产品详情页"加入对比"子组件 (Vue client mount)
//
// ADR #100 (两套路径收敛): 原实现跳转 /compare?ids=<legacy 数字 id> —
//   ① /compare 路由已不存在 (点击即 404); ② legacy 数字 id 属于旧 products 表,
//   与全站 catalog (OEM NO 1) 对比集合是两套路径。现改为:
//   - addCatalog(oemNoDisplay): 写入全局 catalog 对比集合 (sessionStorage 持久化,
//     SPA /public/search 摘要条与全局浮动栏自动恢复显示);
//   - 「查看对比」跳 /public/search (对比抽屉唯一完整入口)。
//   - props.oemNo3 实际传值为 product.oemNoDisplay; catalog 对比端点按
//     normalize_oem_no1(oem_key) 匹配, 与 SSR 详情 enrich 同一匹配语义 (生产 48734/48735 全匹配)。
import { useCompareStore, MAX_COMPARE } from '@/composables/useCompareStore'

interface CompareProps {
  oemNo3: string
  productId: number | null
}

const props = defineProps<CompareProps>()

const store = useCompareStore()

const key = computed(() => props.oemNo3.replace(/[^a-z\d]/gi, '').toUpperCase())
const inCompare = computed(() =>
  key.value.length > 0 && store.catalogState.oemNo1.some((v) => v.replace(/[^a-z\d]/gi, '').toUpperCase() === key.value))
const compareCount = computed(() => store.catalogState.oemNo1.length)

function addToCompare(): void {
  if (key.value.length === 0) return
  store.addCatalog(props.oemNo3)
}

function viewCompare(): void {
  // catalog 对比集合已持久化 (sessionStorage), /public/search 摘要条/浮动栏自动恢复
  window.location.href = '/public/search'
}
</script>

<template>
  <div class="compare-app">
    <button
      type="button"
      class="compare-btn primary"
      :disabled="key.length === 0"
      @click="addToCompare"
    >
      {{ inCompare ? t('pub.added') : t('pub.addCompare') }}
    </button>
    <button
      v-if="compareCount > 0"
      type="button"
      class="compare-btn ghost"
      @click="viewCompare"
    >
      {{ t('pub.recentCompare', { count: compareCount }) }} ({{ compareCount }}/{{ MAX_COMPARE }})
    </button>
  </div>
</template>

<style scoped>
.compare-app {
  display: flex;
  gap: 8px;
  flex-wrap: wrap;
}
.compare-btn {
  padding: 8px 16px;
  font-size: 14px;
  border: 1px solid var(--color-text);
  cursor: pointer;
  border-radius: 4px;
  transition: background 0.15s, color 0.15s;
}
.compare-btn.primary {
  background: var(--color-text);
  color: var(--color-bg);
}
.compare-btn.primary:hover:not(:disabled) {
  opacity: 0.85;
}
.compare-btn.primary:disabled {
  background: var(--color-border);
  border-color: var(--color-border);
  cursor: not-allowed;
}
.compare-btn.ghost {
  background: transparent;
  color: var(--color-text);
}
.compare-btn.ghost:hover {
  background: var(--color-bg-soft);
}
</style>
