<script setup lang="ts">
import { useI18n } from 'vue-i18n'
const { t } = useI18n()
// Day 9: 产品详情页 (后台/前台共用)
// 重构 (2026-07): 工业极简融合风 — 大字号对比 + 大留白 + 1px hairline
//   设计语言: Linear/Vercel/Stripe 工业极简 + Musk 极简主义
//   - 顶部细条: 返回 + OEM + 状态徽章
//   - Hero 区: 左图(5/12) + 右关键信息(7/12), 大字号产品名 + 4 关键规格卡片 + 统计行
//   - 详细规格: 4 卡片网格 2x2 (基础/尺寸/性能/包装)
//   - 全宽表格: 替代 OEM + 适配车型
//   - 图片画廊: 全宽 grid-cols-6, el-image 支持灯箱
//   - 保留: SEO/OG meta, imageKey 命名 (R5), numOrDash
import { ref, onMounted, computed, watch, onUnmounted } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { productApi } from '@/api'
import type { PublicProductDetail } from '@/api/types'
import SkeletonCard from '@/components/SkeletonCard.vue'
import { useCompareStore } from '@/composables/useCompareStore'  // V3(2026-08-25): 全局对比状态
const store = useCompareStore()
import { buildProductUrl } from '@/utils/build-product-url'
import { buildHeroSubtitle } from '@/utils/product-hero-subtitle'
// 2026-12-14: 命中依据 —— 客户搜什么，详情页就要交代“你为什么看到这条”
import {
  hasQueryContext,
  matchCrossReference,
  matchMachineApplication,
  normalizeQueryContext,
  type SearchMatch
} from '@/utils/search-match'

const route = useRoute()
const router = useRouter()

// SEO 路由使用 oem3；保留旧 oem 参数兼容历史入口。
const slug = computed(() => String(route.params.oem3 ?? route.params.oem ?? ''))
const data = ref<PublicProductDetail | null>(null)
const loading = ref(false)
const err = ref('')
const machinePage = ref(1)
const machinePageLoading = ref(false)
const machinePageError = ref('')
const machinePageSize = 50
let machinePageRequestId = 0

async function load() {
  // 产品路由变化时作废未完成的分页请求，避免旧产品响应污染新页面。
  machinePageRequestId++
  loading.value = true
  err.value = ''
  try {
    data.value = await productApi.getByOem(slug.value)
    machinePage.value = 1
    machinePageError.value = ''
    applySeo()
  } catch (e: any) {
    err.value = e?.problem?.detail || e?.response?.data?.detail || e?.message || t('pub.loadFailedTitle')
    data.value = null
  } finally {
    loading.value = false
  }
}

async function loadMachinePage(page: number) {
  if (!data.value) return
  const requestId = ++machinePageRequestId
  const requestedSlug = slug.value
  const requestedProductId = data.value.id
  machinePageLoading.value = true
  machinePageError.value = ''
  try {
    const result = await productApi.getMachineApplicationsPage(slug.value, page, machinePageSize)
    if (requestId === machinePageRequestId && data.value?.id === requestedProductId && slug.value === requestedSlug) {
      data.value.machineApplications = result.items
      data.value.machineApplicationCount = result.total
      machinePage.value = result.page
    }
  } catch (e: any) {
    if (requestId === machinePageRequestId && data.value?.id === requestedProductId && slug.value === requestedSlug)
      machinePageError.value = e?.problem?.detail || e?.response?.data?.detail || e?.message || t('pub.machineDataLoadFailed')
  } finally {
    if (requestId === machinePageRequestId) machinePageLoading.value = false
  }
}

