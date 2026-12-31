<script setup lang="ts">
// 后台产品管理「未匹配 OEM 快捷添加」专用表单（ADR #69 收口为仅嵌入模式）
//   - 只写正式 OEM 目录 catalog（POST /api/admin/oem-catalog/products + 目录图片上传），
//     不再调用旧 /api/admin/products 写端点，也不再承担 /admin/products/new、/admin/products/:id/edit 独立页面。
//   - MR.1 与 OEM 2 均非必填（客户三张源数据表均无这两列，且 catalog 锚点需真实编号）：
//     锚点依次为 OEM 2 → MR.1 → 首条有效交叉引用 OEM NO.3（提交时写入 oemNo1），三者皆空才提示补充编号。
//   - 图片先暂存本地预览，产品创建成功后按 OEM NO 1 上传到目录图片槽位（slot 1 主图，2-6 详情图）。
//   - 保留既有 7 分区字段布局、7 字段 typeahead、体积自动计算与图片槽位能力。
import { ref, reactive, computed, watch, onBeforeUnmount } from 'vue'
import { useI18n } from 'vue-i18n'
import { ElMessage } from 'element-plus'
import { dictApi, oemCatalogApi } from '@/api'
import FieldHelpPopover from '@/components/FieldHelpPopover.vue'  // P5.2

const props = withDefaults(defineProps<{
  /** 批量结果未匹配行带入的原始 OEM 编号（作为 OEM 2 输入初值）。 */
  initialOem?: string
}>(), {
  initialOem: ''
})
const emit = defineEmits<{
  (e: 'cancel'): void
  (e: 'saved'): void
}>()

const { t } = useI18n()

// 🔧 fix(审查): Tab 式分区重构 (用户反馈: 信息密度低) — el-collapse 多区展开 → el-tabs 左侧竖向 Tab
//   默认激活基础信息分区, 切换分区保留表单状态
const activeTab = ref('1')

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
//   - addXref/addApp/初始带入时分配, save 时剥离 (_uid 不提交后端)
let rowUidSeq = 0
const newXrefRow = () => ({ _uid: ++rowUidSeq, oemBrand: '', oemNo3: '' }) as any
const newAppRow = () => ({ _uid: ++rowUidSeq, machineBrand: '', machineModel: '' }) as any
const withUid = <T,>(item: T) => ({ _uid: ++rowUidSeq, ...item }) as any

// MR.1 前端校验规则 (与后端 AdminOemCatalogEndpoints.CreateManualCatalogProductAsync 对齐)
//   - pattern: 后端正则 ^[A-Za-z0-9_-]{1,10}$, 前端同口径
//   - max 10: maxlength 属性已限制, rules 兜底防止粘贴超长
const mr1Rules = [
  { pattern: /^[A-Za-z0-9_-]{1,10}$/, message: t('admin.productformview.error.mr1_format'), trigger: 'blur' }
]

// V2 Task 1.1: el-form ref, save 前调 validate() 触发 rules 校验
const formRef = ref()

const saving = ref(false)
// 图片仅在保存成功后上传到 catalog：保存前先暂存文件与本地预览
const pendingPrimaryFile = ref<File | null>(null)
const pendingPrimaryPreview = ref('')
const pendingDetailFiles = ref<Record<number, File>>({})
const pendingDetailPreviews = ref<Record<number, string>>({})

// 详情图动态槽位：只显示已暂存槽 + 1 个可添加槽，最多 5 张（slot 2-6）
const detailSlots = computed(() => {
  const used = [2, 3, 4, 5, 6].filter((s) => pendingDetailPreviews.value[s])
  const next = [2, 3, 4, 5, 6].find((s) => !pendingDetailPreviews.value[s])
  return next ? [...used, next] : used
})

// 批量结果「未匹配」行带入的原始 OEM 编号作为 OEM 2 与锚点初值（弹窗 destroy-on-close，每次挂载重新应用）
if (props.initialOem) {
  const oem = props.initialOem.trim()
  form.oemNo1 = oem
  form.oem2 = oem
  form.crossReferences = [withUid({ oemBrand: '', oemNo3: oem, productName1: '' })]
}

