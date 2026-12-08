# -*- coding: utf-8 -*-
"""批3 字典键注入 (中英同步)"""
import io
import sys

sys.path.insert(0, r"F:\sakurafilter-real\spike-test")
from _ns_tool import ZH, EN, append_keys, add_namespace, append_top

# ============ 中文 ============
ZH_ALERTS = """      history_load_failed: '告警历史加载失败',
      stats_load_failed: '告警统计加载失败, 不影响主表',
      test_alert_subject: '[Test] 手动测试告警',
      alert_disabled: '告警系统未启用 (alert.enabled=false)',
      no_channel: '无可用渠道 (请配置 alert.webhook_url 等)',
      test_sent: '测试告警已发送: {count} 个渠道成功',
      test_failed: '测试告警失败: {count} 个渠道失败',
"""
EN_ALERTS = """      history_load_failed: 'Failed to load alert history',
      stats_load_failed: 'Failed to load alert stats; the main table is unaffected',
      test_alert_subject: '[Test] Manual test alert',
      alert_disabled: 'Alerting is disabled (alert.enabled=false)',
      no_channel: 'No channel available (configure alert.webhook_url etc.)',
      test_sent: 'Test alert sent: {count} channel(s) succeeded',
      test_failed: 'Test alert failed: {count} channel(s) failed',
"""

ZH_ETL = """      reindex_confirm_body: '全量重建将清空 Meilisearch 全部文档并从 PostgreSQL 重新同步, 期间搜索将短暂不可用。是否继续?',
      danger_confirm_title: '危险操作确认',
      reindex_cancelled: '全量重建已被取消',
      reindex_failed_detail: '全量重建失败: {error}',
      reindex_done: '全量重建完成: {message}',
      reindex_busy: '已有 ETL 任务在运行, 请等待完成后再触发全量重建',
      unknown_error: '未知错误',
      reindex_failed: '全量重建失败',
"""
EN_ETL = """      reindex_confirm_body: 'Full reindex clears all Meilisearch documents and re-syncs from PostgreSQL; search is briefly unavailable. Continue?',
      danger_confirm_title: 'Confirm dangerous operation',
      reindex_cancelled: 'Full reindex cancelled',
      reindex_failed_detail: 'Full reindex failed: {error}',
      reindex_done: 'Full reindex completed: {message}',
      reindex_busy: 'An ETL task is already running; wait for it to finish before a full reindex',
      unknown_error: 'Unknown error',
      reindex_failed: 'Full reindex failed',
"""

ZH_PERF = """      subtitle: 'P5.5 后端性能埋点 — P50/P95/P99 + 错误率 + 健康探针 + Token 轮转状态',
      response_time: '响应时间 (最近 {count} 条样本)',
      p50_median: 'P50 (中位数)',
      error_requests: '错误请求',
      token_rotation: 'X-Admin-Token 轮转状态',
      token_preview: '{prefix}…({len} 字)',
      previous_token_len: '{len} 字 (过渡期)',
      no_previous_token: '无 (稳定期)',
      last_rotated: '上次轮转时间',
"""
EN_PERF = """      subtitle: 'P5.5 backend performance instrumentation — P50/P95/P99 + error rate + health probe + token rotation',
      response_time: 'Response time (last {count} samples)',
      p50_median: 'P50 (median)',
      error_requests: 'Error requests',
      token_rotation: 'X-Admin-Token rotation status',
      token_preview: '{prefix}…({len} chars)',
      previous_token_len: '{len} chars (transition period)',
      no_previous_token: 'None (stable)',
      last_rotated: 'Last rotated',
"""

ZH_CMP = """        max_hint: '最多 {max} 个',
        empty: '暂无对比产品',
        empty_hint: '从产品列表勾选 2-6 个 → 批量对比, 或在 URL 加',
"""
EN_CMP = """        max_hint: 'At most {max}',
        empty: 'No products to compare',
        empty_hint: 'Tick 2-6 products in the list for batch compare, or append to the URL',
"""

# 新命名空间
ZH_OCC = """      load_failed: 'OEM 目录对比加载失败',
      back_to_products: '返回产品管理',
      title: 'OEM 目录批量对比',
      matched: '{matched} / {total} 个目录记录已匹配',
      need_two: '至少需要选择 2 个 OEM 目录记录才能开始对比。',
      not_found: '未匹配 {count} 个 OEM 编号',
      need_two_matched: '当前只匹配到 {count} 个目录记录，至少需要 2 个匹配项才能对比。',
"""
EN_OCC = """      load_failed: 'Failed to load OEM catalog comparison',
      back_to_products: 'Back to product management',
      title: 'OEM catalog batch comparison',
      matched: '{matched} / {total} catalog records matched',
      need_two: 'Select at least 2 OEM catalog records to start comparing.',
      not_found: '{count} OEM numbers not matched',
      need_two_matched: 'Only {count} catalog record(s) matched; at least 2 are required to compare.',
"""