// ===== P3.3 (Task 11): SEO + OG meta =====
let ogTags: HTMLMetaElement[] = []
function applySeo() {
  const d = data.value
  if (!d) return
  // title
  const brand = (d.crossReferences?.[0]?.oemBrand) ?? d.oem2 ?? ''
  const title = `${d.productName1 ?? ''} ${d.productName2 ?? ''} ${brand} ${d.oemNoDisplay} - SakuraFilter`.replace(/\s+/g, ' ').trim()
  document.title = title
  // OG meta (动态创建, 组件卸载时移除)
  ensureOgTag('og:title', `${d.productName1 ?? ''} ${d.productName2 ?? ''}`.trim())
  ensureOgTag('og:description', `${d.productName1 ?? ''} ${d.productName2 ?? ''} ${brand} ${d.oemNoDisplay}`.replace(/\s+/g, ' ').trim())
  ensureOgTag('og:type', 'product')
  if (d.images && d.images.length > 0 && d.images[0].imageUrl) {
    ensureOgTag('og:image', d.images[0].imageUrl)
  }
  // canonical link (V2 Task 4.4: SEO URL, 与后端 BuildProductUrl 逻辑对齐)
  const seoPath = buildProductUrl({
    productName1: d.productName1,
    productName2: d.productName2,
    oemBrand: d.crossReferences?.[0]?.oemBrand,
    oemNo3: d.crossReferences?.[0]?.oemNo3,
    oemNoDisplay: d.oemNoDisplay
  })
  ensureLinkTag('canonical', `${location.origin}${seoPath}`)
}
function ensureOgTag(property: string, content: string) {
  let el = document.head.querySelector<HTMLMetaElement>(`meta[property="${property}"]`)
  if (!el) {
    el = document.createElement('meta')
    el.setAttribute('property', property)
    document.head.appendChild(el)
    ogTags.push(el)
  }
  el.setAttribute('content', content)
}
function ensureLinkTag(rel: string, href: string) {
  let el = document.head.querySelector<HTMLLinkElement>(`link[rel="${rel}"]`)
  if (!el) {
    el = document.createElement('link')
    el.setAttribute('rel', rel)
    document.head.appendChild(el)
    ogTags.push(el as any)
  }
  el.setAttribute('href', href)
}

// ===== P3.3 (Task 11): imageKey 命名 (R5 规格) =====
// 主图: oem2/{OEM}.jpg
// 副图: oem2/{OEM}_{slot}.jpg (slot 2-6)
function buildImageUrl(key: string): string {
  if (key && key.startsWith('http')) return key
  // 🔧 fix(审查): 有存储 key 时走 API 代理 — key 为安全字符集 [A-Za-z0-9/._-], 无需 URL 编码
  //   (encodeURIComponent 会产生 %2F → Kestrel 拒绝 → 400; 后端 IsSafeKey 白名单兜底)
  if (key) return `/api/public/images/${key}`
  // 🔧 fix(图片裂图 v2): 无 key 时直接返回占位图, 不再拼旧路径 /oem2/{oem}.jpg
  //   WHY: 用户反馈 06202 等未上传图片产品显示断裂图标 — 旧路径 /oem2/ 无对应静态资源/代理,
  //        dev 下 vite 返回 SPA index.html, el-image 无法解码 → 裂图。
  //        占位图 (product-placeholder.svg) 始终存在, 直接兜底避免裂图。
  return placeholderImage
}

// 收集所有可用图片 URL (主图 + 副图 slot 1-6, R5 规格命名)
const imageUrls = computed(() => {
  const d = data.value
  if (!d) return []
  return (d.images ?? []).map(img => ({
    slot: img.slot,
    url: img.imageUrl || buildImageUrl(img.imageKey),
    // V2(2026-08-24): 管理后台逐图配置的尺寸标注开关
    showDimension: !!img.showDimension
  }))
})

// ===== 尺寸标注线 (V2 功能 2026-08-24) =====
//   示意模式: 线段按图片尺寸等比展示, 数值显示真实 mm (以参数表为准)
//   🔧 fix(2026-08-24 体验): 显示与否完全以管理后台 show_dimension 配置为准,
//     移除本地临时开关 (客户侧不覆盖产品配置)
const activeImageShowDim = computed(() => {
  const img = imageUrls.value[activeImageIdx.value]
  return img?.showDimension ?? false
})
const dimensionSpecs = computed(() => {
  const d = data.value
  if (!d) return null
  if (!d.d1Mm || !d.h1Mm) return null
  return { d1: d.d1Mm, h1: d.h1Mm }
})

// 工业极简融合风: 主图 + 灯箱预览列表
const placeholderImage = '/images/product-placeholder.svg'
const mainImage = computed(() => imageUrls.value[0]?.url ?? placeholderImage)
function usePlaceholder(event: Event): void {
  const image = event.currentTarget as HTMLImageElement | null
  if (image && !image.src.endsWith(placeholderImage)) image.src = placeholderImage
}
const previewSrcList = computed(() => imageUrls.value.map(i => i.url))
const activeImageIdx = ref(0)
const activeImage = computed(() => imageUrls.value[activeImageIdx.value]?.url ?? mainImage.value)

// Hero 区关键规格 4 卡片 (D1 / H1 / Media / Type)
const heroSpecs = computed(() => {
  const d = data.value
  if (!d) return []
  return [
    { label: 'D1', value: d.d1Mm ? `${d.d1Mm}mm` : '—' },
    { label: 'H1', value: d.h1Mm ? `${d.h1Mm}mm` : '—' },
    { label: 'Media', value: d.media ?? '—' },
    { label: 'Type', value: d.type ?? '—' }
  ]
})

