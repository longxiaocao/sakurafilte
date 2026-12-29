<script setup lang="ts">
// Day 9: 后台产品表单 (新增/编辑)
//   - 7 分区布局 (与 ProductFormDto 一致)
//   - 行内保存
// Day 10: 分区 2 oemBrand 改为 el-autocomplete, 从 dictApi.oemBrands.typeahead 自动补全 (P1.3)
// Day 10+ P2.2: 7 分区全部接入 typeahead (productName1/2/type/oemNo3/media/machine/engine)
// Day 10+ P5.1: 包装尺寸 L/W/H → Volume 自动计算 (m³), 母箱同理
// Day 10+ P5.2: 尺寸/性能字段后挂 ? 图标, 鼠标悬停显示字段说明 (FieldHelpPopover)
import { ref, reactive, onMounted, computed, watch, onBeforeUnmount, nextTick } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage, ElMessageBox } from 'element-plus'
import { adminProductApi, imageApi, dictApi, oemCatalogApi } from '@/api'
import FieldHelpPopover from '@/components/FieldHelpPopover.vue'  // P5.2
// V24-F48 (spec Task 5.1.25): 表单数据 localStorage 持久化, 409 冲突时恢复草稿
import { useFormDraft } from '@/composables/useFormDraft'

const props = withDefaults(defineProps<{
  /** 嵌入高级搜索的模态框时复用完整表单，不触发路由跳转。 */
  embedded?: boolean
  initialOem?: string
}>(), {
  embedded: false,
  initialOem: ''
})
const emit = defineEmits<{
  (e: 'cancel'): void
  (e: 'saved'): void
}>()

const { t } = useI18n()

const route = useRoute()
const router = useRouter()

const isEdit = computed(() => !!route.params.id)
// 🔧 fix(2026-08-22 走查 P3-1): :id 非数字 (如误输 MR.1 编码) 时 Number() 得 NaN,
//   标题显示 "Edit Product #NaN"。无效 id → null, 模板显示"产品不存在", load 不发 API 请求。
const productId = computed(() => {
  const n = route.params.id ? Number(route.params.id) : 0
  return Number.isFinite(n) && n > 0 ? n : null
})
// 🔧 fix(审查): Tab 式分区重构 (用户反馈: 信息密度低) — el-collapse 多区展开 → el-tabs 左侧竖向 Tab
//   默认激活基础信息分区, 切换分区保留表单状态
const activeTab = ref('1')

// P2-7 修复 v2: 保存乐观锁冲突后的 reload timer 引用, 卸载时清理
//   WHY: 用户在 1.5s 内导航离开后, 旧 timer 仍会触发 window.location.reload() 造成意外跳转
let reloadTimer: ReturnType<typeof setTimeout> | null = null

const form = reactive<any>({
  productName1: '',
  productName2: '',
  type: '',
  mr1: '',
  oemNo1: '',
  oem2: '',
  isPublished: true,
  remark: '',
  d1Mm: null,
  d2Mm: null,
  d3Mm: null,
  d4Mm: null,
  h1Mm: null,
  h2Mm: null,
  h3Mm: null,
  h4Mm: null,
  d7Thread: '',
  d8Thread: '',
  noCheckValves: null,
  noBypassValves: null,
  noCheckValvesRaw: '',
  noBypassValvesRaw: '',
  media: '',
  mediaModel: '',
  bypassValveLr: null,
  bypassValveHr: null,
  efficiency1: '',
  efficiency2: '',
  bypassPressure: null,
  collapsePressureBar: null,
  bypassValveLrRaw: '',
  bypassValveHrRaw: '',
  bypassPressureRaw: '',
  collapsePressureBarRaw: '',
  sealingMaterial: '',
  tempRange: '',
  qtyPerCarton: null,
  weightKgs: null,
  cartonLengthMm: null,
  cartonWidthMm: null,
  cartonHeightMm: null,
  volumePerCartonM3: null,  // P5.1 自动计算, 也可显式覆盖
  masterBoxQty: null,
  masterBoxWeightKgs: null,
  masterBoxLengthMm: null,
  masterBoxWidthMm: null,
  masterBoxHeightMm: null,
  crossReferences: [],
  machineApplications: []
})

// V24-F59: 客户端稳定 uid (v-for key 用, 不提交后端)
//   WHY: xref/machineApp 行可增删, 用 index 作 key 会导致删除中间项时输入框/校验状态错位
//   - 统一计数器, 组件实例生命周期内全局唯一 (xref/app 共享, 避免双计数器混淆)
//   - addXref/addApp/load 时分配, save 时剥离 (_uid 不提交后端)
let rowUidSeq = 0
const newXrefRow = () => ({ _uid: ++rowUidSeq, oemBrand: '', oemNo3: '' }) as any
const newAppRow = () => ({ _uid: ++rowUidSeq, machineBrand: '', machineModel: '' }) as any
const withUid = <T,>(item: T) => ({ _uid: ++rowUidSeq, ...item }) as any

// E2E BD.3 修复 v2: 乐观锁并发令牌 (PG xmin), GET 时保存, PUT 时带回
//   后端用此值覆盖实体加载时的 xmin, 检测"先读后写"并发丢失更新
const rowVersion = ref<number>(0)
// 图片 API 使用 OEM NO 1 作为稳定关联锚点；MR.1 仍为空时不回退到误导性的 OEM 2。
const imageAnchor = ref('')

// V24-F48 (spec Task 5.1.25): 表单草稿管理
//   - key 用 mr1 (编辑模式有值) 或 'new' (新增模式), 区分不同记录的草稿
//   - startAutoSave 在 load() 完成后启动 (避免 GET 期间触发 watch)
//   - 409 XREF_CONFLICT 时弹窗询问是否恢复本地草稿
//   - save 成功后清理草稿 (避免下次进入表单时提示恢复旧数据)
const draftKey = computed(() => form.mr1 || (isEdit.value ? `edit_${productId.value}` : 'new'))
const draft = useFormDraft('product_form', () => ({ ...form, crossReferences: form.crossReferences, machineApplications: form.machineApplications }), draftKey.value)

// V2 Task 1.1: MR.1 前端校验规则 (与后端 AdminProductService.ValidateForm 对齐)
//   - required: 后端 MR1_REQUIRED 抛 ArgumentException, 前端同步拦截避免 400 往返
//   - pattern: 后端正则 ^[A-Za-z0-9]{1,10}$, 前端同口径
//   - max 10: maxlength 属性已限制, rules 兜底防止粘贴超长
const mr1Rules = [
  { pattern: /^[A-Za-z0-9]{1,10}$/, message: t('admin.productformview.error.mr1_format'), trigger: 'blur' }
]
// 图片使用 OEM NO 1；MR.1 仅为兼容尚未补齐 OEM NO 1 的历史记录。
const productAnchor = computed(() => form.oemNo1?.trim() || imageAnchor.value.trim() || form.mr1?.trim() || '')

