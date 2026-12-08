<script setup lang="ts">
import { useI18n } from 'vue-i18n'
const { t } = useI18n()
// 修改密码页 (JWT 改造版)
//   - 表单: 旧密码 / 新密码 / 确认新密码
//   - 校验: 新密码 ≥ 8 字符, 两次输入一致
//   - 调用 POST /api/auth/change-password (需 Authorization Bearer)
//   - 成功后跳转 /admin/products
import { reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
// eslint-disable-next-line @typescript-eslint/no-unused-vars -- 仅在模板的 :prefix-icon 中引用。
import { Lock } from '@element-plus/icons-vue'
import { authApi } from '@/api'

const router = useRouter()

const form = reactive({
  oldPassword: '',
  newPassword: '',
  confirmPassword: ''
})
const loading = ref(false)

function validate(): string | null {
  if (!form.oldPassword) return t('pub.currentPasswordPlaceholder')
  if (!form.newPassword) return t('pub.newPasswordPlaceholder')
  if (form.newPassword.length < 8) return t('pub.passwordMinPlaceholder')
  if (form.newPassword === form.oldPassword) return t('pub.passwordSameAsOld')
  if (form.newPassword !== form.confirmPassword) return t('pub.passwordMismatch')
  return null
}

async function handleSubmit() {
  // 🔧 fix(审查): 防重入 — loading 期间重复触发 (双击按钮/快速 Enter) 只发一次请求
  if (loading.value) return
  const err = validate()
  if (err) {
    ElMessage.warning(err)
    return
  }
  loading.value = true
  try {
    await authApi.changePassword(form.oldPassword, form.newPassword)
    ElMessage.success(t('common.feedback.success_010'))
    router.push('/admin/products')
  } catch (e) {
    // V24-F101 (P2-2, 规则 8): 拦截器已弹 toast, console.warn 便于排查
    //   WHY 不加字段级错误: 拦截器已根据 400 (旧密码错误) / 422 (新密码策略) 弹对应 toast, 字段级提示改动量大收益有限
    console.warn('[ChangePasswordView] changePassword 失败:', e)
  } finally {
    loading.value = false
  }
}
</script>

<template>
  <div class="p-3 max-w-screen-sm mx-auto">
    <div class="flex items-center gap-2 mb-3">
      <h1 class="text-lg font-medium">{{ t('pub.changePassword') }}</h1>
      <span class="text-xs text-muted">{{ t('pub.changePasswordDesc') }}</span>
    </div>

    <div class="hairline p-6 bg-[var(--color-bg-elevated)]">
      <form class="space-y-4" @submit.prevent="handleSubmit">
        <div>
          <label class="block text-sm mb-1" for="old-password">{{ t('pub.oldPassword') }}</label>
          <el-input
            id="old-password"
            v-model="form.oldPassword"
            type="password"
            :placeholder="t('pub.currentPasswordPlaceholder')"
            size="large"
            show-password
            :prefix-icon="Lock"
            autocomplete="current-password"
          />
        </div>
        <div>
          <label class="block text-sm mb-1" for="new-password">{{ t('pub.newPassword') }}</label>
          <el-input
            id="new-password"
            v-model="form.newPassword"
            type="password"
            :placeholder="t('pub.passwordMinPlaceholder')"
            size="large"
            show-password
            :prefix-icon="Lock"
            autocomplete="new-password"
          />
        </div>
        <div>
          <label class="block text-sm mb-1" for="confirm-password">{{ t('pub.confirmNewPassword') }}</label>
          <el-input
            id="confirm-password"
            v-model="form.confirmPassword"
            type="password"
            :placeholder="t('pub.confirmPasswordPlaceholder')"
            size="large"
            show-password
            :prefix-icon="Lock"
            autocomplete="new-password"
          />
        </div>
        <el-button
          type="primary"
          size="large"
          class="w-full"
          :loading="loading"
          @click="handleSubmit"
        >
          {{ t('pub.confirmChange') }}
        </el-button>
      </form>
    </div>
  </div>
</template>

<style scoped>
/* Musk 风格: hairline 边框 + 无阴影 */
.bg-\[var\(--color-bg-elevated\)\] {
  border-radius: 0;
}
:deep(.el-button) {
  width: 100%;
}
</style>
