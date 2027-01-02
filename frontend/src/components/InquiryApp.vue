<script setup lang="ts">
// V2 Task 4.5.3: 产品详情页"询盘"子组件 (Vue client mount)
//   - 显示询盘按钮, 点击弹窗表单 (ElDialog)
//   - 表单: 联系人/电话/邮箱/留言
//   - 必填校验: 联系人 + (电话|邮箱 至少一项)
//   - 提交: 当前交付为 VITE_INQUIRY_EMAIL 配置的 mailto 方案，不在前端或后端保存客户信息
//   - 注意: props.oemNo3 实际传值为 product.oemNoDisplay (产品 OEM 编号)
import { ref, reactive, computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { ElMessage } from 'element-plus'
// SSR 详情页是独立入口，不加载 SPA 的 main.ts 全局样式；在异步 chunk 内引入 Element Plus 样式，
// Vite 会随 InquiryApp chunk 的 CSS 依赖一起预加载（弹窗/表单/消息组件正常渲染）。
import 'element-plus/dist/index.css'
import 'element-plus/theme-chalk/dark/css-vars.css'

const { t } = useI18n()

interface InquiryProps {
  oemNo3: string
  brand?: string | null
  productName1?: string | null
}

const props = defineProps<InquiryProps>()

const dialogVisible = ref(false)
const inquiryEmail = import.meta.env.VITE_INQUIRY_EMAIL?.trim() ?? ''

interface InquiryForm {
  contact: string
  phone: string
  email: string
  message: string
}

const form = reactive<InquiryForm>({
  contact: '',
  phone: '',
  email: '',
  message: ''
})

const canSubmit = computed(() => {
  return form.contact.trim() !== '' && (form.phone.trim() !== '' || form.email.trim() !== '')
})

function openDialog(): void {
  // 预填留言: 产品基本信息
  if (!form.message) {
    form.message = `询盘: ${props.productName1 ?? ''} ${props.brand ?? ''} ${props.oemNo3}`.replace(/\s+/g, ' ').trim()
  }
  dialogVisible.value = true
}

function submit(): void {
  if (!canSubmit.value) {
    ElMessage.warning(t('pub.inquiryContactRequired'))
    return
  }
  if (!inquiryEmail) {
    ElMessage.info(t('pub.inquiryMailNotConfigured'))
    return
  }
  // 当前交付口径: 使用部署配置的收件邮箱打开邮件客户端，不落库存储客户信息。
  const subject = encodeURIComponent(`[询盘] ${props.oemNo3} - ${props.productName1 ?? ''}`)
  const body = encodeURIComponent(
    t('pub.inquiryMailContact', { contact: form.contact }) +
    t('pub.inquiryMailPhone', { phone: form.phone }) +
    t('pub.inquiryMailEmail', { email: form.email }) +
    t('pub.inquiryMailOem', { oem: props.oemNo3 }) +
    `品牌: ${props.brand ?? '-'}\n\n` +
    t('pub.inquiryMailMessage', { message: form.message })
  )
  window.location.href = `mailto:${encodeURIComponent(inquiryEmail)}?subject=${subject}&body=${body}`
  dialogVisible.value = false
  ElMessage.success(t('pub.inquiryMailOpened'))
}
</script>

<template>
  <div class="inquiry-app">
    <p class="inquiry-hint">{{ t('pub.inquiryDesc') }}</p>
    <button type="button" class="inquiry-btn" @click="openDialog">
      {{ t('pub.inquireNow') }}
    </button>
    <el-dialog v-model="dialogVisible" :title="t('pub.inquiryTitle')" width="500px">
      <el-form label-width="80px">
        <el-form-item :label="t('pub.contact')" required>
          <el-input v-model="form.contact" :placeholder="t('pub.namePlaceholder')" maxlength="50" />
        </el-form-item>
        <el-form-item :label="t('pub.phone')">
          <el-input v-model="form.phone" :placeholder="t('pub.contactRequired')" maxlength="30" />
        </el-form-item>
        <el-form-item :label="t('pub.email')">
          <el-input v-model="form.email" :placeholder="t('pub.contactRequired')" maxlength="80" />
        </el-form-item>
        <el-form-item :label="t('pub.product')">
          <span class="product-info">
            {{ props.oemNo3 }} / {{ props.brand ?? '-' }} / {{ props.productName1 ?? '-' }}
          </span>
        </el-form-item>
        <el-form-item :label="t('pub.message')">
          <el-input v-model="form.message" type="textarea" :rows="4" maxlength="500" show-word-limit />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="dialogVisible = false">{{ t('pub.cancel') }}</el-button>
        <el-button type="primary" :disabled="!canSubmit" @click="submit">{{ t('pub.sendInquiry') }}</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.inquiry-btn {
  padding: 8px 16px;
  font-size: 14px;
  background: var(--color-bg);
  color: var(--color-text);
  border: 1px solid var(--color-text);
  cursor: pointer;
  border-radius: 4px;
}
.inquiry-btn:hover {
  background: var(--color-bg-soft);
}
.inquiry-hint {
  margin: 0 0 8px;
  font-size: 13px;
  color: var(--color-muted);
}
.product-info {
  font-size: 13px;
  color: #666;
}
</style>