// V2 Task 1.1: el-form ref, save 前调 validate() 触发 rules 校验
const formRef = ref()

const loading = ref(false)
// V24-F101 (P2-2, 规则 8): 加 loadError 让加载失败时显示 el-result + 重试按钮
//   WHY 不依赖拦截器 toast: 编辑模式加载失败用户看到空表单, 提交时才发现, 体验差
const loadError = ref<string | null>(null)
const saving = ref(false)
const uploading = ref(false)
const removing = ref(false)
const pendingPrimaryFile = ref<File | null>(null)
const pendingDetailFiles = ref<Record<number, File>>({})
const pendingPrimaryPreview = ref('')
const pendingDetailPreviews = ref<Record<number, string>>({})

// 改进 3.1: 图片上传进度条 state
//   uploadingSlot 标识当前上传位置 ('primary' | `detail-${slot}`), 用于 UI 定位进度条
//   uploadProgress 0-100 整数, 上传开始前置 0, 完成/失败后由 finally 重置
//   WHY 单一槽位: uploading.value 互斥锁保证同时仅一个上传, 无需多 slot 并发进度
const uploadingSlot = ref<string>('')
const uploadProgress = ref<number>(0)

// V2 Task 3.3.1: 图片分层 (主图按 OEM 3 + 详情图按 MR.1 共享)
//   images[0] 为主图 (slot=1, imageRole=primary)
//   images[1..5] 为详情图 (slot=2-6, imageRole=detail)
//   WHY 复用数组: 旧 UI 6 slot 网格布局保留, 仅语义分层
const images = ref<Record<number, { slot: number; imageKey: string; imageUrl: string; oemNo3?: string | null; imageRole?: string; showDimension?: boolean }>>({})
// 🔧 fix(审查): 详情图动态槽位 — 只显示已占用槽 + 1 个可添加槽 (用户反馈: 6 个空槽很丑)
//   上传成功后自动出现下一个空槽, 最多 5 张 (slot 2-6)
const detailSlots = computed(() => {
  const used = [2, 3, 4, 5, 6].filter((s) => images.value[s])
  const next = [2, 3, 4, 5, 6].find((s) => !images.value[s])
  return next ? [...used, next] : used
})
// V2: 主图上传时选择的 OEM 3 (从 form.crossReferences 已保存的 oemList 中选)
const selectedOemNo3ForPrimary = ref<string>('')

// 改进 3.2: 主图 OEM 3 切换拦截标志, 避免 watch 在回退赋值时递归触发
//   WHY: 用户取消切换时需回退 selectedOemNo3ForPrimary.value = oldVal, 该赋值会再次触发 watch
//   通过该 flag 跳过回退赋值的二次拦截, 防止"回退→触发 watch→再次判断→回退"死循环
let primaryOemNo3Changing = false

// 改进 3.2: 主图 OEM 3 切换提示 (已有主图且新 OEM 3 ≠ 当前主图 OEM 3 时弹 confirm)
//   场景: 用户已为主图 slot=1 上传了关联 OEM 3="A" 的主图, 此时切到 "B" 会导致:
//     - 旧主图仍以 "A" 命名存储在 MinIO, 不会自动删除
//     - 重新上传会以 "B" 命名写入新主图, 与旧主图并存造成存储冗余
//   解决: 切换前 confirm 让用户知晓影响, 取消则回退, 确认则提示后续需重新上传
watch(selectedOemNo3ForPrimary, async (newVal, oldVal) => {
  // 改进 3.2: 回退赋值时跳过, 避免递归
  if (primaryOemNo3Changing) return
  // 跳过初次赋值 (load 时从空 → 默认值) 或值未变化
  if (newVal === oldVal) return
  // 跳过从空到非空的首次设置 (load 场景)
  if (!oldVal) return
  const existingPrimary = images.value[1]
  // 已有主图且切换后的 OEM 3 与现有主图 OEM 3 不同 → 提示
  if (existingPrimary && existingPrimary.oemNo3 && existingPrimary.oemNo3 !== newVal) {
    try {
      await ElMessageBox.confirm(
        t('admin.productformview.confirm.oem3_switch_body', { oem3: existingPrimary.oemNo3 }),
        t('admin.productformview.confirm.oem3_switch_title'),
        {
          confirmButtonText: t('admin.productformview.confirm.continue_switch'),
          cancelButtonText: t('common.cancel'),
          type: 'warning'
        }
      )
      // 用户确认: 保留新选择, 提示需重新上传
      ElMessage.info(t('admin.productformview.success.oem3_switched'))
    } catch {
      // 用户取消: 回退到旧值 (用 flag 跳过递归 watch)
      primaryOemNo3Changing = true
      selectedOemNo3ForPrimary.value = oldVal
      // nextTick 后解除 flag, 确保 watch 已完成触发周期
      await nextTick()
      primaryOemNo3Changing = false
    }
  }
})

// ===== P5.1: 包装/母箱体积自动计算 =====
//   L * W * H / 1e9 m³ (mm → m → m³)
//   任一为空 → null (不显示)
//   后端 AdminProductService.DeriveVolume 是兜底, 这里只做实时预览
function computeVolumeM3(l: number | null | undefined, w: number | null | undefined, h: number | null | undefined): number | null {
  if (l == null || w == null || h == null) return null
  if (l <= 0 || w <= 0 || h <= 0) return null
  // 精度保留 6 位小数, 后端 decimal(18,6) 一致
  return Math.round((l * w * h) / 1_000_000) / 1_000_000
}

const cartonVolume = computed(() => computeVolumeM3(form.cartonLengthMm, form.cartonWidthMm, form.cartonHeightMm))
const masterBoxVolume = computed(() => computeVolumeM3(form.masterBoxLengthMm, form.masterBoxWidthMm, form.masterBoxHeightMm))

const cartonVolumeText = computed(() => cartonVolume.value == null ? '' : cartonVolume.value.toFixed(6))
const masterBoxVolumeText = computed(() => masterBoxVolume.value == null ? '' : masterBoxVolume.value.toFixed(6))

// 监听 L/W/H 变化, 同步到 form.volumePerCartonM3 (避免只读 el-input 提交时空字段)
watch(cartonVolume, (v) => {
  form.volumePerCartonM3 = v == null ? null : v
})