// ===== P5.1: 包装/母箱体积自动计算 =====
//   L * W * H / 1e9 m³ (mm → m → m³)
//   任一为空 → null (不显示)
//   后端目录创建端点按同一公式兜底, 这里只做实时预览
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

async function save() {
  // 提交前触发 el-form validate；MR.1 与 OEM 2 二选一，填写 MR.1 时校验格式
  //   WHY: rules trigger='blur' 在用户未离开输入框直接点保存时不触发, 需显式 validate
  if (formRef.value) {
    try {
      await formRef.value.validate()
    } catch {
      ElMessage.error(t('admin.productformview.error.validation_failed'))
      return
    }
  }
  // V24-F59: 剥离客户端 _uid 字段, 不提交后端
  //   _uid 仅用于 v-for key, 后端 XrefInput/MachineAppInput 不识别此字段
  const stripUid = (arr: any[]) => arr.map(({ _uid, ...rest }) => rest)
  // 交叉引用两列在数据库为 NOT NULL；客户常只填基础信息，跳过未填完的空草稿行避免 23502。
  const validXrefs = stripUid(form.crossReferences).filter(
    (x) => Boolean(String(x.oemBrand ?? '').trim() && String(x.oemNo3 ?? '').trim())
  )
  // 车型行与后端口径一致：品牌/型号至少填一个才算有效行，空草稿行不提交
  const validApps = stripUid(form.machineApplications).filter(
    (m) => Boolean(String(m.machineBrand ?? '').trim() || String(m.machineModel ?? '').trim())
  )
  // WHY: catalog.oem_products.oem_key 非空唯一，必须有一个真实编号作为锚点；
  //   但 OEM 2 与 MR.1 均非必填，客户 Excel 中的 OEM NO.3 交叉引用号同样可作锚点，避免伪造内部编号。
  const anchorInput = form.oem2?.trim() || form.mr1?.trim() || String(validXrefs[0]?.oemNo3 ?? '').trim()
  if (!anchorInput) {
    ElMessage.error(t('admin.productformview.error.anchor_required'))
    return
  }
  saving.value = true
  try {
    // 🔧 fix(2026-12-31 前端门面走查): 6 个规格输入框 v-model 绑定的是 Raw 字符串
    //   (noCheckValvesRaw / noBypassValvesRaw / bypassValveLrRaw / bypassValveHrRaw /
    //    bypassPressureRaw / collapsePressureBarRaw)，此前从未解析到数值字段，
    //   客户录入的数值静默丢失且不报错。保存前按与后端 NormalizeRawInt/NormalizeRawDecimal
    //   同口径（^[+-]?数字(+单位)$，逗号小数转点）解析，Raw 一并保留提交。
    const parseScalar = (raw: unknown): number | null => {
      const text = String(raw ?? '').trim()
      if (!text) return null
      const match = text.match(/^[+-]?\d+(?:[.,]\d+)?(?:\s*[a-zA-Z°%]+)?$/)
      if (!match) return null
      const value = Number(text.replace(',', '.').replace(/[^\d.+-].*$/, ''))
      return Number.isFinite(value) ? value : null
    }
    const parsedScalars = {
      noCheckValves: parseScalar(form.noCheckValvesRaw) ?? form.noCheckValves,
      noBypassValves: parseScalar(form.noBypassValvesRaw) ?? form.noBypassValves,
      bypassValveLr: parseScalar(form.bypassValveLrRaw) ?? form.bypassValveLr,
      bypassValveHr: parseScalar(form.bypassValveHrRaw) ?? form.bypassValveHr,
      bypassPressure: parseScalar(form.bypassPressureRaw) ?? form.bypassPressure,
      collapsePressureBar: parseScalar(form.collapsePressureBarRaw) ?? form.collapsePressureBar
    }
    const payload = {
      ...form,
      ...parsedScalars,
      oemNo1: anchorInput,
      crossReferences: validXrefs,
      machineApplications: validApps
    }
    // 快捷添加必须写入正式目录 catalog：主列表/批量查询/公开搜索都读 catalog.oem_products，
    // 旧 /api/admin/products 写端点已下线（ADR #69）。
    const created = await oemCatalogApi.create(payload, 'admin')
    ElMessage.success(t('admin.productformview.success.created'))
    // 产品已落库后按目录锚点上传暂存图片（slot 1 主图，2-6 详情图）。
    //   图片上传失败不阻断已创建成功的事实：给出单条提示，父列表刷新后可在目录编辑抽屉补传/删除。
    const anchor = created.oemNoDisplay?.trim() || form.oem2?.trim() || created.mr1?.trim() || ''
    try {
      if (anchor && pendingPrimaryFile.value) {
        await oemCatalogApi.uploadImage(anchor, 1, pendingPrimaryFile.value)
      }
      if (anchor) {
        for (const [slot, file] of Object.entries(pendingDetailFiles.value)) {
          await oemCatalogApi.uploadImage(anchor, Number(slot), file)
        }
      }
    } catch (imgErr: any) {
      ElMessage.error(imgErr?.response?.data?.detail || t('admin.productformview.error.image_upload_failed'))
    }
    emit('saved')
  } catch (e: any) {
    // P0-1.3: 识别 409 (产品已存在), 给出用户友好提示
    //   catalog 创建端点的 409 同样表示 OEM 编号已存在；拦截器已按 suppressConflictToast 抑制通用弹窗
    if (e?.response?.status === 409 || e?.problem?.status === 409) {
      // 按后端冲突原因映射为 UI 友好文案，避免把原始异常堆栈透传给用户
      const detail = String(e?.response?.data?.detail ?? e?.problem?.detail ?? '')
      if (detail.includes('交叉引用 OEM NO.3')) {
        ElMessage.error(t('admin.productformview.error.conflict_xref_occupied'))
      } else if (detail.includes('MR.1')) {
        ElMessage.error(t('admin.productformview.error.conflict_mr1_occupied'))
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

// 图片暂存（只做本地预览，保存创建产品成功后按目录锚点上传）
//   WHY 不在保存前上传：目录图片以 OEM NO 1 为锚点，产品未创建时锚点不存在
function stagePrimaryImage(e: Event) {
  const input = e.target as HTMLInputElement
  const file = input.files?.[0]
  if (!file) return
  if (pendingPrimaryPreview.value) URL.revokeObjectURL(pendingPrimaryPreview.value)
  pendingPrimaryFile.value = file
  pendingPrimaryPreview.value = URL.createObjectURL(file)
  ElMessage.success(t('admin.productformview.success.main_image_staged'))
  input.value = ''
}

function clearPrimaryImage() {
  if (pendingPrimaryPreview.value) URL.revokeObjectURL(pendingPrimaryPreview.value)
  pendingPrimaryFile.value = null
  pendingPrimaryPreview.value = ''
  ElMessage.success(t('admin.productformview.success.main_image_deleted'))
}

function stageDetailImage(slot: number, e: Event) {
  // 前端校验 slot 必须 2-6
  if (slot < 2 || slot > 6 || !Number.isInteger(slot)) {
    ElMessage.error(t('admin.productformview.error.slot_out_of_range', { slot }))
    return
  }
  const input = e.target as HTMLInputElement
  const file = input.files?.[0]
  if (!file) return
  const prev = pendingDetailPreviews.value[slot]
  if (prev) URL.revokeObjectURL(prev)
  pendingDetailFiles.value[slot] = file
  pendingDetailPreviews.value[slot] = URL.createObjectURL(file)
  ElMessage.success(t('admin.productformview.success.detail_image_staged', { slot }))
  input.value = ''
}

function clearDetailImage(slot: number) {
  if (slot < 2 || slot > 6) return
  const prev = pendingDetailPreviews.value[slot]
  if (prev) URL.revokeObjectURL(prev)
  delete pendingDetailFiles.value[slot]
  delete pendingDetailPreviews.value[slot]
  ElMessage.success(t('admin.productformview.string.slot_slot_deleted', { slot }))
}

function isAppRowDirty(m: any): boolean {
  // Day 9.4: 车型行只要填了一个字段就算 dirty, 必填 brand/model
  return !!(m.machineBrand?.trim() || m.machineModel?.trim() || m.modelName?.trim() || m.engineBrand?.trim() || m.engineType?.trim())
}

// 组件卸载时释放本地预览 object URL，避免内存泄漏
onBeforeUnmount(() => {
  if (pendingPrimaryPreview.value) URL.revokeObjectURL(pendingPrimaryPreview.value)
  for (const url of Object.values(pendingDetailPreviews.value)) {
    if (url) URL.revokeObjectURL(url)
  }
})
</script>

<template>
  <div class="p-3 w-full" data-testid="full-product-form">
    <div class="flex items-center gap-2 mb-3">
      <el-button @click="emit('cancel')" size="small">{{ t('common.cancel') }}</el-button>
      <h1 class="text-lg font-medium">{{ t('admin.productformview.string.full_product_info') }}</h1>
      <div class="flex-1" />
      <el-button type="primary" @click="save" :loading="saving">{{ t('common.save') }}</el-button>
    </div>

    <el-form ref="formRef" :model="form" label-position="top" label-width="100px" size="small">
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
            <!-- MR.1 输入校验 (与后端 AdminOemCatalogEndpoints.CreateManualCatalogProductAsync 对齐)
                 - maxlength=10: 防止超长 (后端 PG 22001 + ArgumentException 双兜底)
                 - pattern=[A-Za-z0-9_-]{1,10}: 前端拦截非法字符, 与后端正则一致
                 - MR.1 与 OEM 2 二选一：放开 MR.1 输入，不再强制 OEM 2 -->
            <el-form-item label="MR.1" prop="mr1" :rules="mr1Rules">
              <el-input
                v-model="form.mr1"
                maxlength="10"
                pattern="[A-Za-z0-9_-]{1,10}"
                :placeholder="t('admin.productformview.mr1_optional')"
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

        <!-- 图片分区：本地暂存预览，保存创建产品成功后按 OEM NO 1 上传目录图片槽位 -->
        <el-tab-pane :label="t('admin.productformview.title.image')" name="8">
          <!-- 主图区: slot=1 -->
          <div class="mb-4 hairline p-3">
            <div class="text-sm font-medium mb-2">{{ t('admin.productformview.main_image_title') }}</div>
            <div v-if="pendingPrimaryPreview" class="mb-2">
              <img :src="pendingPrimaryPreview" class="w-full h-32 object-contain bg-[var(--color-bg-hover)]" />
              <div class="text-xs text-muted mt-1">OEM NO 1: {{ form.oem2 || '-' }}</div>
              <el-button text type="danger" size="small" @click="clearPrimaryImage" class="mt-1 w-full">{{ t('admin.productformview.delete_main_image') }}</el-button>
            </div>
            <div v-else>
              <input type="file" accept="image/*" @change="stagePrimaryImage" class="text-xs" />
            </div>
          </div>

          <!-- 详情图区: slot 2-6 -->
          <div class="hairline p-3">
            <div class="text-sm font-medium mb-2">{{ t('admin.productformview.detail_image_title') }}</div>
            <div class="grid grid-cols-3 gap-3">
              <!-- 🔧 fix(审查): 动态槽位 (detailSlots = 已占用 + 1 个可添加) -->
              <div v-for="slot in detailSlots" :key="slot" class="hairline p-2">
                <div class="text-xs text-muted mb-1">Slot {{ slot }}</div>
                <div v-if="pendingDetailPreviews[slot]" class="mb-2">
                  <img :src="pendingDetailPreviews[slot]" class="w-full h-24 object-contain bg-[var(--color-bg-hover)]" />
                  <el-button text type="danger" size="small" @click="clearDetailImage(slot)" class="mt-1 w-full">{{ t('common.delete') }}</el-button>
                </div>
                <div v-else>
                  <input type="file" accept="image/*" @change="stageDetailImage(slot, $event)" class="text-xs" />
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