// 统计行 (替代 OEM 数 + 适配车型数 + 图片数)
const stats = computed(() => {
  const d = data.value
  if (!d) return []
  return [
    { label: t('product.crossReference'), value: d.crossReferences?.length ?? 0 },
    { label: t('pub.machineApps'), value: d.machineApplicationCount ?? d.machineApplications?.length ?? 0 },
    { label: t('pub.imageTab'), value: imageUrls.value.length }
  ]
})

// ===== 2026-12-14: 查询上下文与「命中依据」 =====
// WHY: 客户从搜索结果点进来时，他搜的品牌原先只出现在页面底部的「替代 OEM」表格里，
//   顶部一个字都没有 → “我搜 PIUSI，怎么进来是 CIMTEK？是不是进错页了？”
// 标题不跟着查询走: 同一款滤芯会被 PIUSI / CIMTEK / LURO 等 7 个品牌搜到，
//   标题若跟着变，分享与收藏后看到的名字就不一样，canonical / SEO 也会漂。
//   所以: 产品身份（这是什么）保持稳定，这里单独回答「你为什么看到它」。
const queryContext = computed(() => normalizeQueryContext(route.query as Record<string, unknown>))
const hasQuery = computed(() => hasQueryContext(queryContext.value))

const matchedCrossReferences = computed(() => {
  const hits: Array<{ index: number; match: SearchMatch }> = []
  ;(data.value?.crossReferences ?? []).forEach((ref, index) => {
    const match = matchCrossReference(queryContext.value, ref)
    if (match) hits.push({ index, match })
  })
  return hits
})
const matchedCrossReferenceIndexes = computed(
  () => new Set(matchedCrossReferences.value.map((hit) => hit.index))
)
const primaryCrossMatch = computed(() => matchedCrossReferences.value[0]?.match ?? null)

const primaryMachineMatch = computed(() => {
  for (const app of data.value?.machineApplications ?? []) {
    const match = matchMachineApplication(queryContext.value, app)
    if (match) return match
  }
  return null
})

// 横幅只在「确实有了命中」时出现 —— 手动改 URL 或直接访问 SEO 链接时不该凭空提示
const bannerMatch = computed(() => primaryCrossMatch.value ?? primaryMachineMatch.value)
const showMatchBanner = computed(() => hasQuery.value && bannerMatch.value !== null)

// 产品名缺失（全库约 13% 的产品没有名称候选）时用 OEM 编号兜底标题，
// 但副标题不能再重复同一个编号 —— 否则整页看起来像渲染错误（实际已发生）。
// 2026-12-15: 拼装逻辑抽到 utils/product-hero-subtitle.ts 并加单测 —— 原实现在 oem2 为空时
//   渲染成 `— · 000312000`（生产实测命中），客户会以为字段渲染失败。
const heroSubtitle = computed(() => buildHeroSubtitle(data.value))

// 命中的交叉引用置顶（sort 稳定，命中项之间与其余项都保持原顺序），
// 客户搜什么，表格第一行就是那一条，不需要在几十行里找。
const orderedCrossReferences = computed(() =>
  (data.value?.crossReferences ?? [])
    .map((ref, index) => ({ ref, matched: matchedCrossReferenceIndexes.value.has(index) }))
    .sort((a, b) => Number(b.matched) - Number(a.matched))
)

// 清理 OG meta (避免页面切换残留)
onUnmounted(() => {
  machinePageRequestId++
  for (const el of ogTags) el.remove()
  ogTags = []
  document.title = 'SakuraFilter'
})

onMounted(load)
watch(() => slug.value, load)

function goBack() {
  router.back()
}

// ===== P0 UX 修复 (Day 14): 详情页操作按钮带上下文 =====
//   - 查询替代: 滚动到页面下方"替代 OEM" 表格, 而非裸跳 /search
//     (用户报告 P0: 跳到 /search 不带参数, 需要手输, 体验断链)
//   - 加入对比: 携带当前产品 ID 跳 /compare?ids=<id> (公开对比页, 游客可用)
//     (P0: 原实现跳 /admin/compare 需登录, 体验断链)
//     公开页未登录用户可直接访问 /compare, 无需 redirect/login
function goToAlternatives() {
  const el = document.getElementById('section-alternatives')
  if (el) {
    el.scrollIntoView({ behavior: 'smooth', block: 'start' })
  } else {
    ElMessage.warning(t('common.feedback.info_024'))
  }
}