async function load() {
  if (!isEdit.value) {
    if (props.initialOem) {
      imageAnchor.value = props.initialOem.trim()
      form.oemNo1 = props.initialOem.trim()
      form.oem2 = props.initialOem
      form.crossReferences = [withUid({ oemBrand: '', oemNo3: props.initialOem, productName1: '' })]
    }
    // 🔧 fix(审查): 新增模式无 GET 数据, 直接启动自动保存
    //   WHY 之前 return 提前退出, load 尾部的 draft.startAutoSave() 永远执行不到 → 新增草稿失效
    //   startAutoSave 幂等 (内部 stopWatch 判重), 重复调用安全
    draft.startAutoSave()
    return
  }
  // V24-F101 (P2-2, 规则 8): 编辑模式加载失败时显示 error UI + 重试, 不再静默吞
  loadError.value = null
  loading.value = true
  // 🔧 fix(2026-08-22 走查 P3-1): 无效 id (非数字/<=0) 不发 API, 直接报"产品不存在"
  if (productId.value == null) {
    loadError.value = t('admin.productformview.string.product_not_found')
    loading.value = false
    return
  }
  try {
    const p = await adminProductApi.get(productId.value)
    imageAnchor.value = p.oemNoDisplay?.trim() || p.mr1?.trim() || ''
    Object.assign(form, {
      productName1: p.productName1,
      productName2: p.productName2,
      type: p.type,
      mr1: p.mr1,
      oemNo1: p.oemNoDisplay || '',
      oem2: p.oem2,
      isPublished: p.isPublished,
      remark: p.remark,
      d1Mm: p.d1Mm, d2Mm: p.d2Mm, d3Mm: p.d3Mm, d4Mm: p.d4Mm,
      h1Mm: p.h1Mm, h2Mm: p.h2Mm, h3Mm: p.h3Mm, h4Mm: p.h4Mm,
      d7Thread: p.d7Thread, d8Thread: p.d8Thread,
      noCheckValves: p.noCheckValves, noBypassValves: p.noBypassValves,
      noCheckValvesRaw: p.noCheckValvesRaw, noBypassValvesRaw: p.noBypassValvesRaw,
      media: p.media, mediaModel: p.mediaModel,
      bypassValveLr: p.bypassValveLr, bypassValveHr: p.bypassValveHr,
      efficiency1: p.efficiency1, efficiency2: p.efficiency2,
      bypassPressure: p.bypassPressure, collapsePressureBar: p.collapsePressureBar,
      bypassValveLrRaw: p.bypassValveLrRaw, bypassValveHrRaw: p.bypassValveHrRaw,
      bypassPressureRaw: p.bypassPressureRaw, collapsePressureBarRaw: p.collapsePressureBarRaw,
      sealingMaterial: p.sealingMaterial, tempRange: p.tempRange,
      qtyPerCarton: p.qtyPerCarton, weightKgs: p.weightKgs,
      cartonLengthMm: p.cartonLengthMm, cartonWidthMm: p.cartonWidthMm, cartonHeightMm: p.cartonHeightMm,
      masterBoxQty: p.masterBoxQty, masterBoxWeightKgs: p.masterBoxWeightKgs,
      masterBoxLengthMm: p.masterBoxLengthMm, masterBoxWidthMm: p.masterBoxWidthMm, masterBoxHeightMm: p.masterBoxHeightMm
    })
    form.crossReferences = p.crossReferences.map((x) => withUid(x))
    // V24-F105: 去重机型适配列表 (同一 product 下相同 brand+model 只保留一条)
    //   WHY: 历史数据可能存在重复, 且前端表单展示重复行会让用户困惑
    const seenMachineApps = new Set<string>()
    const dedupedApps: any[] = []
    for (const m of p.machineApplications) {
      const key = `${m.machineBrand || ''}|${m.machineModel || ''}`
      if (!seenMachineApps.has(key)) {
        seenMachineApps.add(key)
        dedupedApps.push(withUid(m))
      }
    }
    form.machineApplications = dedupedApps
    // V2 Task 3.3.1: images 改为 Record<slot, img> 结构 (主图 slot=1, 详情图 slot=2-6)
    images.value = {}
    if (Array.isArray(p.images)) {
      for (const img of p.images) {
        if (img && img.slot) {
          images.value[img.slot] = {
            slot: img.slot,
            imageKey: img.imageKey,
            imageUrl: img.imageUrl,
            oemNo3: (img as any).oemNo3 ?? null,
            imageRole: (img as any).imageRole ?? (img.slot === 1 ? 'primary' : 'detail')
          }
        }
      }
    }
    // V2: 默认选中第一个上架 OEM 3 作为主图关联
    selectedOemNo3ForPrimary.value = form.crossReferences.find((x: any) => x.oemNo3)?.oemNo3 || ''
    // E2E BD.3 修复 v2: 保存 GET 时的 RowVersion (xmin), PUT 时带回实现乐观锁
    rowVersion.value = p.rowVersion ?? 0
  } catch (e: any) {
    // V24-F101 (P2-2, 规则 8): 加载失败时记录 error, 让模板显示 el-result + 重试按钮
    //   WHY 不静默吞: 之前 catch 块为空, 加载失败用户看到空表单, 提交时才发现, 体验差
    loadError.value = e?.response?.data?.message || e?.message || t('admin.productformview.error.load_failed')
  } finally {
    loading.value = false
  }
    // V24-F48: load 完成后启动自动保存 (避免 GET 期间 Object.assign 触发 watch 写脏数据)
  //   WHY 在 finally 之后: 无论 GET 成功或失败, 都启动 watch (新增模式 GET 不触发, 直接启动)
  draft.startAutoSave()
}