ZH_QUAL = """      load_failed: '数据质量加载失败，请稍后重试',
      title: 'OEM 数据质量',
      subtitle: '只读查看导入异常，不自动补全 OEM NO 1。',
      batch: '批次',
      only_format_diff: '仅格式差异',
      real_conflict: '真实值冲突',
      conflict_type: '冲突分类',
"""
EN_QUAL = """      load_failed: 'Failed to load data quality; please retry later',
      title: 'OEM data quality',
      subtitle: 'Read-only view of import anomalies; OEM NO 1 is never auto-filled.',
      batch: 'Batch',
      only_format_diff: 'Format-only differences',
      real_conflict: 'Real value conflicts',
      conflict_type: 'Conflict category',
"""

ZH_CAT = """      unavailable: 'OEM 目录暂不可用',
      detail_load_failed: '加载 OEM 详情失败',
      xref_load_failed: '加载交叉号失败',
      machine_load_failed: '加载机型适配失败',
      title: '产品管理',
      subtitle: '以 OEM NO 1 为唯一锚点；当前正式数据只读，MR.1 尚未定义。',
      search_placeholder: '搜索 OEM NO 1 或产品名称',
"""
EN_CAT = """      unavailable: 'OEM catalog is temporarily unavailable',
      detail_load_failed: 'Failed to load OEM details',
      xref_load_failed: 'Failed to load cross references',
      machine_load_failed: 'Failed to load machine applications',
      title: 'Product management',
      subtitle: 'OEM NO 1 is the only anchor; current official data is read-only and MR.1 is not defined yet.',
      search_placeholder: 'Search OEM NO 1 or product name',
"""

ZH_SITE = """      logo_placeholder: 'https://.../logo.png (留空用默认)',
      about_placeholder: '公司介绍 / 业务说明',
      contact_placeholder: '联系方式 / 地址 / 邮箱 / 电话',
      news_title_placeholder: '新闻标题',
      news_date_placeholder: '发布日期',
      news_body_placeholder: '新闻正文',
"""
EN_SITE = """      logo_placeholder: 'https://.../logo.png (leave empty for default)',
      about_placeholder: 'Company introduction / business description',
      contact_placeholder: 'Contact / address / email / phone',
      news_title_placeholder: 'News title',
      news_date_placeholder: 'Publish date',
      news_body_placeholder: 'News body',
"""

ZH_STOR = """      minio: 'MinIO (自托管)',
      oss: '阿里云 OSS',
      r2: 'Cloudflare R2 (推荐外贸)',
      cdn_placeholder: 'https://img.yoursite.com (可选, CDN 加速)',
      r2_placeholder: 'https://pub-xxx.r2.dev (可选)',
"""
EN_STOR = """      minio: 'MinIO (self-hosted)',
      oss: 'Alibaba Cloud OSS',
      r2: 'Cloudflare R2 (recommended for export trade)',
      cdn_placeholder: 'https://img.yoursite.com (optional, CDN acceleration)',
      r2_placeholder: 'https://pub-xxx.r2.dev (optional)',
"""

ZH_ERR = """    clipboardReport: '[SakuraFilter Error]\\n时间: {time}\\nURL: {url}\\n消息: {message}',
"""
EN_ERR = """    clipboardReport: '[SakuraFilter Error]\\nTime: {time}\\nURL: {url}\\nMessage: {message}',
"""

for path, table in [
    (ZH, [("oemcatalogcompareview", ZH_OCC), ("oemqualityview", ZH_QUAL),
          ("oemcatalogview", ZH_CAT), ("sitecontentview", ZH_SITE),
          ("storageview", ZH_STOR)]),
    (EN, [("oemcatalogcompareview", EN_OCC), ("oemqualityview", EN_QUAL),
          ("oemcatalogview", EN_CAT), ("sitecontentview", EN_SITE),
          ("storageview", EN_STOR)]),
]:
    print(path.split("\\")[-1], "(new ns)")
    for ns, body in table:
        add_namespace(path, ns, body)

append_top(ZH, "error", ZH_ERR)
append_top(EN, "error", EN_ERR)
print("done")
