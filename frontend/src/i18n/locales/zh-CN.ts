/**
 * 国际化语言包 - 中文 (zh-CN)
 * P2.6: 基础国际化设施, 覆盖核心 UI 文案
 *
 * 结构:
 *   - common: 通用动作 (确认/取消/保存/删除等)
 *   - nav: 导航菜单
 *   - auth: 登录/认证
 *   - search: 搜索相关
 *   - product: 产品详情
 *   - theme: 主题切换
 */
export default {
  admin: {
    compareview: {
      error: {
        load_product_failed: '加载产品失败',
      },
      placeholder: {
        input_product_id_add: '输入产品 ID 加入',
      },
      string: {
        compare_title: '产品对比',
        only_diff: '仅看差异',
        clear_btn: '清空',
        print_btn: '打印',
        field_cell: '字段',
        outer_carton: '外箱',
        outer_carton_pcs: '外箱/件',
        outer_carton_kg: '外箱重 (kg)',
        outer_carton_length_mm: '外箱长 (mm)',
        outer_carton_width_mm: '外箱宽 (mm)',
        outer_carton_height_mm: '外箱高 (mm)',
        crossref_vehicle_model: 'CrossRef / 车型',
        oem_cross_reference: 'OEM 交叉引用',
        machine_applications: '适配车型',
        load_failed: '加载失败',
        basic: '基础',
        oem_number: 'OEM 编号',



        dimensions_mm: '尺寸 (mm)',


        bypass_lr: '旁通 LR',
        bypass_hr: '旁通 HR',



        pressure_resistance_bar: '耐压 (bar)',


        media: '介质',
        media_model: '介质型号',


        max_hint: '最多 {max} 个',
        empty: '暂无对比产品',
        empty_hint: '从产品列表勾选 2-6 个 → 批量对比, 或在 URL 加',
      },
      success: {
        remove: '已移除',
        added_oem: '已加入: {oem}',
      },
      title: {
        move_left: '左移',
        move_right: '右移',
        remove_columns: '移除该列',
      },
      warning: {
        please_enter_active_product: '请输入有效的产品 ID',
        product_in_compare_list: '该产品已在对比列表中',
        compare_max_max_products: '最多对比 {max} 个产品',
      },
    },
    enginesview: {
      error: {


      },
      label: {


      },
      placeholder: {

        e_g_cummins: '例: CUMMINS',
        e_g_isb_l: '例: ISB 4.5 L (可空)',
      },
      string: {
        add_engine: '新增发动机',
        unique_2_fields: '2 字段组成 UNIQUE 索引, 型号可空',
      },
      success: {





      },
      title: {
        add_engine: '新增发动机',
        edit_engine: '编辑发动机',
      },
      warning: {
        engine_brand_cannot_be_empty: '发动机品牌不能为空',
        engine_brand_length: '发动机品牌长度不能超过 200',

      },
    },

    backupview: {
      title: '数据备份',
      subtitle: '查看主机 _backups 目录下的 PostgreSQL 备份; 异机备份需配置 BACKUP_S3_ENDPOINT',
      how_to_run: '如何在主机执行备份',
      copy: '复制命令',
      copied: '已复制',
      copy_failed: '复制失败 (浏览器权限)',
      run_note: '执行需要在部署主机 (非 API 容器内); 异机对象存储配置见 .env.prod.example',
      list_title: '最近备份文件',
      col: { name: '文件名', size: '大小', created_at: '创建时间' },
      dir_missing: '目录不存在',
      dir_missing_desc: '主机 _backups 目录不存在 — 尚未生成任何备份, 请先在主机执行 backup-db.sh',
      err_load: '加载备份列表失败',
      refresh: '刷新',
    },
    etlview: {
      page_title: '数据导入与索引运维',
      stage_retired_title: '旧版 JSONL 导入入口已下线',
      stage_retired_desc: '原模板下载、上传、触发、取消/暂停/恢复、进度推送与历史审计端点已全部下线（返回 404）。目录数据更新请使用上方「正式 OEM 目录导入」卡片。',
      reindex_section_title: 'Meilisearch 索引全量重建',
      reindex_triggered: 'Meilisearch 全量重建已触发（后台执行）',
      reindex_progress: '已写入索引 {indexed} / {total}',
      reindex_status_running: '重建中',
      reindex_status_idle: '空闲',
      reindex_status_completed: '已完成',
      reindex_status_failed: '失败',
      reindex_status_cancelled: '已取消',
      oemImport: {
        title: '正式 OEM 目录导入',
        formalBadge: '推荐',
        subtitle: '上传三份 Excel 后，按「暂存导入 → 清洗合并 → 发布目录」依次执行；不写入 MR.1，发布后前台目录搜索立即可用。',
        legacyNote: '旧版 JSONL 触发表单已下线；页面下方仅保留 Meilisearch 索引重建与告警状态。',
        kindSpecs: '① 产品规格表',
        kindOemNumbers: '② OEM 号码表',
        kindApplications: '③ 车型应用表',
        downloadTemplate: '下载模板',
        uploadFile: '上传 Excel',
        uploading: '上传中…',
        replaceFile: '重新上传',
        uploaded: '已上传：{name}',
        uploadHint: '仅支持 .xlsx，单文件不超过 100MB',
        start: '导入并发布到目录',
        starting: '正在创建任务…',
        running: '导入执行中，请保持页面打开…',
        jobId: '任务号',
        batchId: '批次号',
        statusQueued: '排队中',
        statusRunning: '执行中',
        statusSucceeded: '导入成功',
        statusFailed: '导入失败',
        stepStage: '① 暂存导入',
        stepClean: '② 清洗合并',
        stepPublish: '③ 发布目录',
        stageTitle: '暂存导入结果',
        colSource: '来源',
        colSourceRows: '原始行数',
        colStagedRows: '入库行数',
        colDuplicateRows: '去重行数',
        colBlankOemRows: '空 OEM 行数',
        colIssueRows: '问题行数',
        sourceSpecs: '产品规格',
        sourceOemNumbers: 'OEM 号码',
        sourceApplications: '车型应用',
        cleanTitle: '清洗结果',
        cleanProducts: '产品规格',
        cleanConflicts: '规格冲突字段',
        cleanOemNumbers: 'OEM 号码',
        cleanApplications: '车型应用',
        publishTitle: '目录发布结果',
        publishProducts: '目录产品',
        publishXrefs: '交叉号码',
        publishApps: '机型适配',
        success: '正式目录导入完成，前台目录搜索已可使用新数据',
        failed: '导入失败：{msg}',
        selectAllFirst: '请先上传三份 Excel（产品规格表、OEM 号码表、车型应用表）',
        onlyXlsx: '仅支持 .xlsx 格式的 Excel 文件',
        tooLarge: '文件超过 100MB 上限',
        busyConflict: '已有导入任务正在执行，请等待完成后再试',
        templateFailed: '模板下载失败',
        uploadFailed: '文件上传失败',
        createFailed: '创建导入任务失败',
        pollFailed: '查询导入进度失败',
      },
      reasonUserCancel: '用户主动',
      reasonAdminForce: '管理员强制',
      reasonTimeout: '任务超时',
      reasonSystemShutdown: '系统关闭',
      reasonLegacy: '旧数据 (无码)',
      kpiLoadFailed: 'KPI 加载失败',
      guide_title: 'ETL 是什么与使用步骤',
      guide_intro: 'ETL 是产品数据的批量导入工具：把产品资料文件（XLSX 或 JSONL）导入数据库。首次上线灌数据、拿到新目录更新、或数据订正后重灌时使用；日常查询无需操作此页。',
      // V3(2026-08-25): 三种数据类型说明 (用户反馈: 产品/OEM 交叉引用/机型适配 分不清)
      data_types_title: '三种数据类型（导入前必读）',
      data_type_products: '产品：您销售的商品目录 —— 自有编码（MR 号）、名称、类型（如机油滤芯/空气滤芯）、尺寸规格等。这是系统的主数据。',
      data_type_xrefs: 'OEM 交叉引用：其他品牌或原厂的编号 → 对应到您的哪个产品。客户拿 OEM 号（如 MAHLE S1002390）搜索时，靠它找到您的产品。',
      data_type_apps: '机型适配：您的产品适用于哪些机器型号。客户按机器（如某型号发动机/设备）搜索时，靠它找到您的产品。',
      guide_step1: '① 下载模板（一个文件含产品 / OEM 交叉引用 / 机型适配 三个工作表）',
      guide_step2: '② 在对应工作表按表头填写数据 —— 填哪种都行，一次可只填一种',
      guide_step3: '③ 上传文件 —— 系统自动识别数据类型，无需手动选择',
      guide_step4: '④ 选择导入模式（默认"有则更新无则新增"即可）',
      guide_step5: '⑤ 点击"触发导入"，在下方查看进度与失败明细',
      // V3(2026-08-25): P0 导入向导 (模板下载 + 文件上传)
      template_download: '下载模板',
      entity_auto_tip: '上传文件后自动识别数据类型, 无需手动选择',
      entity_auto_detected_badge: '已识别: {entity}',
      template_label: '模板',
      uploading: '上传中...',
      upload_hint: '点击或拖拽文件到此处上传 (XLSX / JSONL)',
      upload_tip: '上传后自动填入服务器路径；也可手动输入容器内 JSONL 路径（高级）',
      err: {
        template_download_failed: '模板下载失败',
        upload_failed: '文件上传失败'
      },
      entity: {
        products: '产品',
        xrefs: 'OEM 交叉引用',
        apps: '机型适配'
      },
      mode: {
        // V3(2026-08-25): P1 策略口语化 — 客户可理解的语言
        full_load: '全量重建（清空后重新导入）',
        insert_only: '仅新增（跳过已存在的）',
        upsert: '有则更新、无则新增（推荐）'
      },
      dry_run_check: '预检 (仅校验文件, 不导入)',
      section: {
        pipeline: '数据流程',
        trigger: '手动 ETL 触发',
        alert_status: '告警状态',
        last_finished: '最近一次完成结果',
        dry_run: '最近 dry-run 校验',
        recent_errors: '最近错误 (最多 10 条)',
        row_errors: '导入失败明细 (行号定位, 最多 100 条)',
        audit: '取消审计 (按 reason_code 聚合)'
      },
      reindex_confirm: '执行全量重建',
      total_cancelled: '总取消数',
      no_cancelled_records: '暂无取消记录',
      pipeline: {
        stage_read: '读取',
        stage_staging: '暂存',
        stage_insert: '写入',
        stage_commit: '提交',
        stage_meili: '同步',
        stage_done: '完成',
        stage_idle: '空闲',
        status_running: '运行中',
        status_completed: '已完成',
        status_failed: '失败',
        status_paused: '已暂停',
        status_cancelled: '已取消',
        status_idle: '空闲',
        empty_hint: '当前无运行中任务 (空闲属正常状态)。在顶部配置并触发 ETL 后, 此处显示导入流程进度。',
        elapsed_label: '已耗时',
        errors_label: '错误'
      },
      kpi: {
        trigger_24h: '24h 触发总数',
        success_24h: '24h 成功数',
        failed_24h: '24h 失败数',
        avg_duration: '24h 平均耗时',
        last_24h: '最近 24 小时',
        success_rate: '成功率 {rate}%',
        no_task_24h: '近 24 小时暂无任务',
        need_attention: '需关注',
        all_ok: '全部正常',
        completed_only: '仅统计已完成任务'
      },
      alert: {
        title: '告警系统',
        description: '告警系统 (钉钉 / 微信 / 通用 Webhook / 微信公众号) 已接入。',
        planned_types: '告警类型',
        planned_channels: '推送渠道',
        type_etl: 'ETL 任务',
        type_perf: '性能阈值',
        type_security: '安全事件',
        type_access: '访问异常',
        type_resource: '资源监控',
        channel_dingtalk: '钉钉',
        channel_wechat: '企业微信',
        channel_webhook: '通用 Webhook',
        view_design_btn: '查看告警设计文档',
        // P2-1 真实告警 KPI
        '7d_failed': '7 日失败',
        '7d_p0': '7 日 P0',
        '7d_sent': '7 日已发',
        latest: '最近一次',
        no_history: '暂无告警历史',
        view_all_btn: '查看告警中心'
      },
      audit: {
        observable_tag: '运营可观察',
        recent_20_cancelled: '最近 20 条 cancelled 记录',
        reason_code: '原因码',
        legacy: '历史数据'
      },
      dry_run: {
        samples_count: '样本 {count} 行',
        samples_preview: '样本预览 (前 {count} 行 JSON)'
      },
      buttontext: {
        next: '下一步',

        confirm_cancel: '确认取消',

        pause: '暂停',
        no_pause: '不暂停',

        no_resume: '不恢复',
        resume: '恢复',
      },
      info: {
        description_empty_default: '可补充详细描述 (留空用默认)',
        cancel_note: '取消原因说明',

        task_pause: '无活跃任务可暂停',
      },
      label: {
        entity: '实体',

        file: '文件路径',
        file_v2: '文件',
        en: '大小',
        rows_count: '行数',

        original_json: '原始 JSON',
        timestamp: '时间',
        error: '错误',
        en_v2: '原因',
        phrase_63454: '已读/插/改',
        en_v3: '耗时',
        cancel_timestamp: '取消时间',
        // V3(2026-08-25): P2 行级错误
        row_no: '行号',
        field: '字段',
        reason: '原因',
      },
      placeholder: {
        jsonl_absolute_path: 'JSONL 绝对路径',
      },
      string: {
        sse_on_browser_will: 'SSE 连接断开, 浏览器将自动重连',




        task_timeout: '任务超时',
        task_execute: '任务执行超时',
        system_shutdown_restart: '系统关闭/重启',
        service_close_restart: '服务关闭/重启',


        cancel_etl_task: '取消 ETL 任务',


        pause_etl_task: '暂停 ETL 任务',

        pause_current_etl_task: '暂停当前 ETL 任务?\n\n当前批次跑完后会优雅退出, checkpoint_id 会写入 etl_progress_log, 后续可用"{resume}"按钮从该点续读.\n\n(区别于"{cancel}" — 取消会立即终止并回滚当前批次)',

        resume_pause_etl_task: '恢复暂停的 ETL 任务?\n\n将从最近一条 paused 记录的 checkpoint_id+1 行开始续读, 跳过已 COMMIT 的批次.',
        resume_etl_task: '恢复 ETL 任务',
        resume_triggered_entity_entity: '已触发 Resume: entity={entity} checkpoint={checkpoint} (从第 {line} 行开始)',
        resume_triggered_entity_entity_alt: '已触发 Resume: entity={entity} checkpoint={checkpoint} (从第 {line} 行继续)',
        copy_staging: 'COPY 暂存',
        insert_write_db: 'INSERT 写库',
        commit_submit: 'COMMIT 提交',
        meili_sync: 'Meili 同步',
        complete: '完成',
        on_truncate_clear_xrefs: '开启: TRUNCATE 同时清空 xrefs/apps (首次全量场景); 关闭: 仅清 products, 保留关联表 (单独刷新主表)',
        auto_recognized_entity_entity: '已自动识别 entity={entity}, 文件: {name}',
        file_filled_name_entity: '已填入文件: {name} (entity 需手动选择)',
        dropped_total_files_only: '本次拖入 {total} 个文件, 仅采用第一个: {name}',
        on_etl_file: '松开以填入 ETL 文件路径',

        cancel_signal_sent_code: '已发送取消信号 (码: {code}), 任务即将终止',
        // V24-F103 i18n 残留修复: 全量重建 Meilisearch 索引文案
        full_rebuild: '全量重建',
        full_rebuild_tip: '清空 Meilisearch 全部文档并从 PostgreSQL 全量同步, 与 ETL 任务互斥',
        full_rebuild_alert_title: '执行后将清空 Meilisearch 全部文档并重新同步, 期间搜索短暂不可用',
        full_rebuild_alert_desc: '适用场景: 索引结构变更后强制重建 / 数据漂移修复 / schema 字段更新后生效',
      },
      success: {
        dry_run_validation_completed: 'dry-run 校验完成',
        triggered_etl_background_execute: '已触发 ETL, 后台执行中',
        phrase_21459: '已清除',
        // V3(2026-08-25): P0 导入向导
        template_downloaded: '模板已下载 (含产品/OEM/机型 3 个工作表)',
        file_uploaded: '文件 {name} 上传成功, 已填入路径',
        entity_auto_detected: '已自动识别 {name} 文件为: {entity} (如识别错误可手动修改上方类型)'
      },
      templatetext: {
        immediately_import: '立即导入',
        execute_dry_run: '执行 dry-run',
        expand_all: '展开全部 {count} 行',
        collapse_show_front_rows: '收起 (只显示前 10 行)',
        cancel_task: '取消任务',
      },
      warning: {

      },
      reindex_confirm_body: '全量重建将清空 Meilisearch 全部文档并从 PostgreSQL 重新同步, 期间搜索将短暂不可用。是否继续?',
      danger_confirm_title: '危险操作确认',
      reindex_cancelled: '全量重建已被取消',
      reindex_failed_detail: '全量重建失败: {error}',
      reindex_done: '全量重建完成: {message}',
      reindex_busy: '已有索引重建任务在运行, 请等待完成后再触发全量重建',
      unknown_error: '未知错误',
      reindex_failed: '全量重建失败',
      skip_breakdown: '跳过/错误细分 (实时)',
      skip_total: '跳过总数',
      skip_oem_missing: 'OEM 缺失',
      skip_mr1_missing: 'MR.1 缺失',
      skip_empty_field: '字段为空',
      skip_duplicate: '重复去重',
      skip_type_mismatch: '类型不匹配',
      skip_errors: '错误数',
      skip_index_pending: '索引待同步',
      cascade_mode: 'cascade (清空关联表)',
      reindex_disabled_busy: 'ETL 任务进行中, 全量重建不可用',
    },
    alertsview: {
      page_title: '告警中心',
      btn: {
        test: '测试告警',
        rules: '告警规则'
      },
      kpi: {
        total_7d: '7 日总数',
        sent: '已发送',
        failed: '失败',
        suppressed: '已抑制',
        p0: 'P0 严重',
        p1: 'P1 数据',
        last_7d: '最近 7 天',
        send_success: '推送成功',
        send_failed: '推送失败',
        suppressed_in_window: '抑制窗口内',
        severity_p0: '严重度 P0',
        severity_p1: '严重度 P1'
      },
      filter: {
        type: '类型',
        severity: '严重度',
        status: '状态',
        all: '全部'
      },
      table: {
        title: '告警历史',
        records: '条记录',
        severity: '严重度',
        type: '类型',
        title_col: '标题',
        channel: '渠道',
        status: '状态',
        sent_at: '发送时间',
        actions: '操作',
        detail: '详情'
      },
      detail: {
        title: '告警详情',
        id: 'ID',
        severity_type: '严重度 / 类型',
        title_col: '标题',
        channel_status: '渠道 / 状态',
        sent_at: '发送时间',
        recipients: '接收人',
        error: '失败原因',
        content: '完整 Payload',
        response: '渠道响应'
      },
      rules: {
        title: '告警规则',
        empty: '暂无规则 (需在 alert_rules 表中插入或调用后端 API)',
        type: '类型',
        severity: '严重度',
        channels: '渠道',
        enabled: '启用'
      },
      test: {
        triggered_by_user: '当前用户手动触发'
      },
      history_load_failed: '告警历史加载失败',
      stats_load_failed: '告警统计加载失败, 不影响主表',
      test_alert_subject: '[Test] 手动测试告警',
      alert_disabled: '告警系统未启用 (alert.enabled=false)',
      no_channel: '无可用渠道 (请配置 alert.webhook_url 等)',
      test_sent: '测试告警已发送: {count} 个渠道成功',
      test_failed: '测试告警失败: {count} 个渠道失败',
      rule_enabled: '已启用规则 {type}',
      rule_disabled: '已停用规则 {type}',
    },
    helpview: {
      string: {
        xlsx_to: '拖拽 XLSX 到此',
        search: '搜索',
        alternative_brand_cross_references: '替代品牌厂家名 (cross_references.oem_brand), 例: Mann, Bosch, Mahle',

        product_name_e_g: '产品主名称 (例: Oil Filter, Fuel Filter), 影响前台产品页',

        product_name_model_back: '产品副名称/型号后缀 (例: OF100)',
        category_oil_fuel_air: '固定分类: hydraulic / air / fuel / oil / cabin / separator / breather / process / accessory / others, sort_order 决定前台排序',
        type_type: '类型 (Type)',
        alternative_brand_oem_number: '替代品牌 OEM 编号 (5.27M distinct), 字典化便于 typeahead 联想',
        filter_media_name_model: '滤材名称 + 型号 (2 字段字典), 例: Cellulose / A020',
        media_media: '介质 (Media)',
        machine_brand_model_name: '机器品牌 + 型号 + 名称, 按 4 大类聚合: Agriculture / Commercial / Construction / others',
        machine_model_machine: '机型 (Machine)',
        engine_brand_model: '发动机品牌 + 型号',
        engine_engine: '发动机 (Engine)',
        for_input_oem_number: '为什么输入 OEM 编号后无法搜索?',
        check_if_oem_is: '检查该 OEM 是否在产品表 oem2 字段里 (注意: 不是 cross_references.oem_brand). 前台公开页用 oemNoDisplay / oem2, 后台搜索用任意一个字段.',
        oem_yes_no_in: '检查该 OEM 是否在产品表 oem2 字段里 (注意: 不是 cross_references.oem_brand). 前台公开页用 oemNoDisplay',
        for_add_product_typeahead: '为什么新增产品时 typeahead 联想不到想要的值?',
        dictionary_is_maintained_in: '字典是后台维护的, 需先在 "字典管理" → 对应字典 → 新增 value. typeahead 只返回字典内已存在的值 (前 20 条按 sort_order 排).',
        dictionary_management: '字典管理',
        dimensions_search_h_back: '尺寸搜索 (H1 = 100) 返回 0 条结果, 但库里有这个产品?',
        dimensions_search_default_mm: '尺寸搜索默认容差 ±5mm (固定, 不可改), 即 95-105 之间. 如果产品 H1 = 110, 不会命中. 改用更小的 H1 值或精确 ID 查询.',
        etl_trigger_back_in: 'ETL 触发后卡在 reading 状态?',
        reading_phase_is_streaming: 'reading 阶段是流式 COPY 暂存, 大文件 (1M 行) 可能 30-60s. 如超过 5 分钟无进度, 检查后端日志 (output/SPIKE-REPORT-*.md) 看是否有 SQL 错误.',
        batch_delete_product: '怎么批量删除产品?',
        in_admin_product_list: '后台产品列表勾选多行 → 顶部 "批量停售" 按钮. 停售 = is_discontinued=true, 前台不展示, 历史数据保留. 如需物理删除, 走 SQL (慎用).',
        upload_image_back_frontend_sho: '上传图片后前台不显示?',
        check_product_ispublished_true: '检查 (1) 产品 isPublished=true (上架) (2) slot 1-6 范围 (3) 浏览器 console 看 OSS 预签名 URL 1 h 有效. 如过期, 重新加载产品页.',
        product_ispublished_true_listed: '检查 (1) 产品 isPublished=true (上架) (2) slot 1-6 范围 (3) 浏览器 console 看 OSS 预签名 URL 1 ',
        enter_admin: '登录',
        mode_full_load_insert: ' + 模式 (full-load / insert-only / upsert), 点 ',
        // V24-F103 i18n 残留修复: HelpView 静态文档内容 i18n 化
        page_title: '后台操作指南',
        page_subtitle: '5 个模块: 快速开始 / 字典规范 / 批量导入 / 搜索容差 / FAQ',
        quick_start_title: '1. 快速开始 (5 步入门)',
        quick_start_step1: '点击右上角“登录”，使用管理员分配给您的账号和密码登录。首次部署请先由系统管理员配置账号。',
        quick_start_step2: '字典管理 → 8 个字典先 seed 数据 (首次部署): 走 spike-test/_seed_dict_*.py 6 个脚本',
        quick_start_step3: 'ETL 触发 → 选择 products.xlsx / xrefs.xlsx / apps.xlsx, 推荐"全量"模式触发',
        quick_start_step4: '产品管理 → 用 8 字段 / OEM 查询 / 批量粘贴查询, 命中产品进入详情',
        quick_start_step5: '产品详情页支持上传 6 张图 (slot 1-6) + 编辑 7 分区字段 (后台产品表单)',
        dict_norms_title: '2. 字典使用规范 (8 个)',
        dict_norms_desc: '字典 = 后台可维护的标准值集合. 前台 typeahead / 后台表单 / 公开搜索均从字典取, 保证全站一致.',
        col_dict: '字典',
        col_field: '引用字段',
        col_desc: '说明',
        col_unit: '单位',
        col_example: '示例',
        dict_drag_tip: '💡 拖拽排序: 字典管理页每行的 ≡ 按钮, sort_order 持久化, 前台展示按 sort_order 升序.',
        batch_import_title: '3. 批量导入流程 (XLSX 拖拽)',
        batch_import_step1: '准备 Excel: products / xrefs / machine_applications 三张表 (列名见 ETL 触发页)',
        batch_import_step2: 'ETL 触发页 → 拖入 XLSX 文件 → 自动识别 entity + 模式 (推荐 full-load 全量, insert-only 仅新增)',
        batch_import_step3: '进度条 5 阶段: reading → staging → inserting → committing → meili-sync, 任一阶段失败可暂停/恢复',
        batch_import_step4: '完成后会在 etl_progress_log 写一行 (含 read/stage/inserted/skipped/missing_oem/error 计数)',
        batch_import_step5: '后台产品管理用"搜索"验证导入数据是否可查',
        batch_import_perf: '⚠ 性能: 1M products 全量约 2-3 分钟, 5M xrefs 约 5-8 分钟, 1M apps 约 2 分钟 (PG 本地测试数据)',
        search_tolerance_title: '4. 搜索容差 (±5mm 固定)',
        search_tolerance_desc: '尺寸字段 (H1-H4 / D1-D4) 搜索默认 ±5mm 容差, 即 H1=100 命中 H1∈[95,105] 的所有产品。后端 AdminProductService 已 hardcode tolerance=5, 前端不暴露切换.',
        search_tolerance_combo: '多字段组合走 AND 关系 (收窄), 单字段命中即返回 (公开搜索 8 字段同时支持).',
        field_help_title: '字段说明 (常用 10 个)',
        field_help_tip: '完整字段说明见后台产品表单每个字段后的 ? 图标 (鼠标悬停).',
        faq_title: '5. 常见问题 (FAQ)',
        footer: 'SakuraFilter 后台 · 帮助文档',
      },
      title: {
        start: '快速开始',
        en_v4: '字典使用规范',
        batch_import: '批量导入',
        search_v2: '搜索容差',
        common: '常见问题',
      },
    },
    machinesview: {
      error: {




      },
      label: {



        category: '分类',

      },
      placeholder: {

        e_g_empty: '例: 0 451 103 001 (可空)',
        e_g_tractor_x: '例: Tractor X300 (可空)',
        select: '选择 4 大类之一',
      },
      string: {
        add_machine_model: '新增机型',
        unique_3_fields: '3 字段组成 UNIQUE 索引, 任一字段可空',
      },
      success: {




      },
      title: {
        add_machine_model: '新增机型',
        edit_machine_model: '编辑机型',
      },
      warning: {
        machine_model_brand_cannot_be: '机型品牌不能为空',
        machine_model_brand_length: '机型品牌长度不能超过 200',

      },
      // P1 Task 3: 三级树 + 批量绑定按钮文案
      btn: {
        view_tree: '查看三级树',
        batch_bind_mr1: '批量绑定 MR.1',
        // 阶段 4: 正式机型启停入口
        oem_toggle: '正式机型启停',
      },
      // 阶段 4: 正式 OEM 机型启停对话框
      oem_toggle: {
        title: '正式机型启停 (目录展示)',
        hint: '停用后公开机型目录、筛选与联想不再展示该机型; 记录保留, 可随时恢复。',
        search_placeholder: '搜索品牌 / 型号 / 名称',
        enabled: '启用',
        disabled: '停用',
        enable: '启用',
        disable: '停用',
        enabled_tip: '已启用, 公开页面将立即展示',
        disabled_tip: '已停用, 公开页面将立即隐藏',
      },
      // P1 Task 3: 三级树对话框文案
      tree_dialog: {
        title: '机型三级树 (Category → Brand → Model)',
        node_count: '共 {count} 个机型',
      },
      // P1 Task 3: 批量绑定对话框文案
      bind_dialog: {
        title: '批量绑定 MR.1 到机型',
        label_machine: '机型',
        label_mr1_list: 'MR.1 列表 (每行一个)',
        label_replace: '绑定模式',
        replace_append: '追加 (保留已有绑定)',
        replace_replace: '替换 (清除已有绑定)',
        placeholder_mr1: '粘贴 MR.1 编号, 每行一个',
        submit: '提交绑定',
        result_title: '绑定结果',
        result_bound: '成功绑定',
        result_skipped: '已跳过 (已存在)',
        result_removed: '已移除',
        result_not_found: '不存在的 MR.1 ({count})',
        success: '绑定完成',
        partial: '部分成功',
        error_machine_required: '请选择机型',
        error_mr1_empty: 'MR.1 列表不能为空',
      },
      col_brand: '品牌',
      col_model: '型号',
      col_name: '名称',
      col_category: '分类',
      category_hint: 'P2.3: 4 大类 (Agriculture/Commercial/Construction/others) 用于前台按场景聚合品牌',
    },
    mediasview: {
      error: {



      },
      label: {
        media_name: 'Media 名称',
        media_model: 'Media 型号',

      },
      placeholder: {
        search_media_name_or: '搜索 Media 名称或型号',
        e_g_cellulose_synthetic: '例: Cellulose / Synthetic / Carbon',
        e_g_m_m: '例: 5μm / 10μm (可空)',
      },
      string: {
        add_media: '新增介质',
        uniqueHint: '可空; (name, model) 二者组成 UNIQUE 索引',
      },
      success: {





      },
      title: {
        add_media: '新增 Media',
        edit_media: '编辑 Media',
      },
      warning: {
        media_name_cannot_be: 'Media 名称不能为空',
        media_name_length: 'Media 名称长度不能超过 100',

      },
    },
    oembrandsview: {
      export_csv: '导出 CSV',
      import_csv: '导入 CSV',
      import_done: '导入完成',
      export_failed: '导出失败, 请稍后重试',
      import_failed: '导入失败, 请检查文件格式 (每行: 品牌[,排序[,deleted]])',
      import_partial_fail: '部分行导入失败',
      error: {

      },
      label: {


      },
      placeholder: {
        search_brand: '搜索品牌',

      },
      string: {



        add_brand: '新增品牌',


      },
      success: {





      },
      title: {

        add_oem_brand: '新增 OEM 品牌',
        edit_oem_brand: '编辑 OEM 品牌',
      },
      warning: {
        brand_cannot_be_empty: '品牌名不能为空',
        brand_length: '品牌名长度不能超过 100',
      },
    },
    oemno3sview: {
      label: {
        oem3: 'OEM 3',
      },
      error: {





      },
      placeholder: {
        search_oem: '搜索 OEM 3',
        e_g: '例: 11427622448',
      },
      string: {
        add_oem: '新增 OEM 3',
      },
      success: {





      },
      title: {
        add_oem: '新增 OEM 3',
        edit_oem: '编辑 OEM 3',
      },
      warning: {
        oem_cannot_be_empty: 'OEM 3 不能为空',
        oem_length: 'OEM 3 长度不能超过 200',

      },
    },
    orphansview: {
      title: '孤儿机型管理',
      hint: '以下机型未关联任何产品。手动关联后即进入产品详情「适配机型」列表。',
      search_placeholder: '搜索品牌 / 型号 / 名称',
      total_orphans: '孤儿总量 {total}',
      filtered: '已过滤: {keyword} ({total})',
      col: {
        id: 'ID',
        brand: '机型品牌',
        model: '机型型号',
        model_name: '机型名称',
        category: '类别',
        created_at: '创建时间',
      },
      action: {
        link: '关联',
      },
      dialog: {
        title: '关联到产品',
        linked_success: '已关联: {mr1}',
        search_product: '搜索产品 (OEM / MR1)',
        search_placeholder: '输入 OEM 或 MR.1 搜索',
        col_id: 'ID',
        col_mr1: 'MR.1',
        select_hint: '从下方选择产品后点击「确认关联」',
        confirm_link: '确认关联',
      },
      error: {
        load_failed: '孤儿列表加载失败',
        select_product: '请先选择产品',
        link_failed: '关联失败',
      },
      success: {
        linked: '已关联: {mr1}',
      },
    },
    perfview: {
      label: {
        pause_auto_refresh: '暂停自动刷新',
        on_auto_refresh: '开启自动刷新',
        refresh: '刷新间隔',
      },
      string: {
        total_requests: '总请求数',
        error_rate_label: '错误率',
        sample_time: '采样时间',
        health_probe: '健康探针',
        current_token: '当前 Token',
        source_data: '数据来源',
        operator: '操作员',
        token_not_found_auth: 'Auth 配置中未找到 Token',
        perf_ring_buffer_tip: '环形缓冲区：最近 {sec}s 采样',
        p_ms_ms_ms: 'P95 = {ms}ms (≥1000ms 严重)',
        p_ms_ms_ms_v2: 'P95 = {ms}ms (≥500ms 警告)',
        error_rate_pct_critical: '错误率 = {pct}% (≥10% 严重)',
        error_rate_pct_warning: '错误率 = {pct}% (≥5% 警告)',

        en_v5: '就绪',
        downgrade: '降级',

        refresh_failed: '刷新失败',
        subtitle: 'P5.5 后端性能埋点 — P50/P95/P99 + 错误率 + 健康探针 + Token 轮转状态',
        response_time: '响应时间 (最近 {count} 条样本)',
        p50_median: 'P50 (中位数)',
        error_requests: '错误请求',
        token_rotation: 'X-Admin-Token 轮转状态',
        token_preview: '{prefix}…({len} 字)',
        previous_token_len: '{len} 字 (过渡期)',
        no_previous_token: '无 (稳定期)',
        last_rotated: '上次轮转时间',
      },
      templatetext: {
        pause_v2: '⏸ 暂停',
        refresh_v2: '刷新中…',
        refresh: '↻ 刷新',
        alert: '⚠ 严重告警',
        warning: '⚠ 警告',

        en: '存活',

        en_appsettings_json: 'appsettings.json (兜底)',
        db_load: 'DB (已加载)',
      },
    },
    productformview: {
      confirm: {
        oem3_switch_title: '切换主图 OEM 3',
        oem3_switch_body: '切换 OEM 3 将导致现有主图 (关联 OEM 3: {oem3}) 不再匹配。\n'
          + '旧主图不会自动删除, 重新上传会以新 OEM 3 命名写入新文件。\n'
          + '是否继续切换?',
        continue_switch: '继续切换',
      },
      error: {
        data_has_been_modified_by: '数据已被其他管理员修改, 请刷新后重试',
        product_already_exists_please: '产品已存在, 请检查 OEM 号',
        anchor_required: '请至少填写 OEM 2、MR.1 或一条交叉引用 OEM NO.3',
        conflict_xref_occupied: '该编号已被既有产品用作交叉引用 OEM NO.3，不能重复建档，请核对 OEM 号',
        conflict_mr1_occupied: '该 MR.1 已关联到其他产品，请更换 MR.1 或核对 OEM 号',
        mr1_or_oem2_required: 'MR.1 与 OEM 2 至少填写一项',
        mr1_format: 'MR.1 必须为 1-10 位字母/数字/下划线/连字符',
        load_failed: '产品加载失败',
        validation_failed: '表单校验未通过，请检查 MR.1 格式或必填项',
        oem_no1_missing: 'OEM NO 1 缺失，无法上传图片',
        slot_out_of_range: '详情图 slot 必须在 2-6 之间 (当前 {slot})',
        image_upload_failed: '产品已创建，但图片上传失败，请在目录编辑抽屉中重试',



      },
      label: {



        oem_required: 'OEM 2',

        remark: '备注',




        bypass_valve_lr: '旁通阀 LR',
        bypass_valve_hr: '旁通阀 HR',

        collapse_pressure_bar: '破裂压力 (bar)',



        master_box_qty: '母箱数量',
        master_carton_kg: '母箱重 (kg)',
        master_carton_length_mm: '母箱长 (mm)',
        master_carton_width_mm: '母箱宽 (mm)',
        master_carton_height_mm: '母箱高 (mm)',
        master_box_volume_m: '母箱体积 (m³)',
      },
      placeholder: {


        brand_input_auto: '品牌 (输入自动补全)',
        oem_input_auto: 'OEM 3 (输入自动补全)',

        input_auto_name_model: '输入自动补全 (name/model OR 匹配)',


        brand_required: '品牌 (必填)',
        model_required: '型号 (必填)',


        engine_model: '发动机型号',
      },
      string: {
        by_modify: '已被修改',
        by_user_modify: '已被其他用户修改',
        slot_slot_uploaded: '详情图 slot {slot} 上传成功',
        slot_slot_deleted: '详情图 slot {slot} 已删除',
        edit_product_id: '编辑产品 #{id}',
        product_not_found: '产品不存在',
        cross_reference_count: '② 交叉引用 ({count})',
        machine_applications_count: '⑥ 适用车型 ({count})',
        add_xref: '+ 添加交叉引用',
        add_machine_app: '+ 添加车型',
        back_to_list: '返回列表',
        load_failed_subtitle: '无法加载产品数据, 请重试或返回列表',
        restore: '恢复',
        discard: '放弃',
        conflict_recover_title: '数据冲突恢复',
        restore_draft: '恢复草稿',
        discard_draft: '放弃草稿',
        draft_confirm_body: '检测到本地草稿 (您之前填写的数据), 是否恢复?'
          + '点击"恢复"将用草稿覆盖当前表单, 点击"放弃"将加载服务器最新数据',
        full_product_info: '完整产品信息',
      },
      success: {
        saved: '已保存',
        created: '已创建',
        oem3_switched: '已切换 OEM 3, 请重新上传主图以匹配新关联',
        draft_restored: '已恢复本地草稿, 请检查后重新保存',
        draft_discarded: '已放弃本地草稿, 加载服务器最新数据',
        main_image_staged: '主图已暂存，将随产品一起保存',
        main_image_uploaded: '主图上传成功',
        main_image_deleted: '主图已删除',
        detail_image_staged: '详情图 slot {slot} 已暂存，将随产品一起保存',
        dim_line_on: '已开启尺寸标注线',
        dim_line_off: '已关闭尺寸标注线',
      },
      templatetext: {
        add_product: '新增产品',
      },
      title: {
        basic_info: '基础信息',
        dimensions_mm: '③ 尺寸 (mm)',

        image: '⑦ 图片 (1-6 槽位)',
      },
      warning: {
        please_first_save_product_then: '请先保存产品再上传图片',
        select_oem3_first: '请先选择主图关联的 OEM 3',
      },
      mr1_pending: '待客户定义，当前流程不填写',
      mr1_optional: '可选，1-10 位字母/数字/下划线/连字符',
      raw_hint_ratio: '原始值，如 1/2',
      raw_hint_na: '原始值，如 N/A',
      raw_hint_bar: '原始值，如 1.2 bar',
      main_image_title: '主图 (按 OEM 3 命名, slot=1)',
      linked_oem3: '关联 OEM 3:',
      select_oem3: '选择 OEM 3',
      overlay_dimension: '叠加尺寸标注线 (D1 × H1)',
      delete_main_image: '删除主图',
      detail_image_title: '详情图 (按产品锚点共享, slot 2-6)',
      dimension_line: '标注线',
    },
    productname1sview: {
      error: {

      },
      label: {


      },
      placeholder: {
        search_product_name: '搜索产品名 1',
        e_g_oil_filter: '例: OIL FILTER',
      },
      string: {
        add_product: '新增产品名 1',
      },
      success: {





      },
      title: {

        add_product: '新增产品名 1',
        edit_product: '编辑产品名 1',
      },
      warning: {
        product_name_cannot_be: '产品名 1 不能为空',
        product_name_length: '产品名 1 长度不能超过 200',
      },
    },
    productname2sview: {
      error: {




      },
      label: {

      },
      placeholder: {
        search_product_name: '搜索产品名 2',
        e_g_spin_on: '例: SPIN-ON',
      },
      string: {
        add_product: '新增产品名 2',
      },
      success: {





      },
      title: {
        add_product: '新增产品名 2',
        edit_product: '编辑产品名 2',
      },
      warning: {
        product_name_cannot_be: '产品名 2 不能为空',
        product_name_length: '产品名 2 长度不能超过 200',

      },
    },
    productsview: {
      aria: {
        oem_search: 'OEM 2 搜索',
        mr_search: 'MR.1 搜索',
        product_name_search: '产品名搜索',
        filter_by_type: '按类型筛选',
        oem_batch_search: 'OEM 3 批量搜索',
      },
      label: {
        old_value: '原值',



        discontinued: '停售',
        update: '更新',
        action: '操作',

        field: '字段',
        value: '新值',
      },
      placeholder: {

        oem_batch_count: 'OEM 3 批量',



        efficiency: '效率',




      },
      string: {
        all_columns: '全部列',
        columns: '核心列',
        load_failed: '产品列表加载失败',
        typeahead_failed: '联想加载失败，可继续手动输入并筛选',
        legacy_product_readonly: '该产品为旧版兼容数据，未纳入正式 OEM 目录，暂不支持在此编辑；请通过正式导入或目录维护。',
        cat_img_load_failed: '加载目录图片失败',
        cat_img_saved: '目录图片已保存',
        cat_img_save_failed: '目录图片保存失败',
        cat_img_deleted: '目录图片已删除',
        cat_img_delete_failed: '目录图片删除失败',
        cat_edit_load_failed: '加载目录编辑数据失败',
        cat_override_saved: '目录覆盖值已保存',
        cat_override_conflict: '目录已被其他用户修改，请关闭后重新打开再保存',
        cat_override_save_failed: '目录覆盖值保存失败',
        history_load_failed: '历史加载失败',
        compare_min: '请至少选择 2 个 OEM 目录记录进行对比',
        compare_max: '最多只能对比 6 个 OEM 目录记录',
        placeholder_mr1: 'MR.1（待客户定义）',
        text_fields: '文本字段',
        size_range: '尺寸范围 (mm)',
        tolerance_mm: '容差 (mm):',
        // 🔧 fix(2026-12-09 en-US 残留审计): 分页脚注原为模板字符串硬编码中文
        //   `共 ${total} 条` / `约 ${total} 条 (估计值)`, 英文模式下直接显示中文。
        total_exact: '共 {total} 条',
        expandedPairs: '按品牌↔号码展开 {rows} 行（{products} 个产品）',
        hiddenPairs: '另有 {count} 个配对超出单产品 30 行上限未展开',
        viewAllPairs: '查看全部配对（{count}）',
        allPairsTitle: '全部配对（OEM NO.1：{oem}）',
        allPairsTotal: '共 {total} 条配对，按品牌 ↔ 号码一行一个展示',
        total_estimated: '约 {total} 条 (估计值)',
        machine_app: '车型适配',
        clear: '清空',
        apply: '应用',
        no_oem2_hint: '本次三份导入文件均未提供 OEM 2',
        no_media_model_hint: '原始三张表均未提供 MediaModel，仅可通过目录编辑补充',
        edit_override_title: '编辑 OEM 目录覆盖值',
        anchor_readonly_hint: 'OEM NO 1 是唯一锚点，只读；MR.1 可在下方单独设置并保存。',
        mr1_edit_placeholder: '留空表示不设置 MR.1',
        mr1_edit_hint: 'MR.1 单独保存，不影响覆盖值；留空后保存即解除当前映射。',
        mr1_save: '保存 MR.1',
        mr1_saved: 'MR.1 已保存',
        mr1_save_failed: 'MR.1 保存失败',
        mr1_format_invalid: 'MR.1 格式必须为 1-10 位字母/数字/下划线/连字符',
        mr1_conflict: '该 MR.1 已被其他 OEM 编号占用',
        tab_basic: '基础信息',
        product_name_1: '产品名 1',
        tab_dimensions: '尺寸',
        tab_performance: '性能',
        remark: '备注',
        tab_images: '图片',
        image_slot: '图片 {slot}',
        no_image: '暂无图片',
        save_reason: '保存原因',
        save_reason_placeholder: '请说明本次人工覆盖原因',
        save_override: '保存覆盖值',
        col_type: '类型',
        history_start: '开始',
        history_end: '结束',
        history_count: '条数',
        history_total: '共 {total} 条',
        history_page_hint: '(本页 {shown} / 限制 {limit})',
        loading_dots: '加载中...',
        reset: '重置',
        no_history: '暂无历史',
        no_field_change: '无字段级变更',
        load_more: '加载更多',
        all_loaded: '已到底',
      },
      success: {
        discontinued_v2: '已停售',

      },
      title: {
        filter: '高级筛选',
        en_v6: '变更历史',
      },
      warning: {

        please_select_pcs_product: '请选择 2-6 个产品',
        at_most_compare_pcs: '最多对比 6 个',
      },
    },
    typesview: {
      error: {



      },
      label: {

      },
      placeholder: {
        search_type: '搜索 Type',
        e_g_oil_fuel: '例: hydraulic / air / fuel / oil / cabin / separator / breather / process / accessory / others',
      },
      string: {
        add_type: '新增 Type',
        source_name_table: '名称表精确命中',
        source_regex: '正则兜底',
        source_prefix: 'OEM 前缀家族共识',
        source_unclassified: '待裁决',
        source_unknown: '未知',
        reason_name_missing: '三源皆无名称',
        reason_name_generic: '名称不含品类词',
        hint_name_missing: '需补产品名(含品类)',
        hint_name_generic: '需把名称改成具体品类',
        need_manual: '需人工裁决',
        export_failed: '导出失败, 请稍后重试',
        families_refreshed: '分类派生已重跑，本次变更 {count} 个产品',
        families_refresh_failed: '重跑分类派生失败, 请稍后重试',
        basis_title: '产品分类依据',
        basis_summary: '共 {total} 个产品 · 名称表 {nameTable} · 正则 {regex} · 前缀推断 {prefix} · 待裁决 {unclassified}',
        counting: '统计中…',
        no_summary: '未取到分类统计',
        unclassified_reason_label: '待裁决原因:',
        basis_paragraph1: '产品族按「名称表（717 条人工裁决）→ 正则兜底 → OEM 前缀家族共识（前缀 ≥90% 一致且样本 ≥30）」三级派生。下面这些产品三级链路都没给出结论，因此保持「其他」，不做强行归类。',
        basis_paragraph2a: '已核对源文件：它们的共同特征是',
        basis_paragraph2b: '类型证据为零',
        basis_paragraph2c: '——名称只有 Filter / Complete Filter，无规格、无机型适配；这不是"源表混入竞品编号"（自引用、无 HIFI 品牌在正常数据里同样普遍）。',
        basis_paragraph3: '要归类只需按「源表行号」在 OEM NUMBER0827.xlsx 补齐名称或手工指定分类，重跑派生即可自动归位。',
        export_csv: '导出待裁决清单 (CSV)',
        refresh_families: '重跑分类派生',
        refresh_families_hint: '补录名称或在产品管理里改过名字后点这里，未归类会自动归位',
        col_oem: 'OEM 号',
        col_product_name: '产品名',
        no_name: '(无名称)',
        col_reason: '缺失原因',
        col_source_row: '源表行号',
        col_brands: '涉及品牌',
        col_brand_count: '品牌数',
        col_xref_rows: '交叉引用',
        col_app_rows: '机型适配',
        col_spec: '规格',
        spec_missing: '缺失',
        spec_present: '有',
        footer_hint: '仅展示前 200 条（共 {total} 条）。来源视图 catalog.unclassified_products；源表行号已核对 OEM NUMBER0827.xlsx 可精确定位。',
      },
      success: {




        sort_order_saved_frontend: '排序已保存, 前台产品页 P2.3 立即生效',
      },
      title: {
        add_type: '新增 Type',
        edit_type: '编辑 Type',
      },
      warning: {
        type_cannot_be_empty: 'Type 不能为空',
        type_length: 'Type 长度不能超过 50',
      },
    },
    usersview: {
      label: {
        user_list: '用户列表',
        login_audit: '登录审计',

        password: '密码',



        enable_status: '启用状态',
        password_v2: '新密码',
      },
      placeholder: {
        login_username: '登录用户名',


      },
      string: {

        password_of_user_has: '已重置 {user} 的密码',
        admin_admin: '管理员 (admin)',
        action_operator: '操作员 (operator)',
        read_only_viewer: '只读 (viewer)',
        jwt_admin_only: 'JWT 鉴权 · 仅 admin 角色可管理',
        col_username: '用户名',
        col_role: '角色',
        col_email: '邮箱',
        col_status: '状态',
        col_last_login: '最后登录',
        col_created: '创建时间',
        active: '启用',
        inactive: '禁用',
        reset_password: '重置密码',
        no_users: '暂无用户数据',
        col_login_time: '登录时间',
        col_result: '结果',
        col_fail_reason: '失败原因',
        result_success: '成功',
        result_fail: '失败',
        no_audit: '暂无审计数据',
        create: '创建',
        confirm_reset: '确认重置',
      },
      success: {
        user_created: '用户已创建',
        user_updated: '用户已更新',

        logout: '已退出登录',
      },
      title: {
        add_user: '新增用户',
        edit_user_user: '编辑用户: {user}',
        reset_password_user: '重置密码: {user}',
      },
      warning: {
        password_at_least_pcs: '密码至少 8 个字符',
        password_at_least_pcs_v2: '新密码至少 8 个字符',
        username_cannot_be_empty: '用户名不能为空',
      },
    },
    // V24-F72: 补充 errorview aria key (AdminErrorView 用)
    errorview: {
      aria: {
        trigger_test_error: '触发测试错误',
      },
      string: {
        breadcrumbs_label: '面包屑 ({count})',
        subtitle: '批次 6c — 前端错误监控 (离线优先, localStorage 持久化, 最多 200 条)',
        trigger_test_error: '触发测试错误',
        trigger_promise: '触发 Promise 拒绝',
        trigger_message: '触发消息',
        refresh: '↻ 刷新',
        export_json: '导出 JSON',
        clear: '清空',
        clear_confirm_title: '清空确认',
        clear_confirm_body: '确认清空所有错误日志? 此操作不可恢复。',
        clear_confirm_ok: '确认清空',
        auto_refresh_interval: '自动刷新间隔',
        manual: '手动',
        total: '总计',
        level: '级别:',
        filter_by_level: '按级别筛选',
        all: '全部',
        search_placeholder: '搜索 message / type / tags…',
        search_aria: '搜索错误',
        showing: '显示 {shown} / {total}',
        no_events: '暂无错误日志',
        select_hint: '← 选择左侧事件查看详情',
        copy_json: '复制 JSON',
        time: '时间:',
        type: '类型:',
      },
    },
    // 2026-08-01: AdminXrefReorderView i18n 化 (V24-F86 页面补充)
    xrefreorder: {
      page_title: 'OEM 白名单管理',
      page_subtitle: '拖拽调整白名单内 OEM 3 优先展示顺序 (数值越小越靠前, 类竞价排名) · 自动保存 · 冲突时刷新重试 · 仅显示已加入白名单的产品',
      brand_label: '品牌 ({count})',
      add_brand: '+ 新增',
      brand_whitelist_count: '白名单 {count} / 共 {total} 条 · brand sort: {sortOrder}',
      brand_drag_hint: '拖动 ⋮⋮ 调整品牌展示顺序 (搜索时暂停拖动)',
      pin_brand: '置顶品牌 {brand}',
      show_more_brands: '显示更多 ({shown}/{total})',
      success_brand_order: '品牌顺序已保存',
      err_save_brand_order: '保存品牌顺序失败',
      field_brand_existing: '本品牌已有',
      brand_existing_placeholder: '🔍 在本品牌已有产品中搜索 OEM 3 / MR.1',
      brand_existing_no_data: '该品牌暂无产品, 可用下方"关联产品"搜索添加',
      brand_existing_hint: '选中后自动带出产品与 OEM 3；要添加不在列表中的产品, 用下方"关联产品"搜索',
      brand_existing_whitelisted: '已在白名单',
      no_brand_data: '无品牌数据',
      select_brand_placeholder: '请选择品牌',
      total_info: '(共 {total} 条, 第 {page}/{totalPages} 页)',
      search_placeholder: '搜索白名单内 OEM 3 号',
      add_to_whitelist: '添加到白名单',
      save_order: '保存排序',
      mr1_label: 'MR.1: {mr1}',
      unpublished: '未上架',
      sort_label: 'sort: {sortOrder}',
      edit: '编辑',
      remove_from_whitelist: '从白名单移除',
      empty_no_whitelist: '当前品牌尚未维护白名单, 点击"添加到白名单"选择需要优先展示的产品',
      empty_select_brand: '请从左侧选择品牌',
      dialog_add_title: '添加到白名单',
      dialog_edit_title: '编辑 OEM 3',
      field_current_brand: '当前品牌',
      field_product: '关联产品',
      product_placeholder: '🔍 搜索产品 (输入 MR.1 / 产品名 / OEM 号)',
      field_oem_no3: 'OEM 3 号',
      field_oem2: 'OEM 2',
      field_machine_type: '机型类型',
      field_is_published: '是否发布',
      dialog_add_hint: '提示: 提交后该产品将自动加入白名单 (sort_order = 当前最大值 + 1), 排到白名单末尾, 可拖拽调整顺序',
      cancel: '取消',
      save: '保存',
      add_brand_dialog_title: '新增品牌',
      field_brand_name: '品牌名',
      brand_name_placeholder: '输入品牌名 (如 BOSCH, DONALDSON)',
      add_brand_hint: '提示: 新增后品牌将加入字典, 排到列表末尾; 之后可在该品牌下"添加到白名单"选择产品',
      err_load_brands: '加载品牌列表失败',
      err_load_oem_list: '加载 OEM 3 列表失败',
      success_saved_order: '已保存 {count} 条 OEM 3 排序',
      warn_item_deleted: 'OEM 3 {oemNo3} 已被他人删除, 已自动刷新列表, 请重新拖拽',
      conflict_message: 'OEM 3 排序已被其他用户修改, 已自动重试仍失败, 请刷新后手动重试。是否立即刷新?',
      conflict_title: '排序冲突',
      refresh: '刷新',
      err_save_order: '保存排序失败',
      err_load_detail: '加载详情失败',
      err_select_product: '请选择关联产品',
      err_oem_brand_required: 'oemBrand 必填',
      err_oem_no3_required: 'oemNo3 必填',
      success_added: '已添加到白名单',
      success_edited: '编辑成功',
      err_conflict: '冲突, 请刷新重试',
      err_save_failed: '保存失败',
      confirm_remove_message: '确认从白名单移除 OEM 3 "{oemNo3}"? (产品本身不会被删除, 仅不再优先展示)',
      remove: '移除',
      success_removed: '已从白名单移除',
      err_remove_failed: '移除失败',
      err_brand_name_required: '请输入品牌名',
      success_brand_restored: "品牌 '{brand}' 已恢复",
      success_brand_added: "品牌 '{brand}' 已新增",
      err_brand_exists: '品牌已存在',
      err_add_brand_failed: '新增品牌失败',
      // V3(2026-08-24): 品牌搜索 + 软删
      brand_search_placeholder: '搜索品牌...',
      no_brand_match: '无匹配品牌',
      remove_brand_title: '移除品牌',
      remove_brand: '移除品牌',
      confirm_remove_brand: '确认移除品牌 "{brand}"? (软删除, 不影响产品数据; 之后用同名"新增品牌"可恢复)',
      success_brand_removed: "品牌 '{brand}' 已移除",
      err_remove_brand_failed: '移除品牌失败',
      // V3(2026-08-24): 产品搜索 UX 强化
      product_no_data: '未找到匹配产品, 换个关键词试试',
      product_auto_hint: '选择产品后自动填入 OEM 3 / OEM 2, 可手动修改',
    },
    // 2026-08-01: AdminApiDocsView i18n 化 (批次 6d 页面补充)
    apidocs: {
      page_title: 'API 文档',
      subtitle_batch: '批次 6d — OpenAPI 3.0 浏览器',
      subtitle_source: '· 实时拉取自 /swagger/v1/swagger.json',
      loading: '加载中…',
      refresh: '↻ 刷新',
      stat_modules: '模块数',
      stat_endpoints: '端点数',
      stat_schemas: '数据模型',
      filter_module_aria: '按模块筛选',
      filter_all_modules: '全部模块',
      search_placeholder: '搜索路径 / 方法 / 摘要…',
      search_aria: '搜索端点',
      showing_count: '显示 {shown} / {total}',
      retrying: '重试中…',
      retry: '重试',
      endpoint_count: '({count} 端点)',
      copy_curl_aria: '复制 {method} {path} 的 cURL',
      no_matching_endpoints: '无匹配的端点',
      err_swagger_unavailable: 'Swagger 不可用, 尝试回退',
      err_swagger_and_local_unavailable: 'Swagger 不可用, 且本地 openapi.json 也无法访问',
      err_swagger_and_openapi_failed: 'Swagger 与 openapi.json 均加载失败',
    },
    oemcatalogcompareview: {
      load_failed: 'OEM 目录对比加载失败',
      back_to_products: '返回产品管理',
      title: 'OEM 目录批量对比',
      matched: '{matched} / {total} 个目录记录已匹配',
      need_two: '至少需要选择 2 个 OEM 目录记录才能开始对比。',
      not_found: '未匹配 {count} 个 OEM 编号',
      need_two_matched: '当前只匹配到 {count} 个目录记录，至少需要 2 个匹配项才能对比。',
      field_image: '产品主图',
    },
    oemqualityview: {
      load_failed: '数据质量加载失败，请稍后重试',
      title: 'OEM 数据质量',
      subtitle: '只读查看导入异常，不自动补全 OEM NO 1。',
      batch: '批次',
      only_format_diff: '仅格式差异',
      real_conflict: '真实值冲突',
      conflict_type: '冲突分类',
      tab_xref: 'OEM 交叉号',
      tab_spec: '产品规格',
      tab_app: '车型应用',
      filter_source: '来源',
      apply: '应用',
      col_candidates: '候选值',
      col_category: '分类',
      col_field: '字段',
      col_source_row: '来源行',
      col_spec_conflict: '规格冲突',
      conflict_total: '共 {total} 条，保留全部候选值。',
      col_raw: '原始数据',
      col_time: '时间',
      col_source: '来源',
      col_missing_oem: '缺失 OEM NO 1',
      col_issue: '问题',
      missing_total: '共 {total} 条，需人工确认后才能回填。',
    },
    oemcatalogview: {
      unavailable: 'OEM 目录暂不可用',
      detail_load_failed: '加载 OEM 详情失败',
      xref_load_failed: '加载交叉号失败',
      machine_load_failed: '加载机型适配失败',
      title: '产品管理',
      subtitle: '以 OEM NO 1 为唯一锚点；当前正式数据只读，MR.1 尚未定义。',
      search_placeholder: '搜索 OEM NO 1 或产品名称',
      sum_spec: '有规格',
      sum_xref: '交叉号',
      sum_machine: '机型适配',
      sum_mr1: 'MR.1 映射',
      sum_batch: '发布批次',
      col_xref: '交叉号',
      col_machine: '机型',
      col_conflict: '冲突',
      col_product_name: '产品名',
      col_oem_brand: 'OEM 品牌',
      col_source_row: '来源行',
      col_merged_rows: '合并行数',
      col_machine_brand: '机器品牌',
      col_machine_model: '机器型号',
      col_model_name: '车型名',
      col_engine_brand: '发动机品牌',
      col_engine_model: '发动机型号',
      col_production_date: '生产日期',
      col_power: '功率',
      tab_machine: '机型适配',
      mr1_empty: 'MR.1 当前为空',
      currently_empty: '当前为空',
      detail_title: 'OEM 目录详情',
      readonly_alert: '当前产品管理以 OEM NO 1 为锚点，只读展示；MR.1 待客户定义后再补录。',
      spec_conflict_alert: '存在 {count} 个规格字段冲突，需保留来源核验。',
      spec_title: '规格',
    },
    sitecontentview: {
      logo_placeholder: 'https://.../logo.png (留空用默认)',
      about_placeholder: '公司介绍 / 业务说明',
      contact_placeholder: '联系方式 / 地址 / 邮箱 / 电话',
      news_title_placeholder: '新闻标题',
      news_date_placeholder: '发布日期',
      news_body_placeholder: '新闻正文',
    },
    storageview: {
      minio: 'MinIO (自托管)',
      oss: '阿里云 OSS',
      r2: 'Cloudflare R2 (推荐外贸)',
      cdn_placeholder: 'https://img.yoursite.com (可选, CDN 加速)',
      r2_placeholder: 'https://pub-xxx.r2.dev (可选)',
    },
  },

  common: {

    field: {

      soft_delete_confirm: ' 吗? (软删除, 可在',

      slot_must_be_1_to_6: ', 必须在 1-6 之间',

      d7_thread: 'D7 螺纹',

      d8_thread: 'D8 螺纹',

      oem_brand: 'OEM 品牌',

      invalid_slot: 'Slot 非法: ',

      no_cancel: '不取消',

      unlimited: '不限',

      product_name: '产品名',

      e_g_bosch: '例: BOSCH',

      full_name: '全名',

      all: '全部',

      other_reason: '其他原因',

      packaging: '包装',

      check_valve_count: '单向阀数',

      engine_brand: '发动机品牌',

      publish: '发布',

      cancel: '取消',

      performance: '性能',

      drag_to_sort: '拖动以排序',

      search_any_field: '搜索任一字段',

      fault: '故障',

      ready: '就绪',

      efficiency_1: '效率 1',

      efficiency_2: '效率 2',

      bypass_pressure: '旁通压力',

      bypass_valve_count: '旁通阀数',

      downgrade: '降级',

      no_active_task_to_cancel: '无活跃任务可取消',

      detecting: '检测中',

      mode: '模式',

      temperature_range: '温度范围',

      user_cancelled: '用户主动取消',

      username: '用户名',

      admin_force_cancel: '管理员强制取消',

      carton_volume_m3: '箱体积 (m³)',

      carton_width_mm: '箱宽 (mm)',

      carton_length_mm: '箱长 (mm)',

      carton_height_mm: '箱高 (mm)',

      auto_calculated: '自动计算',

      at_least_8_chars: '至少 8 个字符',

      role: '角色',

      input_autocomplete: '输入自动补全',

      email: '邮箱',

      weight_kg: '重量 (kg)',
    },
      error_001: '服务器繁忙,请稍后重试 (错误码:${status})',
      error_002: '网络连接失败,请检查网络',
      error_003: '请输入密码',
      error_004: '请输入当前密码',
      error_005: '请输入用户名',
      info_001: 'OEM 查询',
      info_002: '即将触发 ${entity} ETL (${mode}${dryRun ? \', 试运行\' : \'\'}), 是否继续?',
      info_003: '搜索 message / type / tags…',
      info_004: '搜索路径 / 方法 / 摘要…',
      info_005: '粘贴 OEM 编号, 每行一个 (支持 tab/换行/逗号/分号分隔)&#10;例如:&#10;OEN-123&#10;AB/CD/456&#10;滤清器 1142',
      info_006: '网络异常: ${err.message || \'请稍后重试\'}',
      info_007: '请求频率超限, 请 ${retryAfter || 60}s 后重试',
      info_008: '输入 045090 试试',
      info_009: '输入产品 ID 加入',
      success_001: '已加入: ${data.items[0].oemNoDisplay}',
      success_002: '已发送暂停信号 (码: ${code}), 任务即将终止',
      warn_001: '再次输入新密码',
      warn_002: '最多 500 个 OEM, 当前 ${oems.length}',
      warn_003: '最多对比 ${MAX_COMPARE} 个产品',
      warn_004: '清空确认',
      warn_005: '确定停售产品 ',
      warn_006: '确定删除 ',
      warn_007: '确定删除品牌 ',
      warn_008: '确定删除用户 ',
      warn_009: '确认',
      warn_010: '至少 8 个字符',
    
    action: {

      product_name_1: '产品名 1',

      product_name_2: '产品名 2',

      type: '类型',

      seal_material: '密封材料',

      carton_per_pcs: '箱/件',

      load_failed: '加载失败: ',

      operation_failed: '操作失败',

      delete_failed: '删除失败',

      restore_failed: '恢复失败',

      sort_failed: '排序失败',

      brand: '品牌',

      model: '型号',

      sort_order: '排序',

      no_data_click_top_right: '>暂无数据, 点击右上',

      // fix(2026-12-09 走查): 字典页空状态单句式 (替代 three-way 字符串拼接,
      //   原拼接在中文产生 "新增产品名 2开始" 缺空格, 英文残留中文字符 "上")
      empty_dict_hint: '> 暂无数据, 点击右上「{action}」开始',

      created: '已新增',

      updated: '已更新',

      deleted: '已删除',

      restored: '已恢复',

      sort_order_saved: '排序已保存',

      ready: '就绪',

      confirm: '确认',

      resume: '恢复',

      name: '名称',

      optional: '可选',

      // V24-F72: 补充 common.action 下缺失的通用操作 key
      //   WHY: AdminAlertsView/AdminEtlView 用 t('common.action.search/reset/refresh') 但 i18n 里缺失
      search: '搜索',
      reset: '重置',
      refresh: '刷新',
    },
    confirm: '确认',
    cancel: '取消',
    save: '保存',
    delete: '删除',
    edit: '编辑',
    add: '新增',
    search: '搜索',
    reset: '重置',
    view: '查看',
    back: '返回',
    loading: '加载中...',
    retry: '重试',
    refresh: '刷新',
    export: '导出',
    import: '导入',
    copy: '复制',
    copied: '已复制',
    readonly: '只读',
    success: '操作成功',
    failed: '操作失败',
    noData: '暂无数据',
    noResult: '未找到匹配结果',
    loadFailed: '加载失败, 请稍后重试或联系管理员',
    // P-Admin-UX: 通用反馈提示 (ElMessage.success/warning/error/info)
    //   前缀按严重程度分类: error/success/info/warn
    //   与 vue-i18n 配合: 缺失 key 默认回退到原 key 字符串, 故必须显式声明
    feedback: {
      // ----- 错误提示 -----
      error_002: '导出失败',
      error_003: '最多添加 6 个产品到对比',
      error_008: '复制失败',
      error_009: '清空失败',
      error_018: '清空失败',
      error_022: '加载 API 文档失败, 请检查后端 Swagger 状态',
      error_023: '加载本地 API 文档失败',
      error_029: '请求失败, 请检查网络',
      error_045: '请输入搜索关键词',
      error_048: '请先添加要对比的产品',
      // ----- 成功提示 -----
      success_002: '已复制到剪贴板',
      success_010: '密码修改成功',
      success_012: '已加载本地缓存的 API 文档',
      success_014: '已重新加载错误日志',
      success_015: '已清空所有错误日志',
      success_016: '已在对比列表中, 跳转查看',
      success_019: '已退出登录',
      // 2026-10-01: 公开搜索页「清空」按钮专用文案（原误用 success_016 对比列表文案）
      success_020: '已清空搜索条件',
      // ----- 信息提示 -----
      info_004: 'OEM 编号不能为空',
      info_005: '权限不足, 已跳到产品管理',
      info_017: '已加入对比',
      info_024: '未找到该 OEM 对应的产品',
      info_030: '网络错误, 请检查连接',
      info_041: '请输入产品 ID',
      info_042: '请先登录',
      info_043: '请求超时，请稍后重试或缩小批量范围（登录状态未失效）',
      // ----- 警告提示 -----
      warn_040: '已选满 6 个对比, 请先移除',
      // V24-F103-1: allEmpty 误判修复 (fuzzy 融合框输入时 8 字段全空, 不该误判空表单 → 误用 warn_040)
      warn_empty_form: '请在融合搜索框或 8 字段中输入至少一项'
    },
    // V24-F103 i18n 残留修复: aria-label 无障碍标签文案 (AppHeader + DictManagerLayout)
    aria: {
      openNav: '打开导航菜单',
      mainNav: '主导航',
      mobileNav: '移动端导航菜单',
      expandMore: '展开更多功能菜单',
      themeToggle: '主题切换',
      switchLang: '切换语言, 当前 {lang}',
      userMenu: '用户菜单: {username}, 角色 {role}',
      searchBox: '全局搜索框, 输入时显示联想建议, 回车跳转聚合搜索页',
      searchPlaceholder: '搜索产品 / OEM / 机型',
      enterAdminLogin: '登录',
      switchToLight: '切换到浅色',
      switchToDark: '切换到深色',
      // 🔧 fix(2026-12-09 en-US 残留审计): Element Plus 组件内部区域无自带 label,
      //   由 main.ts 的 enhanceA11yOnDom 兜底注入, 注入文案必须跟随语言, 否则英文模式下
      //   屏幕阅读器读到中文 (实测 /admin/products|etl|alerts|oem-catalog|oem-quality 命中)。
      scrollableTable: '可滚动表格区域, 使用方向键浏览',
      pageSize: '每页显示条数',
      toggleSwitch: '开关'
    },
    dictviewcommon: {
      total_drag: '共 {total} 条 (启用 {active}, 软删 {soft}) · 拖动以排序',
    },
    // V24-F43 (spec Task 0.5.6/F3-4): 后端 errorCode → 中文友好提示映射
    //   WHY: http.ts 拦截器 fallback 链 i18n.global.t('common.error.' + errorCode) 查找此表
    //   未命中的 errorCode 回退到 ERROR_CODE_MAP[status] → data.title → 请求失败 (status)
    error: {
      // ===== 旧 ERR_ 前缀错误码 (10 个) =====
      ERR_VALIDATION_FAILED: '请求参数验证失败',
      ERR_NOT_FOUND: '请求的资源不存在',
      ERR_CONFLICT: '资源已存在或冲突',
      ERR_FORBIDDEN: '没有权限执行此操作',
      ERR_CANCELLED: '请求已取消',
      ERR_INTERNAL: '服务器内部错误,请稍后重试',
      ERR_DB_CONFLICT: '数据冲突 (可能被其他用户修改),请刷新重试',
      ERR_DB_CONSTRAINT: '数据约束失败（必填字段未填写或关联数据不存在，请检查后重试）',
      ERR_DB_TIMEOUT: '数据库繁忙,请稍后重试',
      ERR_AUTH_FAILED: '用户名或密码错误',
      // ===== V2 错误码 (15 个,无 ERR_ 前缀) =====
      MR1_REQUIRED: 'MR.1 编号必填',
      MR1_FORMAT_INVALID: 'MR.1 编号格式无效',
      MR1_ALREADY_EXISTS: 'MR.1 编号已存在',
      OEM3_ALREADY_EXISTS: 'OEM 3 编号已存在',
      MACHINE_TYPE_INVALID: '机型类型无效',
      XREF_CONFLICT: '交叉引用冲突 (可能被其他用户修改),请刷新重试',
      SEARCH_PAGE_TOO_DEEP: '搜索页数过深,请重新搜索',
      CURSOR_INVALID: '分页游标无效,已重置到第 1 页',
      CURSOR_EXPIRED: '分页游标已过期,已重置到第 1 页',
      IMAGE_ROLE_SLOT_MISMATCH: '图片角色与槽位不匹配',
      IMAGE_DETAIL_SLOT_INVALID: '图片详情槽位无效 (必须在 1-6 之间)',
      IMAGE_PRIMARY_DUPLICATE: '主图已存在 (每个产品仅允许 1 张主图)',
      IMAGE_DETAIL_SLOT_DUPLICATE: '图片详情槽位重复',
      MR1_NOT_FOUND: 'MR.1 编号不存在',
      OEM3_NOT_FOUND: 'OEM 3 编号不存在',
      INVALID_FILE_TYPE: '文件格式无效',
      FILE_TOO_LARGE: '文件过大',
      EMPTY_FILE: '文件为空',
      MR1_EMPTY: 'mr_1 不能为空',
      SEO_URL_SLUG_EMPTY: 'SEO 链接标识 (slug) 不能为空',
    },
    // ADR #73: HTTP 错误提示的语言感知兜底 (http.ts 拦截器 + 状态码映射)
    //   WHY: 原 ERROR_CODE_MAP 与拦截器内部提示为硬编码中文, en-US 模式下
    //   4xx/5xx/网络异常会显示中文 —— 页面级 CJK 审计扫不到 toast, 长期漏网。
    //   status_*: HTTP 状态码兜底文案 (与 ERROR_CODE_MAP 的 4xx 集合一一对应, 由守卫测试锁定同步)
    //   其余为拦截器内部提示, {占位符} 由 vue-i18n 具名插值填充
    httpError: {
      status_400: '请求参数错误',
      status_401: '未登录或登录已过期',
      status_403: '没有权限执行此操作',
      status_404: '请求的资源不存在',
      status_409: '资源已存在 (冲突)',
      status_422: '请求参数验证失败',
      status_429: '请求过于频繁,请稍后重试',
      server_busy: '服务器繁忙,请稍后重试 (错误码:{status})',
      network_failed: '网络连接失败,请检查网络',
      network_unknown: '网络异常: {message}',
      rate_limited: '请求频率超限, 请 {seconds}s 后重试',
      request_failed: '请求失败 ({status})',
      request_failed_generic: '请求失败',
    },
  },

    compare: {
      floating: {
        toggle: '打开/关闭产品对比',
        label: '对比 {n}/{max}',
        clear: '清空对比',
        drawer_title: '产品对比 ({n})',
        empty: '对比列表为空 — 在搜索结果中点击"加入对比"添加产品',
      },
      toast: {
        load_failed: '对比加载失败',
        catalog_load_failed: '目录对比加载失败',
        already_added: '已在对比列表中',
        max_reached: '最多对比 {max} 个产品, 可点击浮动栏"清空对比"后重新添加',
        added: '已加入对比 ({n}/{max})',
        missing_oem_no1: '缺少有效 OEM NO 1，无法加入目录对比',
        catalog_already_added: '该目录产品已在对比列表中',
        catalog_max_reached: '目录产品最多对比 {max} 个，请清空目录对比后重新添加',
        catalog_added: '已加入目录对比 ({n}/{max})',
        cleared: '已清空对比',
        pick_first: '请先在结果中点击"加入对比"',
        pick_catalog_first: '请先从 OEM 目录产品详情加入对比',
      },
      panel: {
        diffOnly: '只看不同项',
        diffOnly_hint: '隐藏所有产品值相同的字段',
        productCount: '当前 {n} 个产品 (6 个以内一屏显示)',
      },
    },
  nav: {
    oemCatalog: 'OEM 目录核验',
    oemQuality: '数据质量',
    productSearch: '产品搜索',
    oemLookup: 'OEM 查询',
    productManage: '产品管理',
    dictManage: '字典管理',
    userManage: '用户管理',
    etlTrigger: 'ETL 触发',
    compare: '产品对比',
    perf: '性能',
    importData: '数据导入',
    opsCenter: '运维中心',
    // 🔧 fix(审查): 运维中心 el-tabs label i18n (原硬编码中文)
    opsview: {
      tab: { perf: '性能', errors: '错误', api: 'API 文档', storage: '存储配置', orphans: '孤立机型', backup: '数据备份' }
    },
    storage: {
      provider: '存储服务商',
      provider_tip: '切换后保存并重启容器生效; 图片代理端点 (API 中转) 在三种存储下均正常工作',
      endpoint: 'Endpoint',
      access_key: 'Access Key',
      secret_key: 'Secret Key',
      access_key_id: 'AccessKey ID',
      access_key_secret: 'AccessKey Secret',
      bucket: 'Bucket 名称',
      public_endpoint: 'Public Endpoint (浏览器访问地址)',
      cdn_endpoint: 'CDN 域名 (可选)',
      test: '连通性测试',
      save: '保存配置',
      test_ok: '连通性测试通过',
      test_failed: '连通性测试失败',
      saved: '已保存, 重启容器后生效',
      save_failed: '保存失败, 请稍后重试',
      load_failed: '加载配置失败',
      restart_tip: '保存的配置将在容器重启后生效 (存储客户端为单例, 不支持热切换)。测试按钮用于验证凭证与网络连通性 (上传/读取/删除探针)。',
    },
    help: '帮助',
    enterAdmin: '登录',
    enterAdminArea: '后台管理',
    exitAdmin: '退出后台',
    // V24-F103 i18n 残留修复: AppHeader 顶栏按钮 + 字典下拉 + drawer 文案
    more: '更多',
    about: 'About us',
    news: 'News',
    contact: 'Contact us',
    product: 'Product',
    advSearch: '高级搜索',
    xrefReorder: 'OEM 白名单',
    advCompare: '高级对比',
    errors: '错误',
    api: 'API',
    siteContent: '站点内容',
    dictGroup: '字典管理',
    dictItems: {
      oemBrand: 'OEM 品牌',
      productName1: '产品名 1',
      productName2: '产品名 2',
      type: '类型 (Type)',
      oem3: 'OEM 3',
      media: '介质 (Media)',
      machine: '机型 (Machine)',
      engine: '发动机 (Engine)'
    }
  },
  // V24-F103 i18n 残留修复: DictManagerLayout 表头/状态/按钮/aria-label
  pub: {
    // 产品字段标签单源真相: 对比面板 / 产品详情 / 聚合搜索 / 后台表单共用
    //   避免同一字段在各页各写一份中文 (历史上已漂移过)
    fields: {
      basic: '基础',
      bypassHr: '旁通 HR',
      bypassLr: '旁通 LR',
      bypassPressure: '旁通压力',
      cartonHeightMm: '箱高 (mm)',
      cartonLengthMm: '箱长 (mm)',
      cartonWidthMm: '箱宽 (mm)',
      collapsePressureBar: '耐压 (bar)',
      crossRef: 'CrossRef / 车型',
      d7Thread: 'D7 螺纹',
      d8Thread: 'D8 螺纹',
      efficiency1: '效率 1',
      efficiency2: '效率 2',
      machineApps: '适配车型',
      media: '介质',
      mediaModel: '介质型号',
      noBypassValves: '旁通阀数',
      noCheckValves: '单向阀数',
      oem2: 'OEM 2',
      oemNo: 'OEM 编号',
      packaging: '包装',
      performance: '性能',
      productName1: '产品名 1',
      productName2: '产品名 2',
      qtyPerCarton: '箱/件',
      sealingMaterial: '密封材料',
      sizeMm: '尺寸 (mm)',
      tempRange: '温度范围',
      type: '类型',
      volumePerCartonM3: '箱体积 (m³)',
      weightKgs: '重量 (kg)',
      xref: 'OEM 交叉引用'
    },
    action: '操作',
    addBelow: '请在下方“未匹配”区域添加产品',
    addCompare: '加入对比',
    aggTitle: '聚合搜索',
    agriculture: '农业',
    all: '全部',
    allHit: '全部命中, 无未匹配项',
    alreadyCompare: '对比列表已有',
    altOem: '替代 OEM',
    altOem2: '备用 OEM 2',
    andHint: '多条件同时填写时按 AND 收窄，留空不参与',
    autoHint: '输入任意值自动查: OEM / 品牌 / 型号 / 发动机 / 产品名 ...',
    back: '返回',
    backPrev: '返回上一页',
    basicInfo: '基础信息',
    basicMode: '基础模式',
    batchNoMatched: '本次批量查询没有已匹配产品',
    batchPaste: '批量粘贴',
    batchPasteEmpty: '粘贴 OEM 编号后点击"查询"',
    batchPasteExcel: '批量粘贴 (Excel)',
    batchPasteHint: '支持每行一个 / tab 分列 / 逗号 / 分号, 自动 trim + 去重',
    batchPasteTitle: '批量粘贴 OEM 查询 (Excel 多行)',

    phOemNo2: '产品自身 OEM 2 编号',
    phOemNo3: 'e.g. 207-60... (交叉引用)',
    phMachineModel: '机型',
    phModelName: '型号名',
    phEngineBrand: '发动机品牌',
    phEngineType: '发动机型号',
    batchPasteRequired: '请粘贴 OEM 编号',
    batchTooMany: '最多 500 个 OEM, 当前 {count}',
    batchQueryFailed: '批量查询失败',
    quickAddNeedLogin: '快捷添加需要管理员登录, 正在跳转登录页',
    aggDegraded: '聚合搜索 API 暂不可用, 已降级到基础搜索 (不展示 OEM 交叉引用详情)',
    searchFailed: '搜索失败',
    seoTitleWithKeyword: '搜索: {keyword} - SakuraFilter',
    seoTitleDefault: '产品搜索 - SakuraFilter',
    seoDescWithTotal: '共 {total} 条结果 ({ms}ms). {filled}',
    seoDescDefault: '多字段模糊搜索滤芯产品',
    oemPromptTitle: 'OEM 查询',
    oemPromptBody: '请输入完整 OEM 编号',
    oemPromptEmpty: 'OEM 不能为空',
    oemPromptPlaceholder: '请输入完整 OEM 编号 (如 P00050000 或 11427622448)',
    oemNotFound: '未找到 OEM 编号: {kw}',
    switchedToZh: '已切换到中文',
    switchedToEn: 'Switched to English',
    enterSearchKeyword: '请输入搜索关键词',
    inquiryContactRequired: '请填写联系人, 并至少提供电话或邮箱',
    inquiryMailNotConfigured: '询盘邮箱尚未配置, 请通过联系页获取销售联系方式',
    inquiryMailContact: '联系人: {contact}',
    inquiryMailPhone: '电话: {phone}',
    inquiryMailEmail: '邮箱: {email}',
    inquiryMailOem: '产品 OEM: {oem}',
    inquiryMailMessage: '留言: {message}',
    inquiryMailOpened: '已打开邮件客户端, 请发送询盘邮件',
    toleranceMore: '切换后命中 {cur} 条, 较 ±{prev}mm 多 {diff} 条',
    toleranceLess: '切换后命中 {cur} 条, 较 ±{prev}mm 少 {diff} 条',
    toleranceSame: '切换后命中 {cur} 条, 与 ±{prev}mm 相同',
    emptyListTitle: '当前列表为空',
    emptyDataTitle: '暂无数据',
    emptyListDesc: '尝试调整搜索条件或更换关键词',
    loadFailedTitle: '加载失败',
    loadFailedDesc: '请稍后重试或联系管理员',
    machineDataLoadFailed: '机型数据加载失败',
    browseProducts: '浏览产品',
    viewCatalog: '查看目录',
    findProducts: '查找产品',
    newPasswordPlaceholder: '请输入新密码',
    passwordSameAsOld: '新密码不能与旧密码相同',
    passwordMismatch: '两次输入的新密码不一致',
    cursorExpired: '分页游标已过期, 已重置到第 1 页',
    cursorInvalid: '分页游标无效, 已重置到第 1 页',
    productImage: '产品图片',
    imageTab: '图片',
    batchRetry: '重新批量查询',
    batchTitle: '批量查询结果',
    brand: '品牌',
    bypassValve: '旁通阀',
    cancel: '取消',
    catalogAria: '机型分类目录',
    catalogCategory: '机型分类',
    catalogNoMatch: '没有匹配的机型类型或品牌',
    catalogSearch: '搜机型类型 / 品牌',
    catalogTitle: '机型目录',
    category: '分类',
    checkValve: '单向阀',
    clear: '清空',
    clearBatch: '清空批量结果',
    clearCompare: '清空对比',
    clickDetail: '可点击查看产品详情',
    commercial: '商用',
    construction: '工程机械',
    contact: '联系人',
    contactRequired: '电话或邮箱至少填一项',
    crossRef: '交叉引用 (OEM 3 列表,按品牌优先级排序)',
    d7Thread: 'D7 螺纹',
    d8Thread: 'D8 螺纹',
    debounce: '500ms 防抖自动搜索',
    diagramNote: '示意图, 尺寸以参数表为准',
    dimensionDiagram: '产品尺寸标注示意',
    email: '邮箱',
    engineBrand: '发动机品牌',
    engineModel: '发动机型号',
    estimated: '(估计值, 实际可能更少)',
    fit: '适配',
    fullSpec: '完整规格',
    fused: '融合搜索 (不区分字段)',
    fusedHint: '融合搜索对全部字段模糊匹配 (OEM/品牌/机型/发动机/产品名)',
    gallery: '图片画廊',
    goSearch: '前往搜索',
    hit: '命中',
    industrial: '工业',
    inquireNow: '立即询盘',
    inquiryDesc: '可咨询质量要求、目标价格、MOQ 与交期。',
    inquiryTitle: '产品询盘',
    items4: '4 项',
    keyInfo: '产品关键信息',
    keywordPlaceholder: '输入关键词 (产品名 / OEM / 机型 / 品牌)',
    limitHint: '— 加更多时会触发上限提示，可先清空',
    loading: '加载中...',
    machineApps: '适配车型',
    machineType: '机型类型',
    message: '留言',
    minChars: '请输入搜索条件 (≥2 字符), 或浏览下方最新 20 条产品',
    model: '型号',
    moreTypes: '更多机型类型',
    name: '名称',
    namePlaceholder: '请输入您的姓名',
    newProduct: '新建产品',
    noAltOem: '暂无替代 OEM',
    noDataParen: '(暂无数据)',
    noImage: '暂无图片',
    noMachineApps: '暂无适配车型',
    noMatch: '未找到匹配结果',
    noMatchHover: '未找到匹配结果 — 悬停行可快捷添加',
    noMatchMark: '✗ 未找到匹配结果',
    noNews: '暂无新闻。',
    notFoundHint: '可能原因: 编号已下架 / 拼写错误 / 旧编号被替代',
    notInDb: '在数据库中不存在',
    oem2FilterDisabled: '本次正式数据未提供 OEM NO.2，暂不能按此字段筛选',
    oem2Unavailable: 'OEM NO.2：当前正式数据未提供',
    oemBrand: 'OEM 品牌',
    oemNo: 'OEM 编号',
    other: '其他',
    packaging: '包装',
    performance: '性能',
    phone: '电话',
    power: '功率',
    preparing: '内容正在准备中。',
    prodFrom: '生产起',
    prodTo: '生产止',
    product: '产品',
    productId: '产品 ID',
    productNotFound: '未找到该产品',
    productSearchTitle: '产品搜索 (7 字段多框)',
    productsUnit: '个产品',
    query: '查询',
    querying: '查询中...',
    quickAdd: '+ 快捷添加',
    remark: '备注',
    resultsUnit: '条结果',
    retry: '重试',
    search: '搜索',
    searching: '搜索中...',
    searchingEllipsis: '搜索中…',
    sendInquiry: '发送询盘',
    singleSearch: '单条搜索',
    sizeHint: '尺寸 (mm) — 填写则按容差匹配，留空不参与',
    sizeMm: '尺寸 (mm)',
    startHint: '输入任意字段开始搜索',
    status: '状态',
    tolerance: '尺寸容差',
    tryOther: '尝试更换关键词或调整筛选条件',
    typeQuickFilter: '产品类型快捷筛选',
    update: '更新',
    viewCompare: '查看对比',
    catalogTotals: '共 {types} 机型类型 / {brands} 品牌',
    catalogCatTip: '{name}: {brands} 品牌 / {models} 机型',
    catalogExpandCat: '展开 {name}',
    catalogExpandTypeBrands: '展开 {name} 的品牌',
    catalogBrandTip: '{name}: {models} 机型',
    catalogMoreTypesCount: '更多机型类型 (+{count})',
    catalogShowMoreCount: '显示更多 (+{count})',
    advCollapse: '收起高级搜索与筛选',
    advExpand: '展开高级搜索与筛选',
    batchSummary: '共 {total} 个 OEM，命中 {hit} / 未命中 {miss}，耗时 {ms} ms',
    // 2026-12-25: 产品管理批量粘贴/搜索逐行明细（客户确认范例样式）
    batchOrder: '顺序',
    batchInputOem: '粘贴的 OEM',
    batchSameAbove: '同上',
    batchFuzzy: '模糊匹配',
    batchHitStatus: '命中',
    batchMissStatus: '未命中',
    batchAddCompare: '＋ 添加对比',
    batchAddedCompare: '✓ 已加入对比',
    batchAdd: '添加',
    batchExitFullscreen: '退出全屏',
    batchEnterFullscreen: '回到全屏',
    batchRemove: '移除',
    batchRemoveHint: '⚠️ 关于「移除」：「移除」不是删除产品，只是把这一行从本次结果列表中移出，方便筛选、对比产品；数据库中的产品数据不受任何影响。',
    batchRowRemoved: '已从本次结果列表移出该行（产品未删除）',
    batchRemovedSummary: '已移出 {count} 行，可按原顺序加回结果列表：',
    batchRestoreAll: '全部加回',
    batchRestoreRow: '＋ 加回 {oem}',
    batchRestoreMore: '其余 {count} 行可点「全部加回」恢复',
    allRemoved: '结果行已全部移出，可点「全部加回」恢复，或点击「重新粘贴」再次查询',
    batchSummaryComma: '共 {total} 个 OEM, 命中 {hit} / 未命中 {miss}, 耗时 {ms} ms',
    resultTotal: '共 {total} 条',
    matchedCount: '已匹配 ({count})',
    relevance: '相关度 {percent}%',
    collapse: '收起',
    expandOem: '展开 OEM ({count})',
    fitMachinesCount: '适配机型 ({count})',
    moreCount: '+ {count} 更多',
    unmatchedCount: '未匹配 ({count})',
    loadMoreShown: '加载更多 (已显示 {shown} / {total})',
    allShown: '已显示全部 {total} 条',
    parsedUnique: '已识别 {count} 条（按粘贴顺序全部查询）',
    parsedDuplicates: '(含 {count} 条重复，保留并在结果中红色标记)',
    batchDuplicateTag: '重复',
    batchDuplicateHint: '重复的 OEM 按粘贴顺序保留并在结果表中标红，不会自动去重。',
    batchTruncatedHint: '有 {count} 个 OEM 的配对超过 30 条，表格仅显示前 30 条；点击「查看」可分页查看全部。',
    batchRenderTruncated: '结果共 {rows} 行，页面仅渲染前 {shown} 行；请减少单次粘贴数量，或用「查看」核对单个 OEM 的全部配对。',
    batchDetailTitle: '产品详情（OEM NO.1：{oem}）',
    batchDetailXrefs: '交叉引用（品牌 ↔ 号码，一行一个）',
    batchDetailXrefsTotal: '交叉引用（共 {total} 条，品牌 ↔ 号码，一行一个）',
    batchDetailSpecs: '规格参数',
    batchDetailClose: '关闭（返回批量结果）',
    batchProgressTitle: '正在查询批量 OEM',
    batchProgressLabel: '已完成 {done} / {total} 批，共 {count} 个 OEM',
    batchProgressHint: '按每批 80 个并发查询，结果将严格按粘贴顺序合并显示；登录状态不受影响。',
    batchCancel: '取消查询',
    batchQueryCancelled: '已取消本次批量查询',
    viewProductDetail: '查看产品 {oem} 详情',
    productMainImage: '{oem} 产品主图',
    productNoImage: '{oem} 暂无产品图',
    batchPastePlaceholder: '粘贴 OEM 编号, 每行一个 (支持 tab/换行/逗号/分号分隔)\n例如:\nOEN-123\nAB/CD/456\n滤清器 1142',
    altOemQuery: '查询替代 ({count})',
    countItems: '{count} 条',
    // 2026-12-14: 命中依据（搜索结果可核对）—— 客户搜什么，结果里就要能看到什么
    matchedOn: '命中',
    crossRefTotal: '共 {count} 条交叉引用',
    yourQuery: '你的查询',
    queryHitBanner: '你的查询 “{query}” 命中本条交叉引用',
    queryHitBannerField: '“{query}” 命中本条 {label}：{value}',
    youSearched: '你搜索的',
    viewAllRefs: '全部 {count} 条',
    countImages: '{count} 张',
    filledFields: '已填 {filled} / 7 字段',
    selectedCompare: '已选 {selected} / {max} 个对比',
    added: '已加入',
    elapsedMs: '耗时 {ms} ms',
    showingRange: '显示第 {from}-{to} 条',
    specHint: '规格: OEM Brand / OEM 3 / Machine Brand / Machine Model / Model Name / Engine Brand / Engine Type',
    assocHint: '{placeholder} (输入 ≥2 字符联想)',
    recentCompare: '查看最近对比 ({count})',
    catalogCompare: '目录对比 {count}/{max}',
    clearCatalogCompare: '清空目录对比',
    catalogCompareCleared: '目录对比列表已清空',
    openCatalogCompare: '打开 OEM 目录对比',
    clearCatalogCompareAria: '清空 OEM 目录对比',
    catalogCompareTitle: 'OEM 目录对比 {count}/{max}',
    dropFormats: '支持 .xlsx / .xls / .jsonl / .json / .csv',
    dropActive: '拖拽文件中',
    dataStale: '数据可能过期',
    lastRefresh: '最后成功刷新: {time}',
    example: '示例:',
    onlyOneImage: '仅 1 张图片',
    zoomPreview: '放大预览 {oem}',
    removeColumn: '移除该列',
    loadingProduct: '正在加载产品详情...',
    loadingList: '正在加载列表...',
    loadingContent: '正在加载内容...',
    loadingDetailAria: '详情加载中',
    loadingTableAria: '表格加载中',
    loadingListAria: '列表加载中',
    loadingContentAria: '内容加载中',
    changePasswordDesc: 'JWT 鉴权 · 修改后下次登录生效',
    oldPassword: '旧密码',
    newPassword: '新密码',
    confirmNewPassword: '确认新密码',
    confirmChange: '确认修改',
    currentPasswordPlaceholder: '请输入当前密码',
    passwordMinPlaceholder: '至少 8 个字符',
    confirmPasswordPlaceholder: '再次输入新密码',
    notFoundTitle: '页面不存在',
    notFoundDesc: '您访问的页面可能已被删除、重命名, 或从未存在。',
    backToSearch: '返回搜索',
    retrying: '重试中…',
    changePassword: '修改密码',
    field: '字段',
    langShortZh: '中',
    langShortEn: 'EN',
    langNameZh: '中文',
    langNameEn: 'English',
    totalPrefix: '共',
    imageNamingHint: 'R5 命名: oem2/{oem}.jpg',
  },
  dict: {
    colId: 'ID',
    colSort: '排序',
    colXref: '引用',
    colUpdated: '更新',
    colStatus: '状态',
    // 🔧 fix(审查): 字典页 title/subtitle i18n 化 (原硬编码中文, 英文状态下残留)
    pageTitles: {
      oemBrands: { title: 'OEM 品牌字典', subtitle: 'P1.3 后台管理 · 用于产品表单分区 2 自动补全' },
      productName1s: { title: '产品名 1 字典', subtitle: 'P2.2 后台管理 · 用于产品表单分区 1 自动补全' },
      productName2s: { title: '产品名 2 字典', subtitle: 'P2.2 后台管理 · 用于产品表单分区 1 product_name_2 自动补全' },
      types: { title: '类型字典 (Type)', subtitle: 'P2.2 后台管理 · 固定分类: hydraulic / air / fuel / oil / cabin / separator / breather / process / accessory / others · 拖动排序后前台立即生效' },
      oemNo3s: { title: 'OEM 3 字典', subtitle: 'P2.2 后台管理 · 用于交叉引用分区 2 oem_no_3 自动补全' },
      medias: { title: '介质字典 (Media)', subtitle: 'P2.2 后台管理 · 2 字段: Media 名称 + 型号 · 用于产品表单分区 4 media/media_model 二合一' },
      machines: { title: '机型字典 (Machine)', subtitle: 'P2.2 后台管理 · 3 字段: 品牌 + 型号 + 名称 · 用于产品表单分区 7 适用车型' },
      engines: { title: '发动机字典 (Engine)', subtitle: 'P2.2 后台管理 · 2 字段: 品牌 + 型号 · 用于产品表单分区 7 发动机信息' },
      compare: '产品对比',
      errors: '错误日志',
      perf: '性能监控',
      siteContent: '站点内容维护',
      // 🔧 fix(审查): 站点内容维护页表单标签 i18n (原硬编码中文)
      site: {
        save: '保存',
        basic_config: '站点基础配置',
        site_name: '网站名称',
        about: '关于我们 (About us)',
        contact: '联系我们 (Contact us)',
        news: '新闻发布',
        add_news: '新增新闻',
        no_news: '暂无新闻, 点击"新增新闻"发布第一条',
        delete: '删除',
      },
      // 🔧 fix(审查): 产品管理页标题/按钮 i18n
      products: {
        page_title: '产品管理',
        batch_compare: '批量对比',
        new_product: '新增产品',
        core: '核心',
        history: '历史',
      },
    },
    // 🔧 fix(i18n 契约): 原误放在 pageTitles 下, 组件引用的是 dict.*, 移到 dict 顶层
    // 🔧 fix(审查): empty-text 拼接后缀 (如 "新增品牌" + "开始")
    empty_start: '开始',
    // 🔧 fix(审查): 字典列表列标题 i18n (原硬编码中文)
    columnLabels: {
      brand: '品牌',
      productName1: '产品名 1',
      productName2: '产品名 2',
      mediaName: 'Media 名称',
      mediaModel: '型号',
      model: '型号',
    },
    bulk: {
      download_template: '下载模板',
      export_csv: '导出 CSV',
      export_excel: '导出 Excel',
      import_csv: '导入 CSV',
      import_done: '导入完成',
      import_done_detail: '新增 {created}, 更新 {updated}, 删除 {deleted}, 跳过 {skipped}',
      hint: '建议用文本编辑器编辑 CSV 后再导入, 避免 Excel 自动转换数字 (如 00123 → 123、长编号转科学计数法)',
      export_failed: '导出失败, 请稍后重试',
      import_failed: '导入失败, 请检查文件格式 (每行: 值[,排序[,deleted]])',
      import_partial_fail: '部分行导入失败',
    },
    colAction: '操作',
    includeDeleted: '含已删',
    statusDeleted: '已删',
    statusActive: '启用',
    retrying: '重试中…',
    retry: '重试',
    createButton: '新增'
  },
  auth: {
    title: 'SakuraFilter',
    subtitle: '后台管理系统',
    username: '用户名',
    password: '密码',
    usernamePlaceholder: '请输入用户名',
    passwordPlaceholder: '请输入密码',
    login: '登录',
    logoutConfirm: '确定退出登录吗?',
    loggingOut: '退出中...',
    logout: '退出登录',
    changePassword: '修改密码',
    loginSuccess: '登录成功',
    loginFailed: '登录失败, 请稍后重试',
    authFailed: '用户名或密码错误',
    userDisabled: '账号已被禁用, 请联系管理员',
    userLocked: '账号已锁定, 请稍后重试',
    turnstileRequired: '请先完成人机验证',
    turnstileUnavailable: '验证码加载失败: 请在 Cloudflare Turnstile 设置中添加当前访问域名 (如 localhost), 保存后刷新本页',
    pleaseLogin: '请先登录',
    defaultAccount: '请使用管理员分配的账号登录'
  },
  search: {
    title: '产品搜索',
    placeholder: '搜索 OEM / 名称 / 车型...',
    startSearch: '输入关键词开始搜索',
    startSearchDesc: '支持 OEM 编号、产品名、车型等',
    clickToSearch: '点击搜索按钮或按回车查询',
    currentKeyword: '当前关键词: {q}',
    noResult: '未找到与 {q} 相关的产品, 请尝试其他关键词',
    clearRetry: '清空重试',
    tolerance: '尺寸容差',
    toleranceDesc: '切换容差会显著影响搜索速度 (10mm 比 1mm 慢 5-10 倍), 默认 ±5mm 是大多数场景的平衡点。',
    tolerance1: '±1mm (精确)',
    tolerance5: '±5mm (推荐)',
    tolerance10: '±10mm (宽松)',
    resultCount: '共 {total} 条结果 (容差 ±{tol}mm)',
    showingFirst: '(显示前 {n} 条)',
    provider: '搜索引擎: {provider}',
    batchTitle: '批量搜索',
    singleTitle: '单条搜索',
    // 公开搜索页入口: 8 字段联想 + 明细表 + 加入对比 (面向客户/外网)
    advancedSearch: '高级搜索'
  },
  product: {
    published: '已发布',
    discontinued: '已停售',
    basicInfo: '基础信息',
    dimensions: '尺寸规格',
    performance: '性能参数',
    packaging: '包装信息',
    crossReference: '替代 OEM',
    machineApp: '适配车型',
    gallery: '图片画廊',
    spec: '规格'
  },
  theme: {
    toggle: '主题切换',
    light: '浅色',
    dark: '深色',
    switchToLight: '切换到浅色',
    switchToDark: '切换到深色'
  },
  error: {
    title: '页面加载失败',
    desc: '系统遇到了意外错误, 可尝试以下操作',
    copyError: '复制错误',
    refreshPage: '刷新页面',
    technicalDetails: '查看技术详情',
    timestamp: '时间',
    copied: '已复制',
    footer: '时间: {time} · 如持续出现请联系管理员',
    clipboardReport: '[SakuraFilter Error]\n时间: {time}\nURL: {url}\n消息: {message}\n堆栈:\n{stack}',
  },
  a11y: {
    skipToContent: '跳到主内容',
  },
}