async function save() {
  // 提交前触发 el-form validate；MR.1 可为空，填写时校验格式
  //   WHY: rules trigger='blur' 在用户未离开输入框直接点保存时不触发, 需显式 validate
  if (formRef.value) {
    try {
      await formRef.value.validate()
    } catch {
      ElMessage.error(t('admin.productformview.error.validation_failed'))
      return
    }
  }
  saving.value = true
  try {
    // V24-F59: 剥离客户端 _uid 字段, 不提交后端
    //   _uid 仅用于 v-for key, 后端 XrefInput/MachineAppInput 不识别此字段
    const stripUid = (arr: any[]) => arr.map(({ _uid, ...rest }) => rest)
    // 交叉引用两列在数据库为 NOT NULL；客户常只填基础信息，跳过未填完的空草稿行避免 23502。
    const validXrefs = stripUid(form.crossReferences).filter(
      (x) => Boolean(String(x.oemBrand ?? '').trim() && String(x.oemNo3 ?? '').trim())
    )
    const payload = {
      ...form,
      // 嵌入快捷添加时界面只显示「OEM 2 (必填)」，主锚点 OEM NO 1 以界面可见值为准，
      // 否则客户在弹窗里改正编号后仍按原始粘贴值落库。
      ...(props.embedded ? { oemNo1: form.oem2 } : {}),
      crossReferences: validXrefs,
      machineApplications: stripUid(form.machineApplications)
    }
    if (isEdit.value) {
      // E2E BD.3 修复 v2: 带回 GET 时的 RowVersion, 后端用此值检测并发冲突
      // 🔧 fix(2026-08-22 P3-1): productId 类型 number|null, 此处 isEdit + 已过 load 校验, 非空断言
      await adminProductApi.update(productId.value!, { ...payload, rowVersion: rowVersion.value }, 'admin')
      ElMessage.success(t('admin.productformview.success.saved'))
    } else {
      // 快捷添加（嵌入产品管理批量结果）必须写入正式目录 catalog：
      // 主列表/批量查询/公开搜索都读 catalog.oem_products，旧接口只写 legacy products 会导致保存后仍不可见。
      const created = props.embedded
        ? await oemCatalogApi.create(payload, 'admin')
        : await adminProductApi.create(payload, 'admin')
      const anchor = created.oemNoDisplay?.trim() || form.oem2?.trim() || created.mr1?.trim() || ''
      if (anchor && pendingPrimaryFile.value && selectedOemNo3ForPrimary.value) {
        if (props.embedded) await oemCatalogApi.uploadImage(anchor, 1, pendingPrimaryFile.value)
        else await imageApi.uploadPrimary(anchor, selectedOemNo3ForPrimary.value, pendingPrimaryFile.value)
      }
      for (const [slot, file] of Object.entries(pendingDetailFiles.value)) {
        if (!anchor) continue
        if (props.embedded) await oemCatalogApi.uploadImage(anchor, Number(slot), file)
        else await imageApi.uploadDetail(anchor, Number(slot), file)
      }
      ElMessage.success(t('admin.productformview.success.created'))
    }
    // V24-F48: 保存成功后清理草稿 (避免下次进入表单时提示恢复旧数据)
    draft.clear()
    if (props.embedded) emit('saved')
    else router.push('/admin/products')
  } catch (e: any) {
    // P0-1.3: 识别 409 (产品已存在), 给出用户友好提示
    //   后端并发场景下 AnyAsync 检查与 SaveChangesAsync 之间有 TOCTOU 窗口,
    //   第二个请求触发 23505 唯一约束冲突, 端点映射为 409 Conflict
    //   拦截器已展示后端原始 title/detail, 这里补充更友好的行动指引
    if (e?.response?.status === 409 || e?.problem?.status === 409) {
      // E2E BD.3 修复: 区分两种 409 — OEM 重复 vs 乐观锁冲突 (数据已被他人修改)
      //   后端 ProblemDetails.title 区分: "产品已存在" / "数据已被修改"
      const title = e?.response?.data?.title || e?.problem?.title || ''
      const detail = e?.response?.data?.detail || e?.problem?.detail || ''
      if (title.includes(t('admin.productformview.string.by_modify')) || detail.includes(t('admin.productformview.string.by_user_modify')) || detail.includes('lost update')) {
        ElMessage.error(t('admin.productformview.error.data_has_been_modified_by'))
        // V24-F48: 乐观锁冲突时检查是否有本地草稿, 弹窗询问是否恢复
        //   WHY: 用户可能填写了大量字段, 冲突后页面会 reload 丢失数据, 草稿可恢复
        if (draft.hasDraft()) {
          try {
            await ElMessageBox.confirm(
              t('admin.productformview.string.draft_confirm_body'),
              t('admin.productformview.string.conflict_recover_title'),
              {
                confirmButtonText: t('admin.productformview.string.restore_draft'),
                cancelButtonText: t('admin.productformview.string.discard_draft'),
                type: 'warning'
              }
            )
            // 用户点击"恢复草稿": 加载草稿到表单
            const draftData = draft.load()
            if (draftData) {
              Object.assign(form, draftData)
              ElMessage.success(t('admin.productformview.success.draft_restored'))
            }
          } catch {
            // 用户点击"放弃草稿": 清理草稿, 加载服务器最新数据
            draft.clear()
            ElMessage.info(t('admin.productformview.success.draft_discarded'))
            // 自动重新加载最新数据, 避免用户手动刷新
            // P2-7 修复 v2: 保存 timer 引用, 卸载时清理, 避免用户导航离开后意外 reload
            if (reloadTimer !== null) clearTimeout(reloadTimer)
            reloadTimer = setTimeout(() => window.location.reload(), 1500)
          }
        } else {
          // 无草稿: 直接 reload 加载最新数据
          if (reloadTimer !== null) clearTimeout(reloadTimer)
          reloadTimer = setTimeout(() => window.location.reload(), 1500)
        }
      } else {
        ElMessage.error(t('admin.productformview.error.product_already_exists_please'))
      }
    }
  } finally {
    saving.value = false
  }
}

function addXref() {
  form.crossReferences.push(newXrefRow())
}
function removeXref(idx: number) {
  form.crossReferences.splice(idx, 1)
}
function addApp() {
  form.machineApplications.push(newAppRow())
}
function removeApp(idx: number) {
  form.machineApplications.splice(idx, 1)
}

// Day 10: P1.3 OEM 品牌 typeahead
//   el-autocomplete 调用约定: 返回 Promise<Array<{value, [任意字段]}>>
//   - 我们用 { brand } 作为 value, 因为 v-model 直接绑 oemBrand 字符串
//   - 后端 typeahead 已按 sort_order 排, 取前 20 条
//   - 字典为空时返回 [], el-autocomplete 自动降级为自由输入
async function queryOemBrands(q: string, cb: (items: { value: string; brand: string }[]) => void) {
  try {
    const { items } = await dictApi.oemBrands.typeahead(q || '', 20)
    // 转成 el-autocomplete 期望的 { value } 格式
    const mapped = items.map((it) => ({ value: it.brand, brand: it.brand }))
    cb(mapped)
  } catch {
    cb([])
  }
}