function addToCompare() {
  if (!data.value?.oemNoDisplay) {
    ElMessage.warning(t('common.feedback.info_004'))
    return
  }
  // V3(2026-08-25): 详情页加入对比 → 全局 store (useCompareStore), 不跳转;
  //   用户从哪来回哪去 (router.back 或继续浏览), 全局浮动栏/搜索页摘要条自动显示 N/6
  // 正式目录产品只能用 OEM NO 1 进入独立目录比较集合；数字 id 属于另一张旧产品表。
  store.addCatalog(data.value.oemNoDisplay)
}

function numOrDash(v?: number | string) {
  if (v === null || v === undefined || v === '') return '—'
  return v
}
</script>

<template>
  <!-- 工业极简融合风: 大字号 + 大留白 + 1px hairline + 数字驱动 -->
  <div class="p-4 md:p-8 max-w-7xl mx-auto">
    <!-- 顶部细条: 返回 + OEM + 状态徽章 -->
    <div class="flex items-center gap-3 mb-6 text-xs text-muted">
      <button
        @click="goBack"
        class="hover:text-[var(--color-accent)] flex items-center gap-1"
        :aria-label="t('pub.backPrev')"
      >
        <span aria-hidden="true">←</span> {{ t('pub.back') }}
      </button>
      <span class="text-[var(--color-border)]" aria-hidden="true">/</span>
      <span v-if="data" class="font-mono">{{ data.oemNoDisplay }}</span>
      <template v-if="data">
        <span class="text-[var(--color-border)]" aria-hidden="true">·</span>
        <span>{{ data.type }}</span>
      </template>
    </div>

    <div
      v-if="err"
      class="mb-6 hairline bg-[var(--color-bg-elevated)] p-6 text-center"
      role="alert"
      aria-live="assertive"
    >
      <div class="text-2xl font-semibold text-[var(--color-text)] mb-2">{{ t('pub.productNotFound') }}</div>
      <div class="text-sm text-muted mb-4">
        {{ t('pub.oemNo') }} <code class="font-mono px-1 py-0.5 bg-[var(--color-bg)]">{{ slug }}</code> {{ t('pub.notInDb') }}
      </div>
      <div class="text-xs text-muted mb-4">
        {{ t('pub.notFoundHint') }}
      </div>
      <div class="flex gap-2 justify-center">
        <el-button type="primary" @click="router.push('/search')">{{ t('pub.goSearch') }}</el-button>
        <el-button @click="load()">{{ t('pub.retry') }}</el-button>
      </div>
    </div>

    <!-- P1.2 骨架屏: 加载期间展示详情骨架, 提升感知性能 -->
    <SkeletonCard v-if="loading && !data" variant="detail" />

    <!-- ===== Hero 区: 左图 5/12 + 右关键信息 7/12 ===== -->
    <section v-if="data" class="grid grid-cols-1 lg:grid-cols-12 gap-8 lg:gap-12 mb-12" role="region" :aria-label="t('pub.keyInfo')">
      <!-- 左: 主图 + 缩略图列表 -->
      <div class="lg:col-span-5">
        <div class="hairline bg-[var(--color-bg-elevated)] aspect-square flex items-center justify-center overflow-hidden relative">
          <el-image
            :src="activeImage"
            :preview-src-list="previewSrcList"
            :initial-index="activeImageIdx"
            fit="contain"
            :preview-teleported="true"
            class="w-full h-full"
            hide-on-click-modal
          >
            <template #error>
              <div class="w-full h-full flex items-center justify-center text-muted text-sm">
                <div class="text-center">
                  <div class="text-4xl mb-2">⊘</div>
                  <div>{{ t('pub.noImage') }}</div>
                  <div class="text-xs mt-1">{{ t('pub.imageNamingHint', { oem: data.oemNoDisplay }) }}</div>
                </div>
              </div>
            </template>
            <template #placeholder>
              <div class="w-full h-full flex items-center justify-center text-muted text-xs">{{ t('pub.loading') }}</div>
            </template>
          </el-image>

          <!-- V2(2026-08-24): 尺寸标注线 overlay — 管理后台开启后展示, 黑白极简工程图纸风(无箭头) -->
          <svg
            v-if="activeImageShowDim && dimensionSpecs"
            viewBox="0 0 400 400"
            class="absolute inset-0 w-full h-full pointer-events-none"
            role="img"
            :aria-label="t('pub.dimensionDiagram')"
          >
            <!-- 高度线 H1 (右侧垂直: 细线 + 端部短界线, 无箭头; 靠右缘避免遮挡主图) -->
            <g stroke="#2C2C2A" stroke-width="1" fill="none" opacity="0.9">
              <line x1="368" y1="60" x2="368" y2="335" />
              <line x1="358" y1="60" x2="378" y2="60" />
              <line x1="358" y1="335" x2="378" y2="335" />
            </g>
            <!-- 宽度线 D1 (底部水平: 细线 + 端部短界线, 无箭头; 靠下缘避免遮挡主图) -->
            <g stroke="#2C2C2A" stroke-width="1" fill="none" opacity="0.9">
              <line x1="65" y1="382" x2="335" y2="382" />
              <line x1="65" y1="372" x2="65" y2="392" />
              <line x1="335" y1="372" x2="335" y2="392" />
            </g>
            <!-- 数值文字 (无矩形框, 白色描边 halo 保证可读性, 极简; 标签贴线内侧) -->
            <g font-family="monospace" font-size="13" font-weight="500" fill="#2C2C2A"
               stroke="#FFFFFF" stroke-width="3" stroke-linejoin="round" paint-order="stroke fill">
              <text x="362" y="204" text-anchor="end">{{ dimensionSpecs.h1 }}mm</text>
              <text x="200" y="374" text-anchor="middle">{{ dimensionSpecs.d1 }}mm</text>
            </g>
            <!-- 示意图提示 -->
            <text x="12" y="26" font-size="10" fill="#888780">{{ t('pub.diagramNote') }}</text>
          </svg>
        </div>
        <!-- 缩略图列表 -->
        <div v-if="imageUrls.length > 1" class="flex gap-2 mt-3 overflow-x-auto">
          <button
            v-for="(img, idx) in imageUrls"
            :key="img.slot"
            @click="activeImageIdx = idx"
            :class="[
              'w-16 h-16 hairline flex-shrink-0 overflow-hidden bg-[var(--color-bg-elevated)]',
              activeImageIdx === idx ? 'ring-1 ring-[var(--color-accent)]' : ''
            ]"
          >
            <img :src="img.url" :alt="`Slot ${img.slot}`" class="w-full h-full object-cover" loading="lazy" @error="usePlaceholder" />
          </button>
        </div>
      </div>

      <!-- 右: 关键信息 (大字号 + 规格 + 统计) -->
      <div class="lg:col-span-7 flex flex-col justify-between">
        <div>
          <!-- 巨大标题 -->
          <!-- 2026-12-14: 产品名缺失时回退到 OEM 编号 —— 原实现渲染成一条 “—”，
               客户点进来完全不知道这是什么东西（全库有 6309 个产品没有名称候选）。 -->
          <h1 class="text-3xl md:text-4xl font-medium tracking-tight leading-tight">
            {{ data.productName1 || data.oemNoDisplay || '—' }}
            <span v-if="data.productName1" class="text-[var(--color-text-muted)] font-normal">{{ data.productName2 }}</span>
          </h1>
          <!-- 副标题 -->
          <div class="text-sm text-muted mt-2 font-mono tabular-nums">
            {{ heroSubtitle }}
          </div>

          <!-- 2026-12-14: 来路说明 —— 客户搜的品牌为什么能到这个页面。
               WHY: 没有这一行，客户搜 PIUSI 却在标题上看到 Product Name，会怀疑进错页/搜错。
               标题保持不变（同一产品被多个品牌搜到，标题跟着变会让分享链接与 SEO 漂移），
               只用一句话交代「你的哪个词命中了本条的哪个字段」。 -->
          <div
            v-if="showMatchBanner && bannerMatch"
            class="mt-4 flex flex-wrap items-center gap-x-2 gap-y-1 border-l-2 border-[var(--color-accent)] pl-3 py-1.5 text-sm"
            data-testid="detail-match-banner"
          >
            <span class="text-[var(--color-text)]">
              {{ t('pub.queryHitBannerField', { query: bannerMatch.query, label: bannerMatch.label, value: bannerMatch.value }) }}
            </span>
            <button
              v-if="matchedCrossReferences.length > 0"
              class="ml-auto text-xs text-[var(--color-accent)] hover:underline"
              @click="goToAlternatives"
            >
              {{ t('pub.viewAllRefs', { count: data?.crossReferences?.length ?? 0 }) }}
            </button>
          </div>

          <!-- 关键规格 4 卡片 -->
          <div class="grid grid-cols-2 md:grid-cols-4 gap-3 mt-8">
            <div v-for="spec in heroSpecs" :key="spec.label" class="hairline p-4 bg-[var(--color-bg-elevated)]">
              <div class="text-[10px] uppercase tracking-wider text-muted">{{ spec.label }}</div>
              <div class="text-xl font-medium mt-1 font-mono tabular-nums">{{ spec.value }}</div>
            </div>
          </div>

          <!-- 统计行 -->
          <div class="flex items-center gap-6 mt-6 text-sm">
            <div v-for="s in stats" :key="s.label" class="flex items-baseline gap-2">
              <span class="text-2xl font-medium font-mono tabular-nums">{{ s.value }}</span>
              <span class="text-xs text-muted uppercase tracking-wider">{{ s.label }}</span>
            </div>
          </div>
        </div>

        <!-- 操作按钮 (查询替代/对比/分享) -->
        <!-- P0 修复 (Day 14): 两个按钮都带上下文, 跳到目标后无需用户手输 -->
        <div class="flex gap-2 mt-8">
          <el-button @click="goToAlternatives" plain size="small">
            {{ t('pub.altOemQuery', { count: data?.crossReferences?.length ?? 0 }) }}
          </el-button>
          <el-button @click="addToCompare" plain size="small">{{ t('pub.addCompare') }}</el-button>
        </div>
      </div>
    </section>

    <!-- ===== 详细规格: 章节标题 + 4 卡片 2x2 ===== -->
    <section v-if="data" class="mb-12">
      <div class="flex items-baseline justify-between hairline-b pb-2 mb-6">
        <h2 class="text-sm font-medium uppercase tracking-wider">{{ t('pub.fullSpec') }}</h2>
        <span class="text-xs text-muted">{{ t('pub.items4') }}</span>
      </div>
      <div class="grid grid-cols-1 md:grid-cols-2 gap-6">
        <!-- 基础信息 -->
        <div class="hairline p-6 bg-[var(--color-bg-elevated)]">
          <h3 class="text-xs uppercase tracking-wider text-muted mb-4">{{ t('pub.basicInfo') }}</h3>
          <div class="grid grid-cols-2 gap-y-3 text-sm">
            <div class="text-muted">Product Name 1</div><div class="font-mono" data-testid="spec-product-name-1">{{ data.productName1 || '—' }}</div>
            <div class="text-muted">Product Name 2</div><div class="font-mono" data-testid="spec-product-name-2">{{ data.productName2 || '—' }}</div>
            <div class="text-muted">Type</div><div class="font-mono">{{ data.type || '—' }}</div>
            <div class="text-muted">OEM 2</div><div class="font-mono">{{ data.oem2 || '—' }}</div>
            <div class="text-muted">OEM 3</div><div class="font-mono text-[var(--color-accent)]">{{ data.oemNoDisplay || '—' }}</div>
          </div>
        </div>

        <!-- 尺寸 -->
        <div class="hairline p-6 bg-[var(--color-bg-elevated)]">
          <h3 class="text-xs uppercase tracking-wider text-muted mb-4">{{ t('pub.sizeMm') }}</h3>
          <div class="grid grid-cols-4 gap-y-3 text-sm">
            <div class="text-muted text-xs">D1</div><div class="font-mono tabular-nums">{{ numOrDash(data.d1Mm) }}</div>
            <div class="text-muted text-xs">D2</div><div class="font-mono tabular-nums">{{ numOrDash(data.d2Mm) }}</div>
            <div class="text-muted text-xs">D3</div><div class="font-mono tabular-nums">{{ numOrDash(data.d3Mm) }}</div>
            <div class="text-muted text-xs">D4</div><div class="font-mono tabular-nums">{{ numOrDash(data.d4Mm) }}</div>
            <div class="text-muted text-xs">H1</div><div class="font-mono tabular-nums">{{ numOrDash(data.h1Mm) }}</div>
            <div class="text-muted text-xs">H2</div><div class="font-mono tabular-nums">{{ numOrDash(data.h2Mm) }}</div>
            <div class="text-muted text-xs">H3</div><div class="font-mono tabular-nums">{{ numOrDash(data.h3Mm) }}</div>
            <div class="text-muted text-xs">H4</div><div class="font-mono tabular-nums">{{ numOrDash(data.h4Mm) }}</div>
            <div class="text-muted text-xs">{{ t('pub.d7Thread') }}</div><div class="font-mono">{{ data.d7Thread || '—' }}</div>
            <div class="text-muted text-xs">{{ t('pub.d8Thread') }}</div><div class="font-mono">{{ data.d8Thread || '—' }}</div>
            <div class="text-muted text-xs">{{ t('pub.checkValve') }}</div><div class="font-mono tabular-nums">{{ numOrDash(data.noCheckValves) }}</div>
            <div class="text-muted text-xs">{{ t('pub.bypassValve') }}</div><div class="font-mono tabular-nums">{{ numOrDash(data.noBypassValves) }}</div>
          </div>
        </div>

        <!-- 性能 -->
        <div class="hairline p-6 bg-[var(--color-bg-elevated)]">
          <h3 class="text-xs uppercase tracking-wider text-muted mb-4">{{ t('pub.performance') }}</h3>
          <div class="grid grid-cols-2 gap-y-3 text-sm">
            <div class="text-muted">Media Name</div><div class="font-mono">{{ data.media || '—' }}</div>
            <div class="text-muted">Media Model</div><div class="font-mono">{{ data.mediaModel || '—' }}</div>
            <div class="text-muted">Bypass LR</div><div class="font-mono tabular-nums">{{ numOrDash(data.bypassValveLr) }}</div>
            <div class="text-muted">Bypass HR</div><div class="font-mono tabular-nums">{{ numOrDash(data.bypassValveHr) }}</div>
            <div class="text-muted">Efficiency 1/2</div><div class="font-mono">{{ data.efficiency1 || '—' }} / {{ data.efficiency2 || '—' }}</div>
            <div class="text-muted">Bypass Pressure</div><div class="font-mono tabular-nums">{{ numOrDash(data.bypassPressure) }}</div>
            <div class="text-muted">Δ Collapse (bar)</div><div class="font-mono tabular-nums">{{ numOrDash(data.collapsePressureBar) }}</div>
            <div class="text-muted">Seal Material</div><div class="font-mono">{{ data.sealingMaterial || '—' }}</div>
            <div class="text-muted">Temp Range</div><div class="font-mono">{{ data.tempRange || '—' }}</div>
          </div>
        </div>

        <!-- 包装 -->
        <div class="hairline p-6 bg-[var(--color-bg-elevated)]">
          <h3 class="text-xs uppercase tracking-wider text-muted mb-4">{{ t('pub.packaging') }}</h3>
          <div class="grid grid-cols-2 gap-y-3 text-sm">
            <div class="text-muted">Carton QTY</div><div class="font-mono tabular-nums">{{ numOrDash(data.qtyPerCarton) }}</div>
            <div class="text-muted">Weight (KGS)</div><div class="font-mono tabular-nums">{{ numOrDash(data.weightKgs) }}</div>
            <div class="text-muted">Length (mm)</div><div class="font-mono tabular-nums">{{ numOrDash(data.cartonLengthMm) }}</div>
            <div class="text-muted">Width (mm)</div><div class="font-mono tabular-nums">{{ numOrDash(data.cartonWidthMm) }}</div>
            <div class="text-muted">Height (mm)</div><div class="font-mono tabular-nums">{{ numOrDash(data.cartonHeightMm) }}</div>
            <div class="text-muted">Volume (m³)</div>
            <div class="font-mono tabular-nums font-medium">{{ numOrDash(data.volumePerCartonM3) }}</div>
          </div>
        </div>
      </div>
    </section>

    <!-- ===== 替代 OEM (全宽表格) ===== -->
    <section v-if="data" class="mb-12" id="section-alternatives">
      <div class="flex items-baseline justify-between hairline-b pb-2 mb-6">
        <h2 class="text-sm font-medium uppercase tracking-wider">{{ t('pub.altOem') }}</h2>
        <span class="text-xs text-muted font-mono tabular-nums">{{ t('pub.countItems', { count: data.crossReferences?.length ?? 0 }) }}</span>
      </div>
      <!-- 2026-12-14: 命中的交叉引用置顶并打「你搜索的」标记 ——
           客户搜 PIUSI 进来，第一行就该是他搜的那一条，而不是在几十行里翻找。 -->
      <el-table v-if="data.crossReferences && data.crossReferences.length > 0"
        :data="orderedCrossReferences" size="small" max-height="400" data-testid="xref-table">
        <el-table-column label="OEM BRAND" width="260">
          <template #default="{ row }">
            <span class="inline-flex items-center gap-1.5">
              <el-tag v-if="row.matched" size="small" type="success" effect="plain" data-testid="xref-row-matched">
                {{ t('pub.youSearched') }}
              </el-tag>
              <span class="font-mono">{{ row.ref.oemBrand || '—' }}</span>
            </span>
          </template>
        </el-table-column>
        <el-table-column prop="ref.oemNo3" label="OEM 3 NO." width="240" />
        <el-table-column prop="ref.productName1" label="PRODUCT NAME 1" />
      </el-table>
      <div v-else class="text-muted text-sm py-8 text-center">{{ t('pub.noAltOem') }}</div>
    </section>

    <!-- ===== 适配车型 (全宽表格) ===== -->
    <section v-if="data" class="mb-12">
      <div class="flex items-baseline justify-between hairline-b pb-2 mb-6">
        <h2 class="text-sm font-medium uppercase tracking-wider">{{ t('pub.machineApps') }}</h2>
        <span class="text-xs text-muted font-mono tabular-nums">{{ t('pub.countItems', { count: data.machineApplicationCount ?? data.machineApplications?.length ?? 0 }) }}</span>
      </div>
      <el-table v-loading="machinePageLoading" v-if="data.machineApplications && data.machineApplications.length > 0"
        :data="data.machineApplications" row-key="id" size="small" max-height="500">
        <el-table-column prop="machineBrand" :label="t('pub.brand')" width="140" />
        <el-table-column prop="machineModel" :label="t('pub.model')" width="160" />
        <el-table-column prop="modelName" :label="t('pub.name')" width="160" />
        <el-table-column prop="engineBrand" :label="t('pub.engineBrand')" width="120" />
        <el-table-column prop="engineType" :label="t('pub.engineModel')" width="140" />
        <el-table-column prop="productionDateStart" :label="t('pub.prodFrom')" width="100" />
        <el-table-column prop="productionDateEnd" :label="t('pub.prodTo')" width="100" />
        <el-table-column prop="power" :label="t('pub.power')" width="100" />
      </el-table>
      <div v-else class="text-muted text-sm py-8 text-center">{{ t('pub.noMachineApps') }}</div>
      <div v-if="machinePageError" class="text-sm text-danger mt-3" role="alert">{{ machinePageError }}</div>
      <div v-if="(data.machineApplicationCount ?? 0) > machinePageSize" class="flex justify-center mt-4">
        <el-pagination
          :current-page="machinePage"
          :page-size="machinePageSize"
          :total="data.machineApplicationCount"
          layout="prev, pager, next, total"
          @current-change="loadMachinePage"
        />
      </div>
    </section>

    <!-- ===== 图片画廊 (全宽 grid) ===== -->
    <section v-if="data && imageUrls.length > 0" class="mb-12">
      <div class="flex items-baseline justify-between hairline-b pb-2 mb-6">
        <h2 class="text-sm font-medium uppercase tracking-wider">{{ t('pub.gallery') }}</h2>
        <span class="text-xs text-muted font-mono tabular-nums">{{ t('pub.countImages', { count: imageUrls.length }) }}</span>
      </div>
      <div class="grid grid-cols-2 sm:grid-cols-3 md:grid-cols-6 gap-3">
        <div v-for="(img, idx) in imageUrls" :key="img.slot"
          class="hairline aspect-square bg-[var(--color-bg-elevated)] overflow-hidden cursor-pointer">
          <el-image
            :src="img.url"
            :preview-src-list="previewSrcList"
            :initial-index="idx"
            fit="cover"
            :preview-teleported="true"
            class="w-full h-full"
            hide-on-click-modal
            loading="lazy"
          >
            <template #error>
              <div class="w-full h-full flex items-center justify-center text-muted text-xs">
                ⊘
              </div>
            </template>
          </el-image>
        </div>
      </div>
    </section>

    <!-- 备注 -->
    <section v-if="data?.remark" class="hairline p-6 bg-[var(--color-bg-elevated)]">
      <h3 class="text-xs uppercase tracking-wider text-muted mb-3">{{ t('pub.remark') }}</h3>
      <div class="text-sm">{{ data.remark }}</div>
    </section>
  </div>
</template>

<style scoped>
/* 工业极简风: 等宽数字 + 字距优化 */
.font-mono {
  font-family: 'JetBrains Mono', 'SF Mono', 'Consolas', monospace;
}

/* tabular-nums: 数字等宽对齐, 工业风必备 */
.tabular-nums {
  font-variant-numeric: tabular-nums;
}

/* 章节标题 uppercase letter-spacing */
.uppercase {
  text-transform: uppercase;
}
.tracking-wider {
  letter-spacing: 0.05em;
}

/* 顶部细条分隔符 */
.text-\[var\(--color-border\)\] {
  color: var(--color-border);
}

/* el-image 容器透明背景, 让 var(--color-bg-elevated) 透出 */
:deep(.el-image__inner) {
  background: transparent;
}

/* 缩略图选中环 */
.ring-1 {
  box-shadow: 0 0 0 1px var(--color-accent);
}
</style>