// Day 10+ P2.2: 7 分区 typeahead (复用 queryOemBrands 模板, 适配单/多字段字典)
//   - 单字段字典: ProductName1, ProductName2, Type, OemNo3
//   - 多字段字典: Media (2 字段), Machine (3 字段), Engine (2 字段)
async function queryProductName1(q: string, cb: (items: { value: string }[]) => void) {
  try {
    const { items } = await dictApi.productName1s.typeahead(q || '', 20)
    cb(items.map((it) => ({ value: it.productName1 })))
  } catch { cb([]) }
}
async function queryProductName2(q: string, cb: (items: { value: string }[]) => void) {
  try {
    const { items } = await dictApi.productName2s.typeahead(q || '', 20)
    cb(items.map((it) => ({ value: it.productName2 })))
  } catch { cb([]) }
}
async function queryType(q: string, cb: (items: { value: string }[]) => void) {
  try {
    const { items } = await dictApi.types.typeahead(q || '', 20)
    cb(items.map((it) => ({ value: it.type })))
  } catch { cb([]) }
}
async function queryOemNo3(q: string, cb: (items: { value: string }[]) => void) {
  try {
    const { items } = await dictApi.oemNo3s.typeahead(q || '', 20)
    cb(items.map((it) => ({ value: it.oemNo3 })))
  } catch { cb([]) }
}
// Media: 显示 "name (model)" 让用户看清完整项
async function queryMedia(q: string, cb: (items: { value: string; mediaName: string; mediaModel: string | null }[]) => void) {
  try {
    const { items } = await dictApi.medias.typeahead(q || '', 20)
    cb(items.map((it) => ({
      value: it.mediaModel ? `${it.mediaName} (${it.mediaModel})` : it.mediaName,
      mediaName: it.mediaName,
      mediaModel: it.mediaModel
    })))
  } catch { cb([]) }
}
// Machine: 显示 "brand / model / name"
async function queryMachineBrand(q: string, cb: (items: { value: string; machineBrand: string }[]) => void) {
  try {
    const { items } = await dictApi.machines.typeahead(q || '', 20)
    cb(items.map((it) => ({ value: it.machineBrand, machineBrand: it.machineBrand })))
  } catch { cb([]) }
}
async function queryMachineModel(q: string, cb: (items: { value: string; machineModel: string | null }[]) => void) {
  try {
    const { items } = await dictApi.machines.typeahead(q || '', 20)
    cb(items.map((it) => ({ value: it.machineModel || '', machineModel: it.machineModel })))
  } catch { cb([]) }
}
async function queryEngineBrand(q: string, cb: (items: { value: string; engineBrand: string }[]) => void) {
  try {
    const { items } = await dictApi.engines.typeahead(q || '', 20)
    cb(items.map((it) => ({ value: it.engineBrand, engineBrand: it.engineBrand })))
  } catch { cb([]) }
}
async function queryEngineType(q: string, cb: (items: { value: string; engineType: string | null }[]) => void) {
  try {
    const { items } = await dictApi.engines.typeahead(q || '', 20)
    cb(items.map((it) => ({ value: it.engineType || '', engineType: it.engineType })))
  } catch { cb([]) }
}

// V2 Task 3.3.2: 上传主图 (slot=1, 需选 OEM 3)
async function uploadPrimaryImage(e: Event) {
  const input = e.target as HTMLInputElement
  const file = input.files?.[0]
  if (!file) return
  if (!isEdit.value) {
    pendingPrimaryFile.value = file
    pendingPrimaryPreview.value = URL.createObjectURL(file)
    ElMessage.success(t('admin.productformview.success.main_image_staged'))
    return
  }
  if (!productAnchor.value) {
    ElMessage.error(t('admin.productformview.error.oem_no1_missing'))
    return
  }
  if (!selectedOemNo3ForPrimary.value) {
    ElMessage.error(t('admin.productformview.warning.select_oem3_first'))
    return
  }
  if (uploading.value) return
  uploading.value = true
  // 改进 3.1: 进度条 state 初始化
  uploadingSlot.value = 'primary'
  uploadProgress.value = 0
  try {
    const r = await imageApi.uploadPrimary(productAnchor.value, selectedOemNo3ForPrimary.value, file, (p) => {
      uploadProgress.value = p
    })
    ElMessage.success(t('admin.productformview.success.main_image_uploaded'))
    images.value[1] = { slot: 1, imageKey: r.imageKey, imageUrl: r.imageUrl, oemNo3: r.oemNo3, imageRole: 'primary' }
  } catch {
    // 已被拦截器
  } finally {
    uploading.value = false
    uploadingSlot.value = ''
    uploadProgress.value = 0
  }
  input.value = ''
}

// V2 Task 3.3.2: 上传详情图 (slot 2-6, 按 MR.1 命名)
async function uploadDetailImage(slot: number, e: Event) {
  // V2 Task 3.3.2: 前端校验 slot 必须 2-6
  if (slot < 2 || slot > 6 || !Number.isInteger(slot)) {
    ElMessage.error(t('admin.productformview.error.slot_out_of_range', { slot }))
    return
  }
  const input = e.target as HTMLInputElement
  const file = input.files?.[0]
  if (!file) return
  if (!isEdit.value) {
    pendingDetailFiles.value[slot] = file
    pendingDetailPreviews.value[slot] = URL.createObjectURL(file)
    ElMessage.success(t('admin.productformview.success.detail_image_staged', { slot }))
    return
  }
  if (!productAnchor.value) {
    ElMessage.error(t('admin.productformview.error.oem_no1_missing'))
    return
  }
  if (uploading.value) return
  uploading.value = true
  // 改进 3.1: 进度条 state 初始化
  uploadingSlot.value = `detail-${slot}`
  uploadProgress.value = 0
  try {
    const r = await imageApi.uploadDetail(productAnchor.value, slot, file, (p) => {
      uploadProgress.value = p
    })
    ElMessage.success(t('admin.productformview.string.slot_slot_uploaded', { slot }))
    images.value[slot] = { slot, imageKey: r.imageKey, imageUrl: r.imageUrl, oemNo3: null, imageRole: 'detail' }
  } catch {
    // 已被拦截器
  } finally {
    uploading.value = false
    uploadingSlot.value = ''
    uploadProgress.value = 0
  }
  input.value = ''
}

// V2: 删除主图
async function removePrimaryImage() {
  if (removing.value) return
  if (!productAnchor.value) return
  removing.value = true
  try {
    await imageApi.remove(productAnchor.value, 'primary', 1)
    delete images.value[1]
    ElMessage.success(t('admin.productformview.success.main_image_deleted'))
  } catch {
    // 已被拦截器
  } finally {
    removing.value = false
  }
}

// V2: 删除详情图
async function removeDetailImage(slot: number) {
  if (slot < 2 || slot > 6) return
  if (removing.value) return
  if (!productAnchor.value) return
  removing.value = true
  try {
    await imageApi.remove(productAnchor.value, 'detail', slot)
    delete images.value[slot]
    ElMessage.success(t('admin.productformview.string.slot_slot_deleted', { slot }))
  } catch {
    // 已被拦截器
  } finally {
    removing.value = false
  }
}

// V2(2026-08-24): 切换图片尺寸标注开关 (不重传文件, 详情页据此渲染尺寸线)
async function toggleDimension(slot: number, imageRole: 'primary' | 'detail', show: boolean) {
  if (!productAnchor.value) return
  try {
    const r = await imageApi.setDimension(productAnchor.value, imageRole, slot, !!show)
    if (images.value[slot]) images.value[slot].showDimension = !!r.showDimension
    ElMessage.success(show ? t('admin.productformview.success.dim_line_on') : t('admin.productformview.success.dim_line_off'))
  } catch {
    // 已被拦截器
  }
}

function isAppRowDirty(m: any): boolean {
  // Day 9.4: 车型行只要填了一个字段就算 dirty, 必填 brand/model
  return !!(m.machineBrand?.trim() || m.machineModel?.trim() || m.modelName?.trim() || m.engineBrand?.trim() || m.engineType?.trim())
}

onMounted(load)

// P2-7 修复 v2: 组件卸载时清理 reloadTimer, 避免用户导航离开后意外 reload
onBeforeUnmount(() => {
  if (reloadTimer !== null) {
    clearTimeout(reloadTimer)
    reloadTimer = null
  }
  // V24-F48: 停止草稿自动保存 (清理 watch + debounce timer, 避免内存泄漏)
  draft.stopAutoSave()
})
</script>

<template>
  <div class="p-3 w-full" v-loading="loading" data-testid="full-product-form">
    <div class="flex items-center gap-2 mb-3">
      <el-button v-if="!props.embedded" @click="router.back()" size="small">{{ t('common.back') }}</el-button>
      <el-button v-else @click="emit('cancel')" size="small">{{ t('common.cancel') }}</el-button>
      <h1 class="text-lg font-medium">{{ props.embedded ? t('admin.productformview.string.full_product_info') : (isEdit ? (productId == null ? t('admin.productformview.string.product_not_found') : t('admin.productformview.string.edit_product_id', { id: productId })) : t('admin.productformview.templatetext.add_product')) }}</h1>
      <div class="flex-1" />
      <el-button type="primary" @click="save" :loading="saving">{{ t('common.save') }}</el-button>
    </div>

    <!-- V24-F101 (P2-2, 规则 8): 编辑模式加载失败时显示 error UI + 重试, 不显示空表单 -->
    <el-result
      v-if="loadError"
      icon="error"
      :title="loadError"
      :sub-title="t('admin.productformview.string.load_failed_subtitle')"
    >
      <template #extra>
        <el-button type="primary" @click="load" :loading="loading">{{ t('common.retry') }}</el-button>
        <el-button @click="router.back()">{{ t('admin.productformview.string.back_to_list') }}</el-button>
      </template>
    </el-result>

    <el-form v-else ref="formRef" :model="form" label-position="top" label-width="100px" size="small">
      <el-tabs v-model="activeTab" tab-position="left" class="w-full form-tabs">
        <!-- 分区 1: 基础信息 -->
        <el-tab-pane :label="t('admin.productformview.title.basic_info')" name="1">
          <div class="grid grid-cols-2 gap-x-6 gap-y-1">
            <!-- P2.2: productName1/2/type 全部 typeahead -->
            <el-form-item :label="t('common.action.product_name_1')">
              <el-autocomplete v-model="form.productName1" :fetch-suggestions="queryProductName1"
                :placeholder="t('common.field.input_autocomplete')" clearable size="small" :trigger-on-focus="true" :debounce="200" />
            </el-form-item>
            <el-form-item :label="t('common.action.product_name_2')">
              <el-autocomplete v-model="form.productName2" :fetch-suggestions="queryProductName2"
                :placeholder="t('common.field.input_autocomplete')" clearable size="small" :trigger-on-focus="true" :debounce="200" />
            </el-form-item>
            <el-form-item :label="t('common.action.type')">
              <el-autocomplete v-model="form.type" :fetch-suggestions="queryType"
                placeholder="hydraulic/air/fuel/oil/cabin/separator/breather/process/accessory/others" clearable size="small" :trigger-on-focus="true" :debounce="200" />
            </el-form-item>
            <!-- V2 Task 1.1: MR.1 输入校验 (与后端 AdminProductService.ValidateForm 对齐)
                 - maxlength=10: 防止超长 (后端 PG 22001 + ArgumentException 双兜底)
                 - pattern=[A-Za-z0-9]{1,10}: 前端拦截非法字符, 与后端正则 ^[A-Za-z0-9]{1,10}$ 一致
                 - MR.1 暂为可选；填写时按 1-10 位字母+数字校验 -->
            <el-form-item label="MR.1" prop="mr1" :rules="mr1Rules">
              <el-input
                v-model="form.mr1"
                maxlength="10"
                pattern="[A-Za-z0-9]{1,10}"
                :disabled="embedded && !isEdit"
                :placeholder="embedded && !isEdit ? t('admin.productformview.mr1_pending') : t('admin.productformview.mr1_optional')"
                show-word-limit
              />
            </el-form-item>
            <el-form-item :label="t('admin.productformview.label.oem_required')"><el-input v-model="form.oem2" /></el-form-item>
            <el-form-item :label="t('common.field.publish')">
              <el-switch v-model="form.isPublished" />
            </el-form-item>
            <el-form-item :label="t('admin.productformview.label.remark')" class="col-span-2">
              <el-input v-model="form.remark" type="textarea" :rows="2" />
            </el-form-item>
          </div>
        </el-tab-pane>

        <!-- 分区 2: 交叉引用 -->
        <el-tab-pane :label="t('admin.productformview.string.cross_reference_count', { count: form.crossReferences.length })" name="2">
          <div v-for="(x, i) in form.crossReferences" :key="x._uid" class="flex gap-2 mb-2">
            <!-- Day 10: P1.3 自动补全 — 字典为空时降级为自由输入 -->
            <el-autocomplete
              v-model="x.oemBrand"
              :fetch-suggestions="queryOemBrands"
              :placeholder="t('admin.productformview.placeholder.brand_input_auto')"
              style="width: 200px"
              clearable
              size="small"
              :trigger-on-focus="true"
              :debounce="200"
            >
              <template #default="{ item }">
                <span>{{ item.brand }}</span>
              </template>
            </el-autocomplete>
            <!-- P2.2: OEM 3 typeahead -->
            <el-autocomplete v-model="x.oemNo3" :fetch-suggestions="queryOemNo3"
              :placeholder="t('admin.productformview.placeholder.oem_input_auto')" style="width: 240px" clearable size="small"
              :trigger-on-focus="true" :debounce="200" />
            <el-input v-model="x.productName1" :placeholder="t('common.field.product_name')" size="small" />
            <el-button text type="danger" @click="removeXref(i)">{{ t('common.delete') }}</el-button>
          </div>
          <el-button @click="addXref" size="small">{{ t('admin.productformview.string.add_xref') }}</el-button>
        </el-tab-pane>

        <!-- 分区 3: 尺寸 -->
        <el-tab-pane :label="t('admin.productformview.title.dimensions_mm')" name="3">
          <div class="grid grid-cols-4 gap-x-6 gap-y-1">
            <el-form-item label="D1"><el-input-number v-model="form.d1Mm" :min="0" :precision="2" /></el-form-item>
            <el-form-item label="D2"><el-input-number v-model="form.d2Mm" :min="0" :precision="2" /></el-form-item>
            <el-form-item label="D3"><el-input-number v-model="form.d3Mm" :min="0" :precision="2" /></el-form-item>
            <el-form-item label="D4"><el-input-number v-model="form.d4Mm" :min="0" :precision="2" /></el-form-item>
            <el-form-item label="H1"><el-input-number v-model="form.h1Mm" :min="0" :precision="2" /></el-form-item>
            <el-form-item label="H2"><el-input-number v-model="form.h2Mm" :min="0" :precision="2" /></el-form-item>
            <el-form-item label="H3"><el-input-number v-model="form.h3Mm" :min="0" :precision="2" /></el-form-item>
            <el-form-item label="H4"><el-input-number v-model="form.h4Mm" :min="0" :precision="2" /></el-form-item>
            <el-form-item :label="t('common.field.d7_thread')"><el-input v-model="form.d7Thread" /></el-form-item>
            <el-form-item :label="t('common.field.d8_thread')"><el-input v-model="form.d8Thread" /></el-form-item>
            <el-form-item :label="t('common.field.check_valve_count')"><el-input v-model="form.noCheckValvesRaw" :placeholder="t('admin.productformview.raw_hint_ratio')" /></el-form-item>
            <el-form-item :label="t('common.field.bypass_valve_count')"><el-input v-model="form.noBypassValvesRaw" :placeholder="t('admin.productformview.raw_hint_na')" /></el-form-item>
          </div>
        </el-tab-pane>

        <!-- 分区 5: 性能 -->
        <el-tab-pane :label="$t('common.field.performance')" name="5">
          <div class="grid grid-cols-2 gap-x-6 gap-y-1">
            <!-- P2.2: Media 字段 typeahead (2 字段) -->
            <el-form-item label="Media">
              <el-autocomplete v-model="form.media" :fetch-suggestions="queryMedia"
                :placeholder="t('admin.productformview.placeholder.input_auto_name_model')" clearable size="small"
                :trigger-on-focus="true" :debounce="200" value-key="value" />
            </el-form-item>
            <el-form-item label="MediaModel"><el-input v-model="form.mediaModel" /></el-form-item>
            <el-form-item :label="t('common.field.efficiency_1')"><el-input v-model="form.efficiency1" /></el-form-item>
            <el-form-item :label="t('common.field.efficiency_2')"><el-input v-model="form.efficiency2" /></el-form-item>
            <el-form-item :label="t('admin.productformview.label.bypass_valve_lr')"><el-input v-model="form.bypassValveLrRaw" :placeholder="t('admin.productformview.raw_hint_bar')" /></el-form-item>
            <el-form-item :label="t('admin.productformview.label.bypass_valve_hr')"><el-input v-model="form.bypassValveHrRaw" :placeholder="t('admin.productformview.raw_hint_bar')" /></el-form-item>
            <el-form-item :label="t('common.field.bypass_pressure')"><el-input v-model="form.bypassPressureRaw" :placeholder="t('admin.productformview.raw_hint_bar')" /></el-form-item>
            <el-form-item :label="t('admin.productformview.label.collapse_pressure_bar')"><el-input v-model="form.collapsePressureBarRaw" :placeholder="t('admin.productformview.raw_hint_bar')" /></el-form-item>
            <el-form-item :label="t('common.action.seal_material')"><el-input v-model="form.sealingMaterial" /></el-form-item>
            <el-form-item :label="t('common.field.temperature_range')"><el-input v-model="form.tempRange" /></el-form-item>
          </div>
        </el-tab-pane>

        <!-- 分区 6: 包装 -->
        <el-tab-pane :label="$t('common.field.packaging')" name="6">
          <div class="grid grid-cols-4 gap-x-6 gap-y-1">
            <el-form-item :label="t('common.action.carton_per_pcs')">
              <el-input-number v-model="form.qtyPerCarton" :min="0" />
              <FieldHelpPopover field-key="qtyPerCarton" />
            </el-form-item>
            <el-form-item :label="t('common.field.weight_kg')">
              <el-input-number v-model="form.weightKgs" :min="0" :precision="3" />
              <FieldHelpPopover field-key="weightKgs" />
            </el-form-item>
            <el-form-item :label="t('common.field.carton_length_mm')">
              <el-input-number v-model="form.cartonLengthMm" :min="0" :precision="2" />
              <FieldHelpPopover field-key="cartonLengthMm" />
            </el-form-item>
            <el-form-item :label="t('common.field.carton_width_mm')">
              <el-input-number v-model="form.cartonWidthMm" :min="0" :precision="2" />
              <FieldHelpPopover field-key="cartonWidthMm" />
            </el-form-item>
            <el-form-item :label="t('common.field.carton_height_mm')">
              <el-input-number v-model="form.cartonHeightMm" :min="0" :precision="2" />
              <FieldHelpPopover field-key="cartonHeightMm" />
            </el-form-item>
            <!-- P5.1: 体积自动计算 (L*W*H/1e9 m³), 后端 DeriveVolume 兜底 -->
            <el-form-item :label="t('common.field.carton_volume_m3')">
              <el-input
                :model-value="cartonVolumeText"
                readonly
                :placeholder="t('common.field.auto_calculated')"
                class="!w-32"
              >
                <template #append>{{ t('common.readonly') }}</template>
              </el-input>
              <FieldHelpPopover field-key="volumePerCartonM3" />
            </el-form-item>
            <el-form-item :label="t('admin.productformview.label.master_box_qty')">
              <el-input-number v-model="form.masterBoxQty" :min="0" />
              <FieldHelpPopover field-key="masterBoxQty" />
            </el-form-item>
            <el-form-item :label="t('admin.productformview.label.master_carton_kg')">
              <el-input-number v-model="form.masterBoxWeightKgs" :min="0" :precision="3" />
              <FieldHelpPopover field-key="masterBoxWeightKgs" />
            </el-form-item>
            <el-form-item :label="t('admin.productformview.label.master_carton_length_mm')">
              <el-input-number v-model="form.masterBoxLengthMm" :min="0" :precision="2" />
              <FieldHelpPopover field-key="masterBoxLengthMm" />
            </el-form-item>
            <el-form-item :label="t('admin.productformview.label.master_carton_width_mm')">
              <el-input-number v-model="form.masterBoxWidthMm" :min="0" :precision="2" />
              <FieldHelpPopover field-key="masterBoxWidthMm" />
            </el-form-item>
            <el-form-item :label="t('admin.productformview.label.master_carton_height_mm')">
              <el-input-number v-model="form.masterBoxHeightMm" :min="0" :precision="2" />
              <FieldHelpPopover field-key="masterBoxHeightMm" />
            </el-form-item>
            <el-form-item :label="t('admin.productformview.label.master_box_volume_m')">
              <el-input
                :model-value="masterBoxVolumeText"
                readonly
                :placeholder="t('common.field.auto_calculated')"
                class="!w-32"
              >
                <template #append>{{ t('common.readonly') }}</template>
              </el-input>
            </el-form-item>
          </div>
        </el-tab-pane>

        <!-- 分区 7: 车型 (P2.2: machine/engine 字段全部 typeahead) -->
        <el-tab-pane :label="t('admin.productformview.string.machine_applications_count', { count: form.machineApplications.length })" name="7">
          <div v-for="(m, i) in form.machineApplications" :key="m._uid" class="grid grid-cols-5 gap-2 mb-2">
            <!-- 机型品牌: typeahead -->
            <el-autocomplete v-model="m.machineBrand" :fetch-suggestions="queryMachineBrand"
              :placeholder="t('admin.productformview.placeholder.brand_required')" size="small" clearable :trigger-on-focus="true" :debounce="200"
              :class="{ 'app-required': isAppRowDirty(m) && !m.machineBrand?.trim() }" />
            <!-- 机型型号: typeahead (与 brand 联动共享查询) -->
            <el-autocomplete v-model="m.machineModel" :fetch-suggestions="queryMachineModel"
              :placeholder="t('admin.productformview.placeholder.model_required')" size="small" clearable :trigger-on-focus="true" :debounce="200"
              :class="{ 'app-required': isAppRowDirty(m) && !m.machineModel?.trim() }" />
            <el-input v-model="m.modelName" :placeholder="t('common.action.name')" size="small" />
            <!-- 发动机品牌: typeahead -->
            <el-autocomplete v-model="m.engineBrand" :fetch-suggestions="queryEngineBrand"
              :placeholder="t('common.field.engine_brand')" size="small" clearable :trigger-on-focus="true" :debounce="200" />
            <div class="flex gap-1">
              <!-- 发动机型号: typeahead -->
              <el-autocomplete v-model="m.engineType" :fetch-suggestions="queryEngineType"
                :placeholder="t('admin.productformview.placeholder.engine_model')" size="small" clearable :trigger-on-focus="true" :debounce="200" />
              <el-button text type="danger" @click="removeApp(i)">×</el-button>
            </div>
          </div>
          <el-button @click="addApp" size="small">{{ t('admin.productformview.string.add_machine_app') }}</el-button>
        </el-tab-pane>

        <!-- 图片分区：新建时展示，保存产品后即可使用 OEM NO 1 上传 -->
        <el-tab-pane :label="t('admin.productformview.title.image')" name="8">
          <!-- 主图区: 按 OEM 3 命名, slot=1, 同 OEM 3 仅 1 张 -->
          <div class="mb-4 hairline p-3">
            <div class="text-sm font-medium mb-2">{{ t('admin.productformview.main_image_title') }}</div>
            <div class="flex items-center gap-2 mb-2">
              <span class="text-xs text-muted">{{ t('admin.productformview.linked_oem3') }}</span>
              <el-select
                v-model="selectedOemNo3ForPrimary"
                :placeholder="t('admin.productformview.select_oem3')"
                size="small"
                style="width: 240px"
                filterable
              >
                <el-option
                  v-for="x in form.crossReferences.filter((x: any) => x.oemNo3)"
                  :key="x.oemNo3"
                  :label="`${x.oemBrand || ''} - ${x.oemNo3}`"
                  :value="x.oemNo3"
                />
              </el-select>
            </div>
            <div v-if="images[1] || pendingPrimaryPreview" class="mb-2">
              <img :src="images[1]?.imageUrl || pendingPrimaryPreview" class="w-full h-32 object-contain bg-[var(--color-bg-hover)]" />
              <div class="text-xs text-muted mt-1">OEM 3: {{ images[1]?.oemNo3 || selectedOemNo3ForPrimary || '-' }}</div>
              <!-- V2(2026-08-24): 主图尺寸标注开关 — 开启后详情页在该图上叠加 D1 x H1 标注线 -->
              <div class="flex items-center justify-between mt-1">
                <span class="text-xs text-muted">{{ t('admin.productformview.overlay_dimension') }}</span>
                <el-switch
                  :model-value="!!images[1].showDimension"
                  size="small"
                  @change="(v: any) => toggleDimension(1, 'primary', v)"
                />
              </div>
              <el-button text type="danger" size="small" @click="removePrimaryImage" class="mt-1 w-full">{{ t('admin.productformview.delete_main_image') }}</el-button>
            </div>
            <div v-else>
              <input type="file" accept="image/*" @change="uploadPrimaryImage" class="text-xs" />
              <!-- 改进 3.1: 主图上传进度条 -->
              <el-progress
                v-if="uploadingSlot === 'primary'"
                :percentage="uploadProgress"
                :stroke-width="6"
                :status="uploadProgress >= 100 ? 'success' : ''"
                class="mt-2"
              />
            </div>
          </div>

          <!-- 详情图区: 按 MR.1 共享, slot 2-6 -->
          <div class="hairline p-3">
          <div class="text-sm font-medium mb-2">{{ t('admin.productformview.detail_image_title') }}</div>
            <div class="grid grid-cols-3 gap-3">
              <!-- 🔧 fix(审查): 动态槽位 (detailSlots = 已占用 + 1 个可添加) -->
              <div v-for="slot in detailSlots" :key="slot" class="hairline p-2">
                <div class="text-xs text-muted mb-1">Slot {{ slot }}</div>
                <div v-if="images[slot] || pendingDetailPreviews[slot]" class="mb-2">
                  <img :src="images[slot]?.imageUrl || pendingDetailPreviews[slot]" class="w-full h-24 object-contain bg-[var(--color-bg-hover)]" />
                  <!-- V2(2026-08-24): 详情图尺寸标注开关 (预留, 主图生效) -->
                  <div class="flex items-center justify-between mt-1">
                    <span class="text-xs text-muted">{{ t('admin.productformview.dimension_line') }}</span>
                    <el-switch
                      :model-value="!!images[slot].showDimension"
                      size="small"
                      @change="(v: any) => toggleDimension(slot, 'detail', v)"
                    />
                  </div>
                  <el-button text type="danger" size="small" @click="removeDetailImage(slot)" class="mt-1 w-full">{{ t('common.delete') }}</el-button>
                </div>
            <div v-else>
                  <input type="file" accept="image/*" @change="uploadDetailImage(slot, $event)" class="text-xs" />
                  <!-- 改进 3.1: 详情图上传进度条 -->
                  <el-progress
                    v-if="uploadingSlot === `detail-${slot}`"
                    :percentage="uploadProgress"
                    :stroke-width="6"
                    :status="uploadProgress >= 100 ? 'success' : ''"
                    class="mt-1"
                  />
                </div>
              </div>
            </div>
          </div>
        </el-tab-pane>
      </el-tabs>
    </el-form>
  </div>
</template>
<style scoped>
/* Day 9.4: 车型必填字段未填时红框提示 */
.app-required :deep(.el-input__wrapper) { box-shadow: 0 0 0 1px #ef4444 inset !important; }
/* 🔧 fix(审查): 表单密度统一 — 字段间距紧凑一致 + Tab 内容区等高 (用户反馈: 大大小小/下方留白) */
:deep(.el-form-item) { margin-bottom: 10px; }
.form-tabs :deep(.el-tabs__content) { min-height: 55vh; }
.form-tabs :deep(.el-tabs__content > .el-tab-pane) { padding: 0 4px 12px; }
</style>
