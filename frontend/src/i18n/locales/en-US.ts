/**
 * 国际化语言包 - 英文 (en-US)
 * P2.6: English locale for SakuraFilter
 */
export default {
  admin: {
    compareview: {
      error: {
        load_product_failed: 'Load Product Failed',
      },
      placeholder: {
        input_product_id_add: 'Input Product ID Add',
      },
      string: {
        compare_title: 'Product Comparison',
        only_diff: 'Only Show Differences',
        clear_btn: 'Clear All',
        print_btn: 'Print',
        field_cell: 'Field',
        outer_carton: 'Outer Carton',
        outer_carton_pcs: 'Outer Carton/pcs',
        outer_carton_kg: 'Outer Carton Weight (kg)',
        outer_carton_length_mm: 'Outer Carton Length (mm)',
        outer_carton_width_mm: 'Outer Carton Width (mm)',
        outer_carton_height_mm: 'Outer Carton Height (mm)',
        crossref_vehicle_model: 'CrossRef / Vehicle Model',
        oem_cross_reference: 'OEM Cross-Reference',
        machine_applications: 'Machine Applications',
        load_failed: 'Load failed',
        basic: 'Basic',
        oem_number: 'OEM Number',



        dimensions_mm: 'Dimensions (mm)',


        bypass_lr: 'Bypass LR',
        bypass_hr: 'Bypass HR',



        pressure_resistance_bar: 'Pressure Resistance (bar)',


        media: 'Media',
        media_model: 'Media Model',


        max_hint: 'At most {max}',
        empty: 'No products to compare',
        empty_hint: 'Tick 2-6 products in the list for batch compare, or append to the URL',
      },
      success: {
        remove: 'Remove',
        added_oem: 'Added: {oem}',
      },
      title: {
        move_left: 'Move Left',
        move_right: 'Move Right',
        remove_columns: 'Remove these columns',
      },
      warning: {
        please_enter_active_product: 'Please enter Active Product ID',
        product_in_compare_list: 'This product is already in the compare list',
        compare_max_max_products: 'Compare Max {max} Products',
      },
    },
    enginesview: {
      error: {





      },
      label: {



      },
      placeholder: {

        e_g_cummins: 'e.g.: CUMMINS',
        e_g_isb_l: 'e.g.: ISB 4.5 L (optional)',
      },
      string: {
        add_engine: 'Add Engine',
        unique_2_fields: '2 fields form UNIQUE index, model is nullable',
      },
      success: {





      },
      title: {
        add_engine: 'Add Engine',
        edit_engine: 'Edit Engine',
      },
      warning: {
        engine_brand_cannot_be_empty: 'Engine Brand cannot be empty',
        engine_brand_length: 'Engine brand must not exceed 200 characters',

      },
    },

    backupview: {
      title: 'Database Backup',
      subtitle: 'View PostgreSQL backups in the host _backups directory; configure BACKUP_S3_ENDPOINT for off-host storage',
      how_to_run: 'How to run a backup on the host',
      copy: 'Copy command',
      copied: 'Copied',
      copy_failed: 'Copy failed (browser permission)',
      run_note: 'Run on the deployment host (not inside the API container); see .env.prod.example for off-host S3 config',
      list_title: 'Recent backup files',
      col: { name: 'File', size: 'Size', created_at: 'Created at' },
      dir_missing: 'directory missing',
      dir_missing_desc: 'Host _backups directory does not exist — no backups yet, run backup-db.sh on the host first',
      err_load: 'Failed to load backup list',
      refresh: 'Refresh',
    },
    etlview: {
      page_title: 'Data Import & Index Operations',
      stage_retired_title: 'Legacy JSONL import endpoints retired',
      stage_retired_desc: 'Template download, upload, trigger, cancel/pause/resume, progress stream and history audit endpoints are removed (return 404). Use the Formal OEM Catalog Import card above for catalog updates.',
      reindex_section_title: 'Meilisearch Full Reindex',
      reindex_triggered: 'Meilisearch full reindex triggered (running in background)',
      reindex_progress: 'Indexed {indexed} / {total}',
      reindex_status_running: 'Running',
      reindex_status_idle: 'Idle',
      reindex_status_completed: 'Completed',
      reindex_status_failed: 'Failed',
      reindex_status_cancelled: 'Cancelled',
      oemImport: {
        title: 'Official OEM Catalog Import',
        formalBadge: 'Recommended',
        subtitle: 'Upload the three Excel files and the system runs Stage Import → Clean & Merge → Publish Catalog; MR.1 is not written and the public catalog search is ready right after publishing.',
        legacyNote: 'The legacy JSONL trigger form has been retired; below only Meilisearch reindex and alert status remain.',
        kindSpecs: '① Product Specs',
        kindOemNumbers: '② OEM Numbers',
        kindApplications: '③ Machine Applications',
        downloadTemplate: 'Download template',
        uploadFile: 'Upload Excel',
        uploading: 'Uploading…',
        replaceFile: 'Replace file',
        uploaded: 'Uploaded: {name}',
        uploadHint: '.xlsx only, max 100MB per file',
        start: 'Import & publish to catalog',
        starting: 'Creating job…',
        running: 'Import in progress, keep this page open…',
        jobId: 'Job',
        batchId: 'Batch',
        statusQueued: 'Queued',
        statusRunning: 'Running',
        statusSucceeded: 'Succeeded',
        statusFailed: 'Failed',
        stepStage: '① Stage import',
        stepClean: '② Clean & merge',
        stepPublish: '③ Publish catalog',
        stageTitle: 'Stage import result',
        colSource: 'Source',
        colSourceRows: 'Source rows',
        colStagedRows: 'Staged rows',
        colDuplicateRows: 'Duplicates',
        colBlankOemRows: 'Blank OEM rows',
        colIssueRows: 'Issue rows',
        sourceSpecs: 'Product specs',
        sourceOemNumbers: 'OEM numbers',
        sourceApplications: 'Machine applications',
        cleanTitle: 'Clean result',
        cleanProducts: 'Product specs',
        cleanConflicts: 'Spec conflict fields',
        cleanOemNumbers: 'OEM numbers',
        cleanApplications: 'Machine applications',
        publishTitle: 'Catalog publish result',
        publishProducts: 'Catalog products',
        publishXrefs: 'Cross references',
        publishApps: 'Machine applications',
        success: 'Official catalog import completed; the public catalog search now serves the new data',
        failed: 'Import failed: {msg}',
        selectAllFirst: 'Please upload all three Excel files first (specs, OEM numbers, machine applications)',
        onlyXlsx: 'Only .xlsx Excel files are supported',
        tooLarge: 'File exceeds the 100MB limit',
        busyConflict: 'Another import job is running, please wait for completion',
        templateFailed: 'Failed to download template',
        uploadFailed: 'File upload failed',
        createFailed: 'Failed to create import job',
        pollFailed: 'Failed to fetch import progress',
      },
      reasonUserCancel: 'User cancelled',
      reasonAdminForce: 'Admin forced',
      reasonTimeout: 'Task timed out',
      reasonSystemShutdown: 'System shutdown',
      reasonLegacy: 'Legacy data (no code)',
      kpiLoadFailed: 'Failed to load KPI',
      guide_title: 'What is ETL & how to use',
      guide_intro: 'ETL is the bulk product-data import tool: it loads product files (XLSX or JSONL) into the database. Use it for initial data load, catalog updates, or after data corrections; no action needed for daily queries.',
      // V3(2026-08-25): data type explanations (user: products/xrefs/apps confusing)
      data_types_title: 'Three data types (read before importing)',
      data_type_products: 'Products: your catalog of items for sale — internal code (MR number), name, type (e.g. oil filter / air filter), dimensions. This is the system master data.',
      data_type_xrefs: 'OEM cross-references: map other brands/original numbers to your products. When customers search an OEM number (e.g. MAHLE S1002390), this table finds your product.',
      data_type_apps: 'Machine applications: which machine models your products fit. When customers search by machine (e.g. an engine/equipment model), this table finds your product.',
      guide_step1: '① Download the template (one file with 3 sheets: Products / OEM Cross-References / Machine Applications)',
      guide_step2: '② Fill in the matching sheet by header — fill any of them, one type at a time is fine',
      guide_step3: '③ Upload the file — data type is auto-detected, no manual selection',
      guide_step4: '④ Select import mode (default "Upsert" is fine)',
      guide_step5: '⑤ Click "Trigger Import" and watch progress & failure details below',
      // V3(2026-08-25): P0 import wizard (template + upload)
      template_download: 'Download template',
      entity_auto_tip: 'Data type auto-detected after upload, no manual selection needed',
      entity_auto_detected_badge: 'Detected: {entity}',
      template_label: 'Template',
      uploading: 'Uploading...',
      upload_hint: 'Click or drop file here to upload (XLSX / JSONL)',
      upload_tip: 'Uploaded file auto-fills the server path; you may also enter a container JSONL path manually (advanced)',
      err: {
        template_download_failed: 'Template download failed',
        upload_failed: 'File upload failed'
      },
      entity: {
        products: 'Products',
        xrefs: 'OEM Cross-References',
        apps: 'Machine Applications'
      },
      mode: {
        // V3(2026-08-25): P1 customer-friendly wording
        full_load: 'Full reload (clear & re-import)',
        insert_only: 'Insert only (skip existing)',
        upsert: 'Update if exists, add if new (recommended)'
      },
      dry_run_check: 'Dry-run (validate only, no import)',
      section: {
        pipeline: 'Data Pipeline',
        trigger: 'Manual ETL Trigger',
        alert_status: 'Alert Status',
        last_finished: 'Last Finished Result',
        dry_run: 'Recent dry-run Validation',
        recent_errors: 'Recent Errors (max 10)',
        row_errors: 'Import failures (line-level, max 100)',
        audit: 'Cancel Audit (aggregate by reason_code)'
      },
      reindex_confirm: 'Full Rebuild',
      total_cancelled: 'Total Cancelled',
      no_cancelled_records: 'No cancelled records',
      pipeline: {
        stage_read: 'Read',
        stage_staging: 'Staging',
        stage_insert: 'Insert',
        stage_commit: 'Commit',
        stage_meili: 'Meili',
        stage_done: 'Done',
        stage_idle: 'Idle',
        status_running: 'Running',
        status_completed: 'Completed',
        status_failed: 'Failed',
        status_paused: 'Paused',
        status_cancelled: 'Cancelled',
        status_idle: 'Idle',
        empty_hint: 'No task running (idle is normal). Configure and trigger ETL above to see the pipeline here.',
        elapsed_label: 'Elapsed',
        errors_label: 'Errors'
      },
      kpi: {
        trigger_24h: '24h Triggers',
        success_24h: '24h Success',
        failed_24h: '24h Failed',
        avg_duration: '24h Avg Duration',
        last_24h: 'Last 24 hours',
        success_rate: 'Success rate {rate}%',
        no_task_24h: 'No tasks in last 24 hours',
        need_attention: 'Needs attention',
        all_ok: 'All OK',
        completed_only: 'Completed tasks only'
      },
      alert: {
        title: 'Alert System',
        description: 'Alert system (DingTalk / WeChat / Generic Webhook / WeChat MP) is now active.',
        planned_types: 'Alert types',
        planned_channels: 'Channels',
        type_etl: 'ETL Task',
        type_perf: 'Performance',
        type_security: 'Security',
        type_access: 'Access',
        type_resource: 'Resource',
        channel_dingtalk: 'DingTalk',
        channel_wechat: 'WeChat Work',
        channel_webhook: 'Generic Webhook',
        view_design_btn: 'View Alert Design Doc',
        // P2-1 real alert KPIs
        '7d_failed': '7d Failed',
        '7d_p0': '7d P0',
        '7d_sent': '7d Sent',
        latest: 'Latest',
        no_history: 'No alert history',
        view_all_btn: 'View Alert Center'
      },
      audit: {
        observable_tag: 'Operational',
        recent_20_cancelled: 'Recent 20 cancelled records',
        reason_code: 'Reason Code',
        legacy: 'Legacy'
      },
      dry_run: {
        samples_count: '{count} samples',
        samples_preview: 'Sample preview (top {count} JSON rows)'
      },
      buttontext: {
        next: 'Next',

        confirm_cancel: 'Confirm Cancel',

        pause: 'Pause',
        no_pause: "Don't Pause",
        resume: 'Resume',
        no_resume: "Don't Resume",
      },
      info: {
        description_empty_default: 'Optional detailed description (empty = use default)',
        cancel_note: 'Cancel Reason Note',

        task_pause: 'No active task to pause',
      },
      label: {
        entity: 'Entity',

        file: 'File Path',
        file_v2: 'File',
        en: 'Size',
        rows_count: 'Rows Count',

        original_json: 'Original JSON',
        timestamp: 'Timestamp',
        error: 'Error',
        en_v2: 'Reason',
        phrase_63454: 'Read/Insert/Update',
        en_v3: 'Duration',
        cancel_timestamp: 'Cancel Timestamp',
        // V3(2026-08-25): P2 row-level errors
        row_no: 'Row No.',
        field: 'Field',
        reason: 'Reason',
      },
      placeholder: {
        jsonl_absolute_path: 'JSONL Absolute Path',
      },
      string: {
        sse_on_browser_will: 'SSE disconnected, browser will auto-reconnect',




        task_timeout: 'Task timeout',
        task_execute: 'Task execution timeout',
        system_shutdown_restart: 'System shutdown/restart',
        service_close_restart: 'Service close/restart',


        cancel_etl_task: 'Cancel ETL Task',


        pause_etl_task: 'Pause ETL Task',

        pause_current_etl_task: 'Pause current ETL task?\n\nCurrent batch will exit gracefully after complete, checkpoint_id will be written to etl_progress_log, the following "{resume}" button can be used to continue from that point.\n\n(Different from "{cancel}" — cancel will immediately terminate and rollback current batch)',

        resume_pause_etl_task: 'Resume the paused ETL task?\n\nWill continue from the latest paused record\'s checkpoint_id+1 row, skipping committed batches.',
        resume_etl_task: 'Resume ETL Task',
        resume_triggered_entity_entity: 'Resume triggered: entity={entity} checkpoint={checkpoint} (from line {line})',
        resume_triggered_entity_entity_alt: 'Resume triggered: entity={entity} checkpoint={checkpoint} (continue from line {line})',
        copy_staging: 'COPY Staging',
        insert_write_db: 'INSERT Write DB',
        commit_submit: 'COMMIT Submit',
        meili_sync: 'Meili Sync',
        complete: 'Complete',
        on_truncate_clear_xrefs: 'On: TRUNCATE clears xrefs/apps too (initial full load); Off: only clear products, keep related tables (refresh main table separately)',
        auto_recognized_entity_entity: 'Auto-recognized entity={entity}, file: {name}',
        file_filled_name_entity: 'File filled: {name} (entity needs manual select)',
        dropped_total_files_only: 'Dropped {total} files, only first used: {name}',
        on_etl_file: 'Drop here to fill ETL file path',

        cancel_signal_sent_code: 'Cancel signal sent (code: {code}), task will terminate soon',
        // V24-F103 i18n residue fix: full rebuild Meilisearch index text
        full_rebuild: 'Full Rebuild',
        full_rebuild_tip: 'Clears all Meilisearch documents and re-syncs from PostgreSQL. Mutually exclusive with ETL tasks.',
        full_rebuild_alert_title: 'Execution will clear all Meilisearch documents and re-sync. Search will be briefly unavailable during this period.',
        full_rebuild_alert_desc: 'Use cases: force rebuild after index schema change / data drift repair / schema field update',
      },
      success: {
        dry_run_validation_completed: 'dry-run validation completed',
        triggered_etl_background_execute: 'Triggered ETL, background execute',
        phrase_21459: 'Cleared',
        // V3(2026-08-25): P0 import wizard
        template_downloaded: 'Template downloaded (3 sheets: products/xrefs/apps)',
        file_uploaded: 'File {name} uploaded, path filled',
        entity_auto_detected: 'Auto-detected {name} as: {entity} (change type above if wrong)'
      },
      templatetext: {
        immediately_import: 'Immediately Import',
        execute_dry_run: 'Execute dry-run',
        expand_all: 'Expand All {count} rows',
        collapse_show_front_rows: 'Collapse (show top 10 rows)',
        cancel_task: 'Cancel Task',
      },
      warning: {

      },
      reindex_confirm_body: 'Full reindex clears all Meilisearch documents and re-syncs from PostgreSQL; search is briefly unavailable. Continue?',
      danger_confirm_title: 'Confirm dangerous operation',
      reindex_cancelled: 'Full reindex cancelled',
      reindex_failed_detail: 'Full reindex failed: {error}',
      reindex_done: 'Full reindex completed: {message}',
      reindex_busy: 'A reindex task is already running; wait for it to finish before triggering another',
      unknown_error: 'Unknown error',
      reindex_failed: 'Full reindex failed',
      skip_breakdown: 'Skip / error breakdown (live)',
      skip_total: 'Total skipped',
      skip_oem_missing: 'OEM missing',
      skip_mr1_missing: 'MR.1 missing',
      skip_empty_field: 'Empty field',
      skip_duplicate: 'Duplicates removed',
      skip_type_mismatch: 'Type mismatch',
      skip_errors: 'Error count',
      skip_index_pending: 'Index pending sync',
      cascade_mode: 'cascade (clear related tables)',
      reindex_disabled_busy: 'An ETL task is running; full reindex is unavailable',
    },
    alertsview: {
      page_title: 'Alert Center',
      btn: {
        test: 'Test Alert',
        rules: 'Alert Rules'
      },
      kpi: {
        total_7d: '7d Total',
        sent: 'Sent',
        failed: 'Failed',
        suppressed: 'Suppressed',
        p0: 'P0 Critical',
        p1: 'P1 Data',
        last_7d: 'Last 7 days',
        send_success: 'Send success',
        send_failed: 'Send failed',
        suppressed_in_window: 'In suppress window',
        severity_p0: 'Severity P0',
        severity_p1: 'Severity P1'
      },
      filter: {
        type: 'Type',
        severity: 'Severity',
        status: 'Status',
        all: 'All'
      },
      table: {
        title: 'Alert History',
        records: 'records',
        severity: 'Severity',
        type: 'Type',
        title_col: 'Title',
        channel: 'Channel',
        status: 'Status',
        sent_at: 'Sent At',
        actions: 'Actions',
        detail: 'Detail'
      },
      detail: {
        title: 'Alert Detail',
        id: 'ID',
        severity_type: 'Severity / Type',
        title_col: 'Title',
        channel_status: 'Channel / Status',
        sent_at: 'Sent At',
        recipients: 'Recipients',
        error: 'Error',
        content: 'Full Payload',
        response: 'Channel Response'
      },
      rules: {
        title: 'Alert Rules',
        empty: 'No rules (insert into alert_rules table or call backend API)',
        type: 'Type',
        severity: 'Severity',
        channels: 'Channels',
        enabled: 'Enabled'
      },
      test: {
        triggered_by_user: 'Manually triggered by current user'
      },
      history_load_failed: 'Failed to load alert history',
      stats_load_failed: 'Failed to load alert stats; the main table is unaffected',
      test_alert_subject: '[Test] Manual test alert',
      alert_disabled: 'Alerting is disabled (alert.enabled=false)',
      no_channel: 'No channel available (configure alert.webhook_url etc.)',
      test_sent: 'Test alert sent: {count} channel(s) succeeded',
      test_failed: 'Test alert failed: {count} channel(s) failed',
      rule_enabled: 'Rule {type} enabled',
      rule_disabled: 'Rule {type} disabled',
    },
    helpview: {
      string: {
        xlsx_to: 'Drag XLSX here',
        search: 'Search',
        alternative_brand_cross_references: 'Alternative brand manufacturer (cross_references.oem_brand), e.g.: Mann, Bosch, Mahle',

        product_name_e_g: 'Product main name (e.g.: Oil Filter, Fuel Filter), affects frontend product page',

        product_name_model_back: 'Product sub-name/model suffix (e.g.: OF100)',
        category_oil_fuel_air: 'Fixed categories: hydraulic / air / fuel / oil / cabin / separator / breather / process / accessory / others, sort_order determines frontend sort order',
        type_type: 'Type',
        alternative_brand_oem_number: 'Alternative brand OEM number (5.27M distinct), dictionary for typeahead',
        filter_media_name_model: 'Filter media name + model (2-field dict), e.g.: Cellulose / A020',
        media_media: 'Media',
        machine_brand_model_name: 'Machine brand + model + name, aggregated by 4 categories: Agriculture / Commercial / Construction / others',
        machine_model_machine: 'Machine Model',
        engine_brand_model: 'Engine Brand + Model',
        engine_engine: 'Engine',
        for_input_oem_number: 'Why does inputting OEM number return no search results?',
        check_if_oem_is: 'Check if the OEM is in products.oem2 field (Note: not cross_references.oem_brand). Public page uses oemNoDisplay / oem2, Admin search uses any field.',
        oem_yes_no_in: 'Check if the OEM is in product table oem2 field (Note: not cross_references.oem_brand). Frontend published uses oemNoDisplay',
        for_add_product_typeahead: 'Why does typeahead on Add Product not suggest the desired value?',
        dictionary_is_maintained_in: 'Dictionary is maintained in admin, need to add value in "Dictionary Management" → target dict → Add. typeahead only returns existing values (top 20 by sort_order).',
        dictionary_management: 'Dictionary Management',
        dimensions_search_h_back: 'Dimensions search (H1 = 100) returns 0 results, but the product exists in DB?',
        dimensions_search_default_mm: 'Dimensions search default tolerance ±5mm (fixed, not configurable), i.e. 95-105. If product H1 = 110, no match. Use smaller H1 value or precise ID query.',
        etl_trigger_back_in: 'ETL trigger stuck in reading status?',
        reading_phase_is_streaming: 'reading phase is streaming COPY staging, large files (1M rows) may take 30-60s. If no progress after 5 minutes, check backend log (output/SPIKE-REPORT-*.md) for SQL errors.',
        batch_delete_product: 'How to batch delete products?',
        in_admin_product_list: 'In admin product list, select multiple rows → top "Batch Discontinue" button. Discontinue = is_discontinued=true, hidden on public page, history preserved. For physical delete, use SQL (carefully).',
        upload_image_back_frontend_sho: 'Uploaded image not showing on frontend?',
        check_product_ispublished_true: 'Check (1) product isPublished=true (2) slot 1-6 range (3) browser console for OSS pre-signed URL 1h validity. If expired, reload product page.',
        product_ispublished_true_listed: 'Check (1) product isPublished=true (listed) (2) slot 1-6 range (3) browser console for OSS pre-signed URL 1h validity',
        enter_admin: 'Login',
        mode_full_load_insert: '+ Mode (full-load / insert-only / upsert), click',
        // V24-F103 i18n residue fix: HelpView static doc content i18n
        page_title: 'Admin Operation Guide',
        page_subtitle: '5 modules: Quick Start / Dictionary Specs / Bulk Import / Search Tolerance / FAQ',
        quick_start_title: '1. Quick Start (5 steps)',
        quick_start_step1: 'Click “Login” in the top-right corner and use the account and password assigned by your administrator. For a new deployment, ask the system administrator to configure an account first.',
        quick_start_step2: 'Dictionary Management → seed 8 dictionaries (first deploy): run spike-test/_seed_dict_*.py (6 scripts)',
        quick_start_step3: 'ETL Trigger → select products.xlsx / xrefs.xlsx / apps.xlsx, recommend "full-load" mode',
        quick_start_step4: 'Product Management → query by 8 fields / OEM / bulk paste, click product to enter detail',
        quick_start_step5: 'Product detail page supports uploading 6 images (slot 1-6) + editing 7 partition fields (admin product form)',
        dict_norms_title: '2. Dictionary Specs (8 items)',
        dict_norms_desc: 'Dictionary = admin-maintained standard value set. Public typeahead / admin form / public search all read from dictionary, ensuring site-wide consistency.',
        col_dict: 'Dict',
        col_field: 'Ref Field',
        col_desc: 'Description',
        col_unit: 'Unit',
        col_example: 'Example',
        dict_drag_tip: '💡 Drag-sort: the ≡ handle on each row of dictionary admin page, sort_order persisted, public display sorted by sort_order asc.',
        batch_import_title: '3. Bulk Import Flow (XLSX drag-drop)',
        batch_import_step1: 'Prepare Excel: products / xrefs / machine_applications tables (column names see ETL Trigger page)',
        batch_import_step2: 'ETL Trigger page → drag XLSX file → auto-detect entity + mode (recommend full-load, insert-only for additions)',
        batch_import_step3: 'Progress 5 stages: reading → staging → inserting → committing → meili-sync, any failure can pause/resume',
        batch_import_step4: 'On completion, a row is written to etl_progress_log (with read/stage/inserted/skipped/missing_oem/error counts)',
        batch_import_step5: 'Admin product management "Search" to verify imported data is queryable',
        batch_import_perf: '⚠ Performance: 1M products full-load ~2-3 min, 5M xrefs ~5-8 min, 1M apps ~2 min (PG local test data)',
        search_tolerance_title: '4. Search Tolerance (±5mm fixed)',
        search_tolerance_desc: 'Dimension fields (H1-H4 / D1-D4) search default ±5mm tolerance, i.e. H1=100 matches products with H1∈[95,105]. Backend AdminProductService hardcodes tolerance=5, frontend does not expose toggle.',
        search_tolerance_combo: 'Multi-field combinations use AND (narrowing), single field match returns (public search supports all 8 fields).',
        field_help_title: 'Field Help (top 10 commonly used)',
        field_help_tip: 'Full field help: hover the ? icon next to each field in admin product form.',
        faq_title: '5. Frequently Asked Questions (FAQ)',
        footer: 'SakuraFilter Admin · Help Docs',
      },
      title: {
        start: 'Quick Start',
        en_v4: 'Dictionary Specs',
        batch_import: 'Batch Import',
        search_v2: 'Search Tolerance',
        common: 'FAQ',
      },
    },
    machinesview: {
      error: {




      },
      label: {



        category: 'Category',

      },
      placeholder: {

        e_g_empty: 'e.g.: 0 451 103 001 (optional)',
        e_g_tractor_x: 'e.g.: Tractor X300 (optional)',
        select: 'Select one of the 4 categories',
      },
      string: {
        add_machine_model: 'Add Machine Model',
        unique_3_fields: '3 fields form UNIQUE index, any field nullable',
      },
      success: {




      },
      title: {
        add_machine_model: 'Add Machine Model',
        edit_machine_model: 'Edit Machine Model',
      },
      warning: {
        machine_model_brand_cannot_be: 'Machine Model Brand cannot be empty',
        machine_model_brand_length: 'Machine model brand must not exceed 200 characters',

      },
      // P1 Task 3: tree + batch bind button labels
      btn: {
        view_tree: 'View 3-Level Tree',
        batch_bind_mr1: 'Batch Bind MR.1',
        // Phase 4: official machine enable/disable entry
        oem_toggle: 'Machine Availability',
      },
      // Phase 4: official OEM machine enable/disable dialog
      oem_toggle: {
        title: 'Machine Availability (Catalog Visibility)',
        hint: 'Disabled machines disappear from the public catalog, filters and typeahead. Records are kept and can be restored anytime.',
        search_placeholder: 'Search brand / model / name',
        enabled: 'Enabled',
        disabled: 'Disabled',
        enable: 'Enable',
        disable: 'Disable',
        enabled_tip: 'Enabled, visible on public pages immediately',
        disabled_tip: 'Disabled, hidden from public pages immediately',
      },
      // P1 Task 3: tree dialog labels
      tree_dialog: {
        title: 'Machine 3-Level Tree (Category → Brand → Model)',
        node_count: '{count} machine models',
      },
      // P1 Task 3: batch bind dialog labels
      bind_dialog: {
        title: 'Batch Bind MR.1 to Machine',
        label_machine: 'Machine',
        label_mr1_list: 'MR.1 List (one per line)',
        label_replace: 'Bind Mode',
        replace_append: 'Append (keep existing bindings)',
        replace_replace: 'Replace (clear existing bindings)',
        placeholder_mr1: 'Paste MR.1 numbers, one per line',
        submit: 'Submit Bind',
        result_title: 'Bind Result',
        result_bound: 'Bound',
        result_skipped: 'Skipped (already bound)',
        result_removed: 'Removed',
        result_not_found: 'MR.1 not found ({count})',
        success: 'Bind complete',
        partial: 'Partial success',
        error_machine_required: 'Please select a machine',
        error_mr1_empty: 'MR.1 list cannot be empty',
      },
      col_brand: 'Brand',
      col_model: 'Model',
      col_name: 'Name',
      col_category: 'Category',
      category_hint: 'P2.3: the 4 categories (Agriculture/Commercial/Construction/others) drive scenario-based brand grouping on the public site',
    },
    mediasview: {
      error: {





      },
      label: {
        media_name: 'Media Name',
        media_model: 'Media Model',

      },
      placeholder: {
        search_media_name_or: 'Search Media Name or Model',
        e_g_cellulose_synthetic: 'e.g.: Cellulose / Synthetic / Carbon',
        e_g_m_m: 'e.g.: 5μm / 10μm (optional)',
      },
      string: {
        add_media: 'Add Media',
        uniqueHint: 'Optional; (name, model) together form the UNIQUE index',
      },
      success: {





      },
      title: {
        add_media: 'Add Media',
        edit_media: 'Edit Media',
      },
      warning: {
        media_name_cannot_be: 'Media Name cannot be empty',
        media_name_length: 'Media name must not exceed 100 characters',

      },
    },
    oembrandsview: {
      export_csv: 'Export CSV',
      import_csv: 'Import CSV',
      import_done: 'Import done',
      export_failed: 'Export failed, retry later',
      import_failed: 'Import failed, check format (each line: brand[,sortOrder[,deleted]])',
      import_partial_fail: 'Some rows failed',
      error: {

      },
      label: {


      },
      placeholder: {
        search_brand: 'Search Brand',

      },
      string: {



        add_brand: 'Add Brand',


      },
      success: {





      },
      title: {

        add_oem_brand: 'Add OEM Brand',
        edit_oem_brand: 'Edit OEM Brand',
      },
      warning: {
        brand_cannot_be_empty: 'Brand must not be empty',
        brand_length: 'Brand must not exceed 100 characters',
      },
    },
    oemno3sview: {
      label: {
        oem3: 'OEM 3',
      },
      error: {





      },
      placeholder: {
        search_oem: 'Search OEM 3',
        e_g: 'e.g.: 11427622448',
      },
      string: {
        add_oem: 'Add OEM 3',
      },
      success: {



      },
      title: {
        add_oem: 'Add OEM 3',
        edit_oem: 'Edit OEM 3',
      },
      warning: {
        oem_cannot_be_empty: 'OEM 3 cannot be empty',
        oem_length: 'OEM 3 must not exceed 200 characters',

      },
    },
    orphansview: {
      title: 'Orphan Machine Management',
      hint: 'These machines are not linked to any product. After linking, they appear in the product detail "Machine Applications".',
      search_placeholder: 'Search brand / model / name',
      total_orphans: 'Total orphans: {total}',
      filtered: 'Filtered: {keyword} ({total})',
      col: {
        id: 'ID',
        brand: 'Brand',
        model: 'Model',
        model_name: 'Model Name',
        category: 'Category',
        created_at: 'Created At',
      },
      action: {
        link: 'Link',
      },
      dialog: {
        title: 'Link to Product',
        linked_success: 'Linked: {mr1}',
        search_product: 'Search Product (OEM / MR1)',
        search_placeholder: 'Enter OEM or MR.1',
        col_id: 'ID',
        col_mr1: 'MR.1',
        select_hint: 'Select a product then click "Confirm Link"',
        confirm_link: 'Confirm Link',
      },
      error: {
        load_failed: 'Failed to load orphan list',
        select_product: 'Please select a product first',
        link_failed: 'Link failed',
      },
      success: {
        linked: 'Linked: {mr1}',
      },
    },
    perfview: {
      label: {
        pause_auto_refresh: 'Pause Auto Refresh',
        on_auto_refresh: 'Turn on auto refresh',
        refresh: 'Refresh interval',
      },
      string: {
        total_requests: 'Total Requests',
        error_rate_label: 'Error Rate',
        sample_time: 'Sample Time',
        health_probe: 'Health Probe',
        current_token: 'Current Token',
        source_data: 'Source Data',
        operator: 'Operator',
        token_not_found_auth: 'Token not found in auth config',
        perf_ring_buffer_tip: 'Ring buffer: last {sec}s of samples',
        p_ms_ms_ms: 'P95 = {ms}ms (≥1000ms Critical)',
        p_ms_ms_ms_v2: 'P95 = {ms}ms (≥500ms Warning)',
        error_rate_pct_critical: 'Error Rate = {pct}% (≥10% Critical)',
        error_rate_pct_warning: 'Error Rate = {pct}% (≥5% Warning)',

        en_v5: 'Ready',
        downgrade: 'Downgrade',

        refresh_failed: 'Refresh Failed',
        subtitle: 'P5.5 backend performance instrumentation — P50/P95/P99 + error rate + health probe + token rotation',
        response_time: 'Response time (last {count} samples)',
        p50_median: 'P50 (median)',
        error_requests: 'Error requests',
        token_rotation: 'X-Admin-Token rotation status',
        token_preview: '{prefix}…({len} chars)',
        previous_token_len: '{len} chars (transition period)',
        no_previous_token: 'None (stable)',
        last_rotated: 'Last rotated',
      },
      templatetext: {
        pause_v2: '⏸ Pause',
        refresh_v2: 'Refresh …',
        refresh: '↻ Refresh',
        alert: '⚠ Critical Alert',
        warning: '⚠ Warning',

        en: 'Alive',

        en_appsettings_json: 'appsettings.json (fallback)',
        db_load: 'DB ( Load)',
      },
    },
    productformview: {
      confirm: {
        oem3_switch_title: 'Switch main image OEM 3',
        oem3_switch_body: 'Switching OEM 3 makes the existing main image (linked OEM 3: {oem3}) stop matching.\n'
          + 'The old image is not deleted automatically; re-uploading writes a new file named after the new OEM 3.\n'
          + 'Continue switching?',
        continue_switch: 'Continue',
      },
      error: {
        data_has_been_modified_by: 'Data has been modified by another admin, Please refresh and retry',
        product_already_exists_please: 'Product already exists, Please check the OEM number',
        anchor_required: 'Fill in OEM 2, MR.1, or at least one cross-reference OEM NO.3',
        conflict_xref_occupied: 'This number is already used as a cross-reference OEM NO.3 by another product',
        conflict_mr1_occupied: 'This MR.1 is already assigned to another product',
        mr1_or_oem2_required: 'Fill in either MR.1 or OEM 2',
        mr1_format: 'MR.1 must be 1-10 letters/digits/underscores/hyphens',
        load_failed: 'Failed to load product',
        validation_failed: 'Form validation failed. Check MR.1 format or required fields',
        oem_no1_missing: 'OEM NO 1 is missing; cannot upload image',
        slot_out_of_range: 'Detail image slot must be between 2 and 6 (current {slot})',
        image_upload_failed: 'Product created, but image upload failed; retry in the catalog edit drawer',



      },
      label: {



        oem_required: 'OEM 2',

        remark: 'Remark',




        bypass_valve_lr: 'Bypass Valve LR',
        bypass_valve_hr: 'Bypass Valve HR',

        collapse_pressure_bar: 'Collapse Pressure (bar)',



        master_box_qty: 'Master Box Qty',
        master_carton_kg: 'Master Carton Weight (kg)',
        master_carton_length_mm: 'Master Carton Length (mm)',
        master_carton_width_mm: 'Master Carton Width (mm)',
        master_carton_height_mm: 'Master Carton Height (mm)',
        master_box_volume_m: 'Master Box Volume (m³)',
      },
      placeholder: {


        brand_input_auto: 'Brand (Input Auto Complete)',
        oem_input_auto: 'OEM 3 (Input Auto Complete)',

        input_auto_name_model: 'Input Auto Complete (name/model OR match)',


        brand_required: 'Brand (Required)',
        model_required: 'Model (Required)',


        engine_model: 'Engine Model',
      },
      string: {
        by_modify: 'by Modify',
        by_user_modify: 'by other user',
        slot_slot_uploaded: 'Detail image slot {slot} uploaded',
        slot_slot_deleted: 'Detail image slot {slot} deleted',
        edit_product_id: 'Edit Product #{id}',
        product_not_found: 'Product Not Found',
        cross_reference_count: '② Cross-Reference ({count})',
        machine_applications_count: '⑥ Machine Applications ({count})',
        add_xref: '+ Add Cross-Reference',
        add_machine_app: '+ Add Machine Application',
        back_to_list: 'Back to List',
        load_failed_subtitle: 'Failed to load product data. Please retry or go back to list.',
        restore: 'Restore',
        discard: 'Discard',
        conflict_recover_title: 'Recover from data conflict',
        restore_draft: 'Restore draft',
        discard_draft: 'Discard draft',
        draft_confirm_body: 'A local draft (your previous input) was found. Restore it?'
          + 'Restore overwrites the current form with the draft; Discard loads the latest server data',
        full_product_info: 'Full product info',
      },
      success: {
        saved: 'Saved',
        created: 'Created',
        oem3_switched: 'OEM 3 switched. Re-upload the main image to match',
        draft_restored: 'Local draft restored. Review it before saving again',
        draft_discarded: 'Local draft discarded. Latest server data loaded',
        main_image_staged: 'Main image staged; it will be saved with the product',
        main_image_uploaded: 'Main image uploaded',
        main_image_deleted: 'Main image deleted',
        detail_image_staged: 'Detail image slot {slot} staged; it will be saved with the product',
        dim_line_on: 'Dimension guides enabled',
        dim_line_off: 'Dimension guides disabled',
      },
      templatetext: {
        add_product: 'Add Product',
      },
      title: {
        basic_info: 'Basic Info',
        dimensions_mm: '③ Dimensions (mm)',

        image: '⑦ Image (1-6 slots)',
      },
      warning: {
        please_first_save_product_then: 'Please first Save Product then Upload Image',
        select_oem3_first: 'Select the OEM 3 linked to the main image first',
      },
      mr1_pending: 'To be defined by the customer; not filled in this flow',
      mr1_optional: 'Optional, 1-10 letters/digits/underscores/hyphens',
      raw_hint_ratio: 'Raw value, e.g. 1/2',
      raw_hint_na: 'Raw value, e.g. N/A',
      raw_hint_bar: 'Raw value, e.g. 1.2 bar',
      main_image_title: 'Main image (named by OEM 3, slot=1)',
      linked_oem3: 'Linked OEM 3:',
      select_oem3: 'Select OEM 3',
      overlay_dimension: 'Overlay dimension guides (D1 × H1)',
      delete_main_image: 'Delete main image',
      detail_image_title: 'Detail images (shared by product anchor, slot 2-6)',
      dimension_line: 'Dimension guides',
    },
    productname1sview: {
      error: {

      },
      label: {


      },
      placeholder: {
        search_product_name: 'Search Product Name 1',
        e_g_oil_filter: 'e.g.: OIL FILTER',
      },
      string: {
        add_product: 'Add Product Name 1',
      },
      success: {





      },
      title: {

        add_product: 'Add Product Name 1',
        edit_product: 'Edit Product Name 1',
      },
      warning: {
        product_name_cannot_be: 'Product Name 1 cannot be empty',
        product_name_length: 'Product Name 1 must not exceed 200 characters',
      },
    },
    productname2sview: {
      error: {





      },
      label: {

      },
      placeholder: {
        search_product_name: 'Search Product Name 2',
        e_g_spin_on: 'e.g.: SPIN-ON',
      },
      string: {
        add_product: 'Add Product Name 2',
      },
      success: {





      },
      title: {
        add_product: 'Add Product Name 2',
        edit_product: 'Edit Product Name 2',
      },
      warning: {
        product_name_cannot_be: 'Product Name 2 cannot be empty',
        product_name_length: 'Product Name 2 must not exceed 200 characters',

      },
    },
    productsview: {
      aria: {
        oem_search: 'OEM 2 Search',
        mr_search: 'MR.1 Search',
        product_name_search: 'Product Name Search',
        filter_by_type: 'Filter by Type',
        oem_batch_search: 'OEM 3 Batch Search',
      },
      label: {
        old_value: 'Old value',



        discontinued: 'Discontinued',
        update: 'Update',
        action: 'Action',

        field: 'Field',
        value: 'New Value',
      },
      placeholder: {

        oem_batch_count: 'OEM 3 batch Count',



        efficiency: 'Efficiency',




      },
      string: {
        all_columns: 'All columns',
        columns: 'Core Columns',
        load_failed: 'Failed to load product list',
        typeahead_failed: 'Failed to load suggestions; you can still type and filter manually',
        legacy_product_readonly: 'This legacy compatibility record is not in the official OEM catalog and cannot be edited here; maintain it via the formal import or catalog.',
        cat_img_load_failed: 'Failed to load catalog images',
        cat_img_saved: 'Catalog image saved',
        cat_img_save_failed: 'Failed to save catalog image',
        cat_img_deleted: 'Catalog image deleted',
        cat_img_delete_failed: 'Failed to delete catalog image',
        cat_edit_load_failed: 'Failed to load catalog edit data',
        cat_override_saved: 'Catalog overrides saved',
        cat_override_conflict: 'The catalog was modified by another user; close and reopen before saving',
        cat_override_save_failed: 'Failed to save catalog overrides',
        history_load_failed: 'Failed to load history',
        compare_min: 'Select at least 2 OEM catalog records to compare',
        compare_max: 'You can compare at most 6 OEM catalog records',
        placeholder_mr1: 'MR.1 (to be defined by customer)',
        text_fields: 'Text fields',
        size_range: 'Size range (mm)',
        tolerance_mm: 'Tolerance (mm):',
        total_exact: '{total} items in total',
        expandedPairs: '{rows} brand↔number rows expanded from {products} products',
        hiddenPairs: '{count} additional pairs omitted (30-row cap per product)',
        viewAllPairs: 'View all pairs ({count})',
        allPairsTitle: 'All pairs (OEM NO.1: {oem})',
        allPairsTotal: '{total} pairs in total, one brand ↔ number per row',
        total_estimated: 'About {total} items (estimated)',
        machine_app: 'Machine applications',
        clear: 'Clear',
        apply: 'Apply',
        no_oem2_hint: 'OEM 2 was not provided in any of the three imported files',
        no_media_model_hint: 'MediaModel was not provided in any of the three source tables; add it via catalog edit',
        edit_override_title: 'Edit OEM catalog overrides',
        anchor_readonly_hint: 'OEM NO 1 is the only anchor and is read-only; MR.1 can be set and saved separately below.',
        mr1_edit_placeholder: 'Leave empty for no MR.1',
        mr1_edit_hint: 'MR.1 is saved separately from overrides; saving it empty clears the current mapping.',
        mr1_save: 'Save MR.1',
        mr1_saved: 'MR.1 saved',
        mr1_save_failed: 'Failed to save MR.1',
        mr1_format_invalid: 'MR.1 must be 1-10 letters, digits, underscores or hyphens',
        mr1_conflict: 'This MR.1 is already mapped to another OEM number',
        tab_basic: 'Basic info',
        product_name_1: 'Product name 1',
        tab_dimensions: 'Dimensions',
        tab_performance: 'Performance',
        remark: 'Remark',
        tab_images: 'Images',
        image_slot: 'Image {slot}',
        no_image: 'No image',
        save_reason: 'Save reason',
        save_reason_placeholder: 'Describe why this manual override is needed',
        save_override: 'Save overrides',
        col_type: 'Type',
        history_start: 'Start',
        history_end: 'End',
        history_count: 'Count',
        history_total: '{total} records',
        history_page_hint: '(this page {shown} / limit {limit})',
        loading_dots: 'Loading...',
        reset: 'Reset',
        no_history: 'No history',
        no_field_change: 'No field-level changes',
        load_more: 'Load more',
        all_loaded: 'End of list',
      },
      success: {
        discontinued_v2: 'Discontinued',

      },
      title: {
        filter: 'Advanced Filter',
        en_v6: 'Change History',
      },
      warning: {

        please_select_pcs_product: 'Please select 2-6 pcs Product',
        at_most_compare_pcs: 'At most Compare 6 pcs',
      },
    },
    typesview: {
      error: {





      },
      label: {

      },
      placeholder: {
        search_type: 'Search Type',
        e_g_oil_fuel: 'e.g.: hydraulic / air / fuel / oil / cabin / separator / breather / process / accessory / others',
      },
      string: {
        add_type: 'Add Type',
        source_name_table: 'Exact name-table hit',
        source_regex: 'Regex fallback',
        source_prefix: 'OEM prefix family consensus',
        source_unclassified: 'To be decided',
        source_unknown: 'Unknown',
        reason_name_missing: 'No name from any of the three sources',
        reason_name_generic: 'Name has no category word',
        hint_name_missing: 'Add a product name (with category)',
        hint_name_generic: 'Rewrite the name to a concrete category',
        need_manual: 'Manual decision required',
        export_failed: 'Export failed, please retry later',
        families_refreshed: 'Category derivation re-run; {count} products changed',
        families_refresh_failed: 'Failed to re-run category derivation, please retry later',
        basis_title: 'Category derivation basis',
        basis_summary: '{total} products · name table {nameTable} · regex {regex} · prefix {prefix} · to decide {unclassified}',
        counting: 'Counting…',
        no_summary: 'No category statistics',
        unclassified_reason_label: 'Reason to be decided:',
        basis_paragraph1: 'Product families are derived in three tiers: name table (717 manual decisions) → regex fallback → OEM prefix family consensus (prefix ≥90% agreement and sample ≥30). The products below got no conclusion from any tier, so they stay in "Others" instead of being force-classified.',
        basis_paragraph2a: 'Source files were verified: their common trait is ',
        basis_paragraph2b: 'zero type evidence',
        basis_paragraph2c: ' — the name is only Filter / Complete Filter, with no spec and no machine applications. This is not "competitor numbers mixed into the source table" (self references and the absence of HIFI brand are equally common in normal data).',
        basis_paragraph3: 'To classify them, use the source row number to fill in the name in OEM NUMBER0827.xlsx or assign a category manually, then re-run derivation and they will be placed automatically.',
        export_csv: 'Export pending list (CSV)',
        refresh_families: 'Re-run category derivation',
        refresh_families_hint: 'Click here after adding names or renaming in product management; unclassified items will be placed automatically',
        col_oem: 'OEM number',
        col_product_name: 'Product name',
        no_name: '(no name)',
        col_reason: 'Missing reason',
        col_source_row: 'Source row',
        col_brands: 'Brands involved',
        col_brand_count: 'Brand count',
        col_xref_rows: 'Cross refs',
        col_app_rows: 'Machine apps',
        col_spec: 'Spec',
        spec_missing: 'Missing',
        spec_present: 'Yes',
        footer_hint: 'Showing the first 200 of {total}. Source view: catalog.unclassified_products; source row numbers were verified against OEM NUMBER0827.xlsx for exact lookup.',
      },
      success: {
        sort_order_saved_frontend: 'Sort Order Saved, frontend Product P2.3 Immediately take effect',
      },
      title: {
        add_type: 'Add Type',
        edit_type: 'Edit Type',
      },
      warning: {
        type_cannot_be_empty: 'Type cannot be empty',
        type_length: 'Type must not exceed 50 characters',
      },
    },
    usersview: {
      label: {
        user_list: 'User List',
        login_audit: 'Login Audit',

        password: 'Password',



        enable_status: 'Enable Status',
        password_v2: 'New Password',
      },
      placeholder: {
        login_username: 'Login Username',


      },
      string: {

        password_of_user_has: 'Password of {user} has been Reset',
        admin_admin: 'Admin (admin)',
        action_operator: 'Operator (operator)',
        read_only_viewer: 'Read-only (viewer)',
        jwt_admin_only: 'JWT auth · admin role only',
        col_username: 'Username',
        col_role: 'Role',
        col_email: 'Email',
        col_status: 'Status',
        col_last_login: 'Last login',
        col_created: 'Created',
        active: 'Active',
        inactive: 'Disabled',
        reset_password: 'Reset password',
        no_users: 'No users',
        col_login_time: 'Login time',
        col_result: 'Result',
        col_fail_reason: 'Failure reason',
        result_success: 'Success',
        result_fail: 'Failure',
        no_audit: 'No audit records',
        create: 'Create',
        confirm_reset: 'Confirm reset',
      },
      success: {
        user_created: 'User Created',
        user_updated: 'User Updated',

        logout: 'Logout',
      },
      title: {
        add_user: 'Add User',
        edit_user_user: 'Edit User: {user}',
        reset_password_user: 'Reset Password: {user}',
      },
      warning: {
        password_at_least_pcs: 'Password must be at least 8 characters',
        password_at_least_pcs_v2: 'New password must be at least 8 characters',
        username_cannot_be_empty: 'Username cannot be empty',
      },
    },
    // V24-F72: 补充 errorview aria key (AdminErrorView 用)
    errorview: {
      aria: {
        trigger_test_error: 'Trigger test error',
      },
      string: {
        breadcrumbs_label: 'Breadcrumbs ({count})',
        subtitle: 'Batch 6c — frontend error monitoring (offline-first, localStorage, max 200)',
        trigger_test_error: 'Trigger test error',
        trigger_promise: 'Trigger promise rejection',
        trigger_message: 'Trigger message',
        refresh: '↻ Refresh',
        export_json: 'Export JSON',
        clear: 'Clear',
        clear_confirm_title: 'Confirm clear',
        clear_confirm_body: 'Clear all error logs? This cannot be undone.',
        clear_confirm_ok: 'Clear all',
        auto_refresh_interval: 'Auto refresh interval',
        manual: 'Manual',
        total: 'Total',
        level: 'Level:',
        filter_by_level: 'Filter by level',
        all: 'All',
        search_placeholder: 'Search message / type / tags…',
        search_aria: 'Search errors',
        showing: 'Showing {shown} / {total}',
        no_events: 'No error logs',
        select_hint: '← Select an event on the left to see details',
        copy_json: 'Copy JSON',
        time: 'Time:',
        type: 'Type:',
      },
    },
    // 2026-08-01: AdminXrefReorderView i18n 化 (V24-F86 页面补充)
    xrefreorder: {
      page_title: 'OEM Whitelist Management',
      page_subtitle: 'Drag to adjust OEM 3 display order within the whitelist (smaller = higher priority, bidding-like ranking) · Auto-save · Refresh & retry on conflict · Whitelisted products only',
      brand_label: 'Brands ({count})',
      add_brand: '+ Add',
      brand_whitelist_count: 'Whitelist {count} / {total} items · brand sort: {sortOrder}',
      brand_drag_hint: 'Drag ⋮⋮ to reorder brands (disabled while searching)',
      pin_brand: 'Pin brand {brand} to top',
      show_more_brands: 'Show more ({shown}/{total})',
      success_brand_order: 'Brand order saved',
      err_save_brand_order: 'Failed to save brand order',
      field_brand_existing: 'Existing in brand',
      brand_existing_placeholder: '🔍 Search OEM 3 / MR.1 within this brand',
      brand_existing_no_data: 'No products in this brand yet — use "Linked product" below',
      brand_existing_hint: 'Picking one fills product and OEM 3; use "Linked product" to add something not listed',
      brand_existing_whitelisted: 'In whitelist',
      no_brand_data: 'No brand data',
      select_brand_placeholder: 'Select a brand',
      total_info: '({total} items, page {page}/{totalPages})',
      search_placeholder: 'Search OEM 3 in whitelist',
      add_to_whitelist: 'Add to whitelist',
      save_order: 'Save order',
      mr1_label: 'MR.1: {mr1}',
      unpublished: 'Unpublished',
      sort_label: 'sort: {sortOrder}',
      edit: 'Edit',
      remove_from_whitelist: 'Remove from whitelist',
      empty_no_whitelist: 'No whitelist maintained for this brand yet. Click "Add to whitelist" to pick products to feature',
      empty_select_brand: 'Select a brand on the left',
      dialog_add_title: 'Add to whitelist',
      dialog_edit_title: 'Edit OEM 3',
      field_current_brand: 'Brand',
      field_product: 'Linked product',
      product_placeholder: '🔍 Search product (MR.1 / name / OEM no.)',
      field_oem_no3: 'OEM 3 No.',
      field_oem2: 'OEM 2',
      field_machine_type: 'Machine type',
      field_is_published: 'Published',
      dialog_add_hint: 'Note: the product joins the whitelist on submit (sort_order = current max + 1), appended to the end; drag to reorder',
      cancel: 'Cancel',
      save: 'Save',
      add_brand_dialog_title: 'Add brand',
      field_brand_name: 'Brand name',
      brand_name_placeholder: 'Enter brand name (e.g. BOSCH, DONALDSON)',
      add_brand_hint: 'Note: the brand joins the dictionary on submit, appended to the end; you can then "Add to whitelist" under it',
      err_load_brands: 'Failed to load brand list',
      err_load_oem_list: 'Failed to load OEM 3 list',
      success_saved_order: 'Saved order of {count} OEM 3 items',
      warn_item_deleted: 'OEM 3 {oemNo3} was deleted by another user. List refreshed, please drag again',
      conflict_message: 'OEM 3 order was modified by another user. Auto-retry failed, please refresh and retry manually. Refresh now?',
      conflict_title: 'Order conflict',
      refresh: 'Refresh',
      err_save_order: 'Failed to save order',
      err_load_detail: 'Failed to load detail',
      err_select_product: 'Please select a linked product',
      err_oem_brand_required: 'oemBrand is required',
      err_oem_no3_required: 'oemNo3 is required',
      success_added: 'Added to whitelist',
      success_edited: 'Saved',
      err_conflict: 'Conflict, please refresh and retry',
      err_save_failed: 'Save failed',
      confirm_remove_message: 'Remove OEM 3 "{oemNo3}" from whitelist? (The product itself is not deleted, it just stops being featured)',
      remove: 'Remove',
      success_removed: 'Removed from whitelist',
      err_remove_failed: 'Remove failed',
      err_brand_name_required: 'Please enter a brand name',
      success_brand_restored: "Brand '{brand}' restored",
      success_brand_added: "Brand '{brand}' added",
      err_brand_exists: 'Brand already exists',
      err_add_brand_failed: 'Failed to add brand',
      // V3(2026-08-24): brand search + soft delete
      brand_search_placeholder: 'Search brands...',
      no_brand_match: 'No matching brands',
      remove_brand_title: 'Remove brand',
      remove_brand: 'Remove brand',
      confirm_remove_brand: 'Remove brand "{brand}"? (soft delete, product data untouched; re-add same name to restore)',
      success_brand_removed: "Brand '{brand}' removed",
      err_remove_brand_failed: 'Failed to remove brand',
      // V3(2026-08-24): product search UX
      product_no_data: 'No matching product, try another keyword',
      product_auto_hint: 'OEM 3 / OEM 2 auto-filled after product selection, editable',
    },
    // 2026-08-01: AdminApiDocsView i18n 化 (批次 6d 页面补充)
    apidocs: {
      page_title: 'API Docs',
      subtitle_batch: 'Batch 6d — OpenAPI 3.0 Browser',
      subtitle_source: '· Live from /swagger/v1/swagger.json',
      loading: 'Loading…',
      refresh: '↻ Refresh',
      stat_modules: 'Modules',
      stat_endpoints: 'Endpoints',
      stat_schemas: 'Data models',
      filter_module_aria: 'Filter by module',
      filter_all_modules: 'All modules',
      search_placeholder: 'Search path / method / summary…',
      search_aria: 'Search endpoints',
      showing_count: 'Showing {shown} / {total}',
      retrying: 'Retrying…',
      retry: 'Retry',
      endpoint_count: '({count} endpoints)',
      copy_curl_aria: 'Copy cURL for {method} {path}',
      no_matching_endpoints: 'No matching endpoints',
      err_swagger_unavailable: 'Swagger unavailable, falling back',
      err_swagger_and_local_unavailable: 'Swagger unavailable and local openapi.json is also unreachable',
      err_swagger_and_openapi_failed: 'Both Swagger and openapi.json failed to load',
    },
    oemcatalogcompareview: {
      load_failed: 'Failed to load OEM catalog comparison',
      back_to_products: 'Back to product management',
      title: 'OEM catalog batch comparison',
      matched: '{matched} / {total} catalog records matched',
      need_two: 'Select at least 2 OEM catalog records to start comparing.',
      not_found: '{count} OEM numbers not matched',
      need_two_matched: 'Only {count} catalog record(s) matched; at least 2 are required to compare.',
      field_image: 'Primary image',
    },
    oemqualityview: {
      load_failed: 'Failed to load data quality; please retry later',
      title: 'OEM data quality',
      subtitle: 'Read-only view of import anomalies; OEM NO 1 is never auto-filled.',
      batch: 'Batch',
      only_format_diff: 'Format-only differences',
      real_conflict: 'Real value conflicts',
      conflict_type: 'Conflict category',
      tab_xref: 'OEM cross refs',
      tab_spec: 'Product spec',
      tab_app: 'Machine applications',
      filter_source: 'Source',
      apply: 'Apply',
      col_candidates: 'Candidates',
      col_category: 'Category',
      col_field: 'Field',
      col_source_row: 'Source row',
      col_spec_conflict: 'Spec conflicts',
      conflict_total: '{total} records, all candidates retained.',
      col_raw: 'Raw data',
      col_time: 'Time',
      col_source: 'Source',
      col_missing_oem: 'Missing OEM NO 1',
      col_issue: 'Issue',
      missing_total: '{total} records, manual confirmation required before backfill.',
    },
    oemcatalogview: {
      unavailable: 'OEM catalog is temporarily unavailable',
      detail_load_failed: 'Failed to load OEM details',
      xref_load_failed: 'Failed to load cross references',
      machine_load_failed: 'Failed to load machine applications',
      title: 'Product management',
      subtitle: 'OEM NO 1 is the only anchor; current official data is read-only and MR.1 is not defined yet.',
      search_placeholder: 'Search OEM NO 1 or product name',
      sum_spec: 'With spec',
      sum_xref: 'Cross refs',
      sum_machine: 'Machine apps',
      sum_mr1: 'MR.1 mappings',
      sum_batch: 'Published batch',
      col_xref: 'Cross refs',
      col_machine: 'Machines',
      col_conflict: 'Conflicts',
      col_product_name: 'Product name',
      col_oem_brand: 'OEM brand',
      col_source_row: 'Source row',
      col_merged_rows: 'Merged rows',
      col_machine_brand: 'Machine brand',
      col_machine_model: 'Machine model',
      col_model_name: 'Model name',
      col_engine_brand: 'Engine brand',
      col_engine_model: 'Engine model',
      col_production_date: 'Production date',
      col_power: 'Power',
      tab_machine: 'Machine applications',
      mr1_empty: 'MR.1 is currently empty',
      currently_empty: 'Currently empty',
      detail_title: 'OEM catalog details',
      readonly_alert: 'Product management anchors on OEM NO 1 and is read-only; MR.1 will be added once defined by the customer.',
      spec_conflict_alert: '{count} spec field(s) conflict; source verification is required.',
      spec_title: 'Spec',
    },
    sitecontentview: {
      logo_placeholder: 'https://.../logo.png (leave empty for default)',
      about_placeholder: 'Company introduction / business description',
      contact_placeholder: 'Contact / address / email / phone',
      news_title_placeholder: 'News title',
      news_date_placeholder: 'Publish date',
      news_body_placeholder: 'News body',
    },
    storageview: {
      minio: 'MinIO (self-hosted)',
      oss: 'Alibaba Cloud OSS',
      r2: 'Cloudflare R2 (recommended for export trade)',
      cdn_placeholder: 'https://img.yoursite.com (optional, CDN acceleration)',
      r2_placeholder: 'https://pub-xxx.r2.dev (optional)',
    },
  },

  common: {

    field: {

      soft_delete_confirm: '? (soft delete, can be restored)',

      slot_must_be_1_to_6: ', must be between 1-6',

      d7_thread: 'D7 Thread',

      d8_thread: 'D8 Thread',

      oem_brand: 'OEM Brand',

      invalid_slot: 'Invalid Slot:',

      no_cancel: 'Do not cancel',

      unlimited: 'Unlimited',

      product_name: 'Product Name',

      e_g_bosch: 'e.g.: BOSCH',

      full_name: 'Full Name',

      all: 'All',

      other_reason: 'Other reason',

      packaging: 'Packaging',

      check_valve_count: 'Check Valve Count',

      engine_brand: 'Engine Brand',

      publish: 'Publish',

      cancel: 'Cancel',

      performance: 'Performance',

      drag_to_sort: 'Drag to set sort order',

      search_any_field: 'Search any field',

      fault: 'Fault',

      ready: 'Ready',

      efficiency_1: 'Efficiency 1',

      efficiency_2: 'Efficiency 2',

      bypass_pressure: 'Bypass Pressure',

      bypass_valve_count: 'Bypass Valve Count',

      downgrade: 'Downgrade',

      no_active_task_to_cancel: 'No active task to cancel',

      detecting: 'Detecting',

      mode: 'Mode',

      temperature_range: 'Temperature Range',

      user_cancelled: 'User cancelled',

      username: 'Username',

      admin_force_cancel: 'Admin override',

      carton_volume_m3: 'Carton Volume (m³)',

      carton_width_mm: 'Carton Width (mm)',

      carton_length_mm: 'Carton Length (mm)',

      carton_height_mm: 'Carton Height (mm)',

      auto_calculated: 'Auto calculated',

      at_least_8_chars: 'At least 8 characters',

      role: 'Role',

      input_autocomplete: 'Input Auto Complete',

      email: 'Email',

      weight_kg: 'Weight (kg)',
    },
      error_001: 'Server is busy, please try again later (Error code: ${status})',
      error_002: 'Network connection failed, please check the network',
      error_003: 'Please enter password',
      error_004: 'Please enter your current password',
      error_005: 'Please enter username',
      info_001: 'OEM Lookup',
      info_002: 'About to trigger ${entity} ETL (${mode}${dryRun ? \', dry run\' : \'\'}), continue?',
      info_003: 'Search message / type / tags…',
      info_004: 'Search path / method / summary…',
      info_005: 'Paste OEM numbers, one per line (tab/line break/comma/semicolon delimited)&#10;Example:&#10;OEN-123&#10;AB/CD/456&#10;Filter 1142',
      info_006: 'Network exception: ${err.message || \'please try again later\'}',
      info_007: 'Request rate limit exceeded, please try again in ${retryAfter || 60}s',
      info_008: 'Try entering 045090',
      info_009: 'Enter product ID to add',
      success_001: 'Added: ${data.items[0].oemNoDisplay}',
      success_002: 'Pause signal sent (code: ${code}), task will terminate soon',
      warn_001: 'Re-enter the new password',
      warn_002: 'Up to 500 OEMs, currently ${oems.length} entered',
      warn_003: 'Compare up to ${MAX_COMPARE} products',
      warn_004: 'Clear confirmation',
      warn_005: 'Confirm discontinued product ',
      warn_006: 'Confirm delete ',
      warn_007: 'Confirm delete brand ',
      warn_008: 'Confirm delete user ',
      warn_009: 'Confirm',
      warn_010: '8 characters or more',
    
    action: {

      product_name_1: 'Product Name 1',

      product_name_2: 'Product Name 2',

      type: 'Type',

      seal_material: 'Seal Material',

      carton_per_pcs: 'carton/pcs',

      load_failed: 'Load failed:',

      operation_failed: 'Operation failed',

      delete_failed: 'Delete failed',

      restore_failed: 'Resume Failed',

      sort_failed: 'Sort Order Failed',

      brand: 'Brand',

      model: 'Model',

      sort_order: 'Sort Order',

      // fix(2026-12-09 走查): 原值 '> No data, Click Right 上' 末尾残留中文字符 "上",
      //   且与后续动作名拼接后语序不通 ("Click Right Add Type to start")。
      //   改为单句式插值, 由本 key 统一控制语序。
      no_data_click_top_right: '> No data, use the button at the top right to',

      empty_dict_hint: '> No data yet. Click "{action}" at the top right to start.',

      created: 'Add',

      updated: 'Updated',

      deleted: 'Deleted',

      restored: 'Resumed',

      sort_order_saved: 'Sort Order Saved',

      ready: 'Ready',

      confirm: 'Confirm',

      resume: 'Resume',

      name: 'Name',

      optional: 'Optional',

      // V24-F72: 补充 common.action 下缺失的通用操作 key
      search: 'Search',
      reset: 'Reset',
      refresh: 'Refresh',
    },
    confirm: 'Confirm',
    cancel: 'Cancel',
    save: 'Save',
    delete: 'Delete',
    edit: 'Edit',
    add: 'Add',
    search: 'Search',
    reset: 'Reset',
    view: 'View',
    back: 'Back',
    loading: 'Loading...',
    retry: 'Retry',
    refresh: 'Refresh',
    export: 'Export',
    import: 'Import',
    copy: 'Copy',
    copied: 'Copied',
    readonly: 'Read-only',
    success: 'Success',
    failed: 'Failed',
    noData: 'No data',
    noResult: 'No matching results',
    loadFailed: 'Load failed, Please Retry or Contact Admin',
    // P-Admin-UX: Common feedback messages (ElMessage.success/warning/error/info)
    //   Prefixed by severity: error/success/info/warn
    //   vue-i18n falls back to key string when missing, so must declare explicitly
    feedback: {
      // ----- Error -----
      error_002: 'Export failed',
      error_003: 'You can compare up to 6 products',
      error_008: 'Copy failed',
      error_009: 'Clear failed',
      error_018: 'Clear failed',
      error_022: 'Failed to load API docs, please check backend Swagger',
      error_023: 'Failed to load local API docs',
      error_029: 'Request failed, please check your network',
      error_045: 'Please enter a search keyword',
      error_048: 'Please add products to compare first',
      // ----- Success -----
      success_002: 'Copied to clipboard',
      success_010: 'Password changed',
      success_012: 'Loaded cached API docs',
      success_014: 'Error logs reloaded',
      success_015: 'All error logs cleared',
      success_016: 'Already in compare list, navigating',
      success_019: 'Logged out',
      // 2026-10-01: copy for the public search page "Clear" button (previously reused the compare-list copy success_016)
      success_020: 'Search cleared',
      // ----- Info -----
      info_004: 'OEM cannot be empty',
      info_005: 'Permission denied, redirected to product management',
      info_017: 'Added to compare',
      info_024: 'No product found for this OEM',
      info_030: 'Network error, please check connection',
      info_041: 'Please enter product ID',
      info_042: 'Please sign in first',
      info_043: 'Request timed out; please retry or narrow the batch (your login is still valid)',
      // ----- Warning -----
      warn_040: 'Compare list is full (6/6), please remove first',
      // V24-F103-1: 空表单提示 (与 zh-CN 同步, 融合搜索框输入时不得误用 warn_040)
      warn_empty_form: 'Please enter at least one value in the combined search box or the 8 fields'
    },
    // V24-F103 i18n residue fix: aria-label a11y text (AppHeader + DictManagerLayout)
    aria: {
      openNav: 'Open navigation menu',
      mainNav: 'Main navigation',
      mobileNav: 'Mobile navigation menu',
      expandMore: 'Expand more functions menu',
      themeToggle: 'Toggle theme',
      switchLang: 'Switch language, current {lang}',
      userMenu: 'User menu: {username}, role {role}',
      searchBox: 'Global search box, shows suggestions while typing, press Enter to open aggregate search',
      searchPlaceholder: 'Search product / OEM / model',
      enterAdminLogin: 'Login',
      scrollableTable: 'Scrollable table region, use arrow keys to browse',
      pageSize: 'Items per page',
      toggleSwitch: 'Toggle switch',
      switchToLight: 'Switch to light',
      switchToDark: 'Switch to dark'
    },
    dictviewcommon: {
      total_drag: 'Total {total} (Active {active}, Soft-deleted {soft}) · Drag to Sort',
    },
    // V24-F43 (spec Task 0.5.6/F3-4): backend errorCode → English friendly message mapping
    //   WHY: http.ts interceptor fallback chain i18n.global.t('common.error.' + errorCode) looks up this table
    //   Unmatched errorCode falls back to ERROR_CODE_MAP[status] → data.title → Request failed (status)
    error: {
      // ===== Legacy ERR_ prefix error codes (10) =====
      ERR_VALIDATION_FAILED: 'Request validation failed',
      ERR_NOT_FOUND: 'Requested resource not found',
      ERR_CONFLICT: 'Resource already exists or conflict',
      ERR_FORBIDDEN: 'No permission to perform this operation',
      ERR_CANCELLED: 'Request cancelled',
      ERR_INTERNAL: 'Internal server error, please retry later',
      ERR_DB_CONFLICT: 'Data conflict (possibly modified by another user), please refresh and retry',
      ERR_DB_CONSTRAINT: 'Data constraint failed (a required field is empty or related data is missing)',
      ERR_DB_TIMEOUT: 'Database busy, please retry later',
      ERR_AUTH_FAILED: 'Invalid username or password',
      // ===== V2 error codes (15, no ERR_ prefix) =====
      MR1_REQUIRED: 'MR.1 number is required',
      MR1_FORMAT_INVALID: 'MR.1 number format is invalid',
      MR1_ALREADY_EXISTS: 'MR.1 number already exists',
      OEM3_ALREADY_EXISTS: 'OEM 3 number already exists',
      MACHINE_TYPE_INVALID: 'Machine type is invalid',
      XREF_CONFLICT: 'Cross-reference conflict (possibly modified by another user), please refresh and retry',
      SEARCH_PAGE_TOO_DEEP: 'Search page too deep, please search again',
      CURSOR_INVALID: 'Pagination cursor invalid, reset to page 1',
      CURSOR_EXPIRED: 'Pagination cursor expired, reset to page 1',
      IMAGE_ROLE_SLOT_MISMATCH: 'Image role and slot mismatch',
      IMAGE_DETAIL_SLOT_INVALID: 'Image detail slot invalid (must be 1-6)',
      IMAGE_PRIMARY_DUPLICATE: 'Primary image already exists (only 1 primary image per product)',
      IMAGE_DETAIL_SLOT_DUPLICATE: 'Image detail slot duplicate',
      MR1_NOT_FOUND: 'MR.1 number not found',
      OEM3_NOT_FOUND: 'OEM 3 number not found',
      INVALID_FILE_TYPE: 'Invalid file type',
      FILE_TOO_LARGE: 'File too large',
      EMPTY_FILE: 'Empty file',
      MR1_EMPTY: 'mr_1 is empty',
      SEO_URL_SLUG_EMPTY: 'SEO URL slug cannot be empty',
    },
    // ADR #73: Language-aware HTTP error fallbacks (http.ts interceptor + status mapping)
    //   WHY: ERROR_CODE_MAP and the interceptor's internal messages used to be hardcoded Chinese,
    //   so en-US users saw Chinese text on 4xx/5xx/network failures.
    //   The page-level CJK audit cannot see toasts, so this leaked unnoticed.
    //   status_*: HTTP status fallbacks (1:1 with ERROR_CODE_MAP's 4xx set, pinned by a guard test)
    //   The rest are interceptor-internal messages; {placeholders} are filled by vue-i18n named interpolation
    httpError: {
      status_400: 'Invalid request parameters',
      status_401: 'Not signed in, or the session has expired',
      status_403: 'You do not have permission to perform this action',
      status_404: 'The requested resource does not exist',
      status_409: 'The resource already exists (conflict)',
      status_422: 'Request validation failed',
      status_429: 'Too many requests, please try again later',
      server_busy: 'The server is busy, please try again later (code: {status})',
      network_failed: 'Network connection failed, please check your network',
      network_unknown: 'Network error: {message}',
      rate_limited: 'Rate limit exceeded, please retry in {seconds}s',
      request_failed: 'Request failed ({status})',
      request_failed_generic: 'Request failed',
    },
  },

    compare: {
      floating: {
        toggle: 'Open/close product compare',
        label: 'Compare {n}/{max}',
        clear: 'Clear compare',
        drawer_title: 'Product Compare ({n})',
        empty: 'Compare list is empty — click "Add to compare" on search results',
      },
      toast: {
        load_failed: 'Failed to load comparison',
        catalog_load_failed: 'Failed to load OEM catalog comparison',
        already_added: 'Already in the comparison list',
        max_reached: 'You can compare up to {max} products. Clear the comparison bar and try again',
        added: 'Added to comparison ({n}/{max})',
        missing_oem_no1: 'Missing a valid OEM NO 1, cannot add to catalog comparison',
        catalog_already_added: 'This catalog product is already in the comparison list',
        catalog_max_reached: 'You can compare up to {max} OEM catalog products. Clear the catalog comparison and try again',
        catalog_added: 'Added to catalog comparison ({n}/{max})',
        cleared: 'Comparison cleared',
        pick_first: 'Click "Add to compare" on a search result first',
        pick_catalog_first: 'Add a product from the OEM catalog detail page first',
      },
      panel: {
        diffOnly: 'Diff only',
        diffOnly_hint: 'Hide fields where all products have the same value',
        productCount: '{n} products (fits in one screen for ≤6)',
      },
    },
  nav: {
    oemCatalog: 'OEM Catalog',
    oemQuality: 'Data Quality',
    productSearch: 'Product Search',
    oemLookup: 'OEM Lookup',
    productManage: 'Products',
    dictManage: 'Dictionaries',
    userManage: 'Users',
    etlTrigger: 'ETL Trigger',
    compare: 'Compare',
    perf: 'Performance',
    importData: 'Import Data',
    opsCenter: 'Ops Center',
    // 🔧 fix(审查): 运维中心 el-tabs label i18n
    opsview: {
      tab: { perf: 'Performance', errors: 'Errors', api: 'API Docs', storage: 'Storage Config', orphans: 'Orphan Machines', backup: 'Backup' }
    },
    storage: {
      provider: 'Storage Provider',
      provider_tip: 'Save then restart container to apply; the image proxy endpoint works with all providers',
      endpoint: 'Endpoint',
      access_key: 'Access Key',
      secret_key: 'Secret Key',
      access_key_id: 'AccessKey ID',
      access_key_secret: 'AccessKey Secret',
      bucket: 'Bucket Name',
      public_endpoint: 'Public Endpoint (browser URL)',
      cdn_endpoint: 'CDN Domain (optional)',
      test: 'Test Connection',
      save: 'Save Config',
      test_ok: 'Connection test passed',
      test_failed: 'Connection test failed',
      saved: 'Saved, restart container to apply',
      save_failed: 'Save failed, retry later',
      load_failed: 'Failed to load config',
      restart_tip: 'Saved config applies after container restart (storage client is singleton). The test button verifies credentials/connectivity (upload/read/delete probe).',
    },
    help: 'Help',
    enterAdmin: 'Login',
    enterAdminArea: 'Admin Panel',
    exitAdmin: 'Exit Admin',
    // V24-F103 i18n residue fix: AppHeader nav buttons + dict dropdown + drawer
    more: 'More',
    about: 'About us',
    news: 'News',
    contact: 'Contact us',
    product: 'Product',
    advSearch: 'Advanced Search',
    xrefReorder: 'OEM Whitelist',
    advCompare: 'Advanced Compare',
    errors: 'Errors',
    api: 'API',
    siteContent: 'Site Content',
    dictGroup: 'Dictionary',
    dictItems: {
      oemBrand: 'OEM Brand',
      productName1: 'Product Name 1',
      productName2: 'Product Name 2',
      type: 'Type',
      oem3: 'OEM 3',
      media: 'Media',
      machine: 'Machine',
      engine: 'Engine'
    }
  },
  // V24-F103 i18n residue fix: DictManagerLayout headers/status/buttons/aria-label
  pub: {
    // 产品字段标签单源真相: 对比面板 / 产品详情 / 聚合搜索 / 后台表单共用
    fields: {
      basic: 'Basic',
      bypassHr: 'Bypass HR',
      bypassLr: 'Bypass LR',
      bypassPressure: 'Bypass pressure',
      cartonHeightMm: 'Carton height (mm)',
      cartonLengthMm: 'Carton length (mm)',
      cartonWidthMm: 'Carton width (mm)',
      collapsePressureBar: 'Collapse pressure (bar)',
      crossRef: 'CrossRef / Machines',
      d7Thread: 'D7 thread',
      d8Thread: 'D8 thread',
      efficiency1: 'Efficiency 1',
      efficiency2: 'Efficiency 2',
      machineApps: 'Machine applications',
      media: 'Media',
      mediaModel: 'Media model',
      noBypassValves: 'Bypass valve count',
      noCheckValves: 'Check valve count',
      oem2: 'OEM 2',
      oemNo: 'OEM number',
      packaging: 'Packaging',
      performance: 'Performance',
      productName1: 'Product name 1',
      productName2: 'Product name 2',
      qtyPerCarton: 'Pcs / carton',
      sealingMaterial: 'Sealing material',
      sizeMm: 'Size (mm)',
      tempRange: 'Temperature range',
      type: 'Type',
      volumePerCartonM3: 'Carton volume (m³)',
      weightKgs: 'Weight (kg)',
      xref: 'OEM cross references'
    },
    action: 'Action',
    addBelow: 'Add products in the "Unmatched" section below',
    addCompare: 'Add to compare',
    aggTitle: 'Aggregate search',
    agriculture: 'Agriculture',
    all: 'All',
    allHit: 'All matched, nothing unmatched',
    alreadyCompare: 'Already in comparison',
    altOem: 'Alternate OEM',
    altOem2: 'Alternate OEM 2',
    andHint: 'Multiple conditions narrow results with AND; empty fields are ignored',
    autoHint: 'Type anything to search: OEM / brand / model / engine / product name ...',
    back: 'Back',
    backPrev: 'Back to previous page',
    basicInfo: 'Basic information',
    basicMode: 'Basic mode',
    batchNoMatched: 'No matched products in this batch query',
    batchPaste: 'Batch paste',
    batchPasteEmpty: 'Paste OEM numbers, then click Query',
    batchPasteExcel: 'Batch paste (Excel)',
    batchPasteHint: 'One per line / tab / comma / semicolon; auto-trim and dedupe',
    batchPasteTitle: 'Batch OEM query (Excel rows)',

    phOemNo2: 'OEM 2 number of this product',
    phOemNo3: 'e.g. 207-60... (cross reference)',
    phMachineModel: 'Machine model',
    phModelName: 'Model name',
    phEngineBrand: 'Engine brand',
    phEngineType: 'Engine type',
    batchPasteRequired: 'Paste OEM numbers first',
    batchTooMany: 'At most 500 OEM numbers; currently {count}',
    batchQueryFailed: 'Batch query failed',
    quickAddNeedLogin: 'Quick add requires admin login; redirecting to sign-in',
    aggDegraded: 'Aggregate search API is unavailable; fell back to basic search (OEM cross references hidden)',
    searchFailed: 'Search failed',
    seoTitleWithKeyword: 'Search: {keyword} - SakuraFilter',
    seoTitleDefault: 'Product search - SakuraFilter',
    seoDescWithTotal: '{total} results ({ms}ms). {filled}',
    seoDescDefault: 'Multi-field fuzzy search for filter products',
    oemPromptTitle: 'OEM lookup',
    oemPromptBody: 'Enter the complete OEM number',
    oemPromptEmpty: 'OEM cannot be empty',
    oemPromptPlaceholder: 'Enter the complete OEM number (e.g. P00050000 or 11427622448)',
    oemNotFound: 'OEM number not found: {kw}',
    switchedToZh: 'Switched to Chinese',
    switchedToEn: 'Switched to English',
    enterSearchKeyword: 'Enter a search keyword',
    inquiryContactRequired: 'Fill in the contact name and provide at least a phone or email',
    inquiryMailNotConfigured: 'Inquiry mailbox is not configured; get sales contacts from the contact page',
    inquiryMailContact: 'Contact: {contact}',
    inquiryMailPhone: 'Phone: {phone}',
    inquiryMailEmail: 'Email: {email}',
    inquiryMailOem: 'Product OEM: {oem}',
    inquiryMailMessage: 'Message: {message}',
    inquiryMailOpened: 'Mail client opened; please send the inquiry email',
    toleranceMore: '{cur} hits after switching, {diff} more than ±{prev}mm',
    toleranceLess: '{cur} hits after switching, {diff} fewer than ±{prev}mm',
    toleranceSame: '{cur} hits after switching, same as ±{prev}mm',
    emptyListTitle: 'The list is empty',
    emptyDataTitle: 'No data',
    emptyListDesc: 'Try adjusting the search criteria or keywords',
    loadFailedTitle: 'Failed to load',
    loadFailedDesc: 'Please retry later or contact the administrator',
    machineDataLoadFailed: 'Failed to load machine data',
    browseProducts: 'Browse products',
    viewCatalog: 'View catalog',
    findProducts: 'Find products',
    newPasswordPlaceholder: 'Enter new password',
    passwordSameAsOld: 'New password must differ from the old one',
    passwordMismatch: 'The two new passwords do not match',
    cursorExpired: 'Pagination cursor expired; reset to page 1',
    cursorInvalid: 'Pagination cursor invalid; reset to page 1',
    productImage: 'Product image',
    imageTab: 'Images',
    batchRetry: 'Re-run batch query',
    batchTitle: 'Batch query results',
    brand: 'Brand',
    bypassValve: 'Bypass valve',
    cancel: 'Cancel',
    catalogAria: 'Machine category catalog',
    catalogCategory: 'Machine category',
    catalogNoMatch: 'No matching machine type or brand',
    catalogSearch: 'Search machine type / brand',
    catalogTitle: 'Machine catalog',
    category: 'Category',
    checkValve: 'Check valve',
    clear: 'Clear',
    clearBatch: 'Clear batch results',
    clearCompare: 'Clear comparison',
    clickDetail: 'Click to view product details',
    commercial: 'Commercial',
    construction: 'Construction machinery',
    contact: 'Contact person',
    contactRequired: 'Provide at least a phone number or email',
    crossRef: 'Cross references (OEM 3 list, sorted by brand priority)',
    d7Thread: 'D7 thread',
    d8Thread: 'D8 thread',
    debounce: 'Auto-search with 500ms debounce',
    diagramNote: 'Illustration only; refer to the spec table for dimensions',
    dimensionDiagram: 'Product dimension illustration',
    email: 'Email',
    engineBrand: 'Engine brand',
    engineModel: 'Engine model',
    estimated: '(estimated, actual may be fewer)',
    fit: 'Fit',
    fullSpec: 'Full specification',
    fused: 'Fused search (all fields)',
    fusedHint: 'Fused search fuzzy-matches all fields (OEM / brand / machine / engine / product name)',
    gallery: 'Image gallery',
    goSearch: 'Go to search',
    hit: 'Hit',
    industrial: 'Industrial',
    inquireNow: 'Inquire now',
    inquiryDesc: 'Ask about quality requirements, target price, MOQ and lead time.',
    inquiryTitle: 'Product inquiry',
    items4: '4 items',
    keyInfo: 'Product key information',
    keywordPlaceholder: 'Enter keyword (product name / OEM / machine / brand)',
    limitHint: '— Adding more triggers the limit; clear first',
    loading: 'Loading...',
    machineApps: 'Compatible machines',
    machineType: 'Machine type',
    message: 'Message',
    minChars: 'Enter at least 2 characters, or browse the latest 20 products below',
    model: 'Model',
    moreTypes: 'More machine types',
    name: 'Name',
    namePlaceholder: 'Enter your name',
    newProduct: 'New product',
    noAltOem: 'No alternate OEM',
    noDataParen: '(no data)',
    noImage: 'No image',
    noMachineApps: 'No compatible machines',
    noMatch: 'No matching results',
    noMatchHover: 'No matching results — hover a row to quick-add',
    noMatchMark: '✗ No matching results',
    noNews: 'No news yet.',
    notFoundHint: 'Possible reasons: delisted / typo / replaced by a new number',
    notInDb: 'Not found in database',
    oem2FilterDisabled: 'OEM NO.2 is not available in current official data; this filter is disabled',
    oem2Unavailable: 'OEM NO.2: not available in current official data',
    oemBrand: 'OEM Brand',
    oemNo: 'OEM number',
    other: 'Others',
    packaging: 'Packaging',
    performance: 'Performance',
    phone: 'Phone',
    power: 'Power',
    preparing: 'Content is being prepared.',
    prodFrom: 'Production from',
    prodTo: 'Production to',
    product: 'Product',
    productId: 'Product ID',
    productNotFound: 'Product not found',
    productSearchTitle: 'Product search (7-field multi-box)',
    productsUnit: 'products',
    query: 'Query',
    querying: 'Querying...',
    quickAdd: '+ Quick add',
    remark: 'Remark',
    resultsUnit: 'results',
    retry: 'Retry',
    search: 'Search',
    searching: 'Searching...',
    searchingEllipsis: 'Searching…',
    sendInquiry: 'Send inquiry',
    singleSearch: 'Single search',
    sizeHint: 'Size (mm) — matched by tolerance when filled; ignored when empty',
    sizeMm: 'Size (mm)',
    startHint: 'Type in any field to start searching',
    status: 'Status',
    tolerance: 'Size tolerance',
    tryOther: 'Try different keywords or adjust filters',
    typeQuickFilter: 'Quick product type filter',
    update: 'Update',
    viewCompare: 'View comparison',
    catalogTotals: 'Total {types} machine types / {brands} brands',
    catalogCatTip: '{name}: {brands} brands / {models} models',
    catalogExpandCat: 'Expand {name}',
    catalogExpandTypeBrands: 'Expand brands of {name}',
    catalogBrandTip: '{name}: {models} models',
    catalogMoreTypesCount: 'More machine types (+{count})',
    catalogShowMoreCount: 'Show more (+{count})',
    advCollapse: 'Collapse advanced search & filters',
    advExpand: 'Expand advanced search & filters',
    batchSummary: 'Total {total} OEMs, {hit} matched / {miss} unmatched, {ms} ms',
    // 2026-12-25: Admin product management batch/逐行明细
    batchOrder: 'Order',
    batchInputOem: 'Pasted OEM',
    batchSameAbove: 'same as above',
    batchFuzzy: 'Fuzzy match',
    batchHitStatus: 'Matched',
    batchMissStatus: 'Unmatched',
    batchAddCompare: '+ Add to compare',
    batchAddedCompare: 'In compare',
    batchAdd: 'Add',
    batchExitFullscreen: 'Exit fullscreen',
    batchEnterFullscreen: 'Back to fullscreen',
    batchRemove: 'Remove',
    batchRemoveHint: 'Note: "Remove" does NOT delete the product. It only hides this row from the current result list to help you filter and compare products; product data in the database is untouched.',
    batchRowRemoved: 'Row removed from the result list (product not deleted)',
    batchRemovedSummary: '{count} row(s) removed; restore them in the original order:',
    batchRestoreAll: 'Restore all',
    batchRestoreRow: '+ Restore {oem}',
    batchRestoreMore: '{count} more row(s): use "Restore all"',
    allRemoved: 'All result rows removed; click "Restore all" or "Retry paste" to query again',
    batchSummaryComma: 'Total {total} OEMs, {hit} matched / {miss} unmatched, {ms} ms',
    resultTotal: '{total} results',
    matchedCount: 'Matched ({count})',
    relevance: 'Relevance {percent}%',
    collapse: 'Collapse',
    expandOem: 'Expand OEM ({count})',
    fitMachinesCount: 'Compatible machines ({count})',
    moreCount: '+ {count} more',
    unmatchedCount: 'Unmatched ({count})',
    loadMoreShown: 'Load more (showing {shown} / {total})',
    allShown: 'All {total} results shown',
    parsedUnique: 'Recognized {count} items (all queried in paste order)',
    parsedDuplicates: '({count} duplicates kept and highlighted in red)',
    batchDuplicateTag: 'Duplicate',
    batchDuplicateHint: 'Duplicate OEMs are kept in paste order and highlighted in red; none are silently removed.',
    batchTruncatedHint: '{count} OEM(s) have more than 30 pairs; the table shows the first 30 only. Click "View" to page through all of them.',
    batchRenderTruncated: '{rows} rows in total; only the first {shown} are rendered. Paste fewer OEMs at once, or use "View" to inspect all pairs of a single OEM.',
    batchDetailTitle: 'Product detail (OEM NO.1: {oem})',
    batchDetailXrefs: 'Cross references (brand ↔ number, one per row)',
    batchDetailXrefsTotal: 'Cross references ({total} total, brand ↔ number, one per row)',
    batchDetailSpecs: 'Specifications',
    batchDetailClose: 'Close (back to batch results)',
    batchProgressTitle: 'Querying batch OEMs',
    batchProgressLabel: '{done} / {total} batches completed ({count} OEMs total)',
    batchProgressHint: 'Querying 80 OEMs per batch; results are merged in paste order. Your login stays active.',
    batchCancel: 'Cancel query',
    batchQueryCancelled: 'Batch query cancelled',
    viewProductDetail: 'View details of {oem}',
    productMainImage: '{oem} product image',
    productNoImage: 'No image for {oem}',
    batchPastePlaceholder: 'Paste OEM numbers, one per line (tab / newline / comma / semicolon separated)\ne.g.:\nOEN-123\nAB/CD/456\nfilter 1142',
    altOemQuery: 'Query alternates ({count})',
    countItems: '{count} items',
    // 2026-12-14: match evidence — the result must show what the customer searched for
    matchedOn: 'Matched',
    crossRefTotal: '{count} cross references',
    yourQuery: 'Your query',
    queryHitBanner: 'Your query “{query}” matched this cross reference',
    queryHitBannerField: '“{query}” matched {label}: {value} on this product',
    youSearched: 'You searched',
    viewAllRefs: 'Cross refs: {count}',
    countImages: '{count} images',
    filledFields: '{filled} / 7 fields filled',
    selectedCompare: '{selected} / {max} selected',
    added: 'Added',
    elapsedMs: '{ms} ms',
    showingRange: 'Showing {from}-{to}',
    specHint: 'Fields: OEM Brand / OEM 3 / Machine Brand / Machine Model / Model Name / Engine Brand / Engine Type',
    assocHint: '{placeholder} (type ≥2 chars for suggestions)',
    recentCompare: 'View recent comparisons ({count})',
    catalogCompare: 'Catalog comparison {count}/{max}',
    clearCatalogCompare: 'Clear catalog comparison',
    catalogCompareCleared: 'Catalog comparison cleared',
    openCatalogCompare: 'Open OEM catalog comparison',
    clearCatalogCompareAria: 'Clear OEM catalog comparison',
    catalogCompareTitle: 'OEM catalog comparison {count}/{max}',
    dropFormats: 'Supports .xlsx / .xls / .jsonl / .json / .csv',
    dropActive: 'Drop file to upload',
    dataStale: 'Data may be stale',
    lastRefresh: 'Last successful refresh: {time}',
    example: 'Example:',
    onlyOneImage: 'Only 1 image',
    zoomPreview: 'Zoom preview {oem}',
    removeColumn: 'Remove this column',
    loadingProduct: 'Loading product details...',
    loadingList: 'Loading list...',
    loadingContent: 'Loading content...',
    loadingDetailAria: 'Loading details',
    loadingTableAria: 'Loading table',
    loadingListAria: 'Loading list',
    loadingContentAria: 'Loading content',
    changePasswordDesc: 'JWT auth · Takes effect on next login',
    oldPassword: 'Current password',
    newPassword: 'New password',
    confirmNewPassword: 'Confirm new password',
    confirmChange: 'Confirm change',
    currentPasswordPlaceholder: 'Enter current password',
    passwordMinPlaceholder: 'At least 8 characters',
    confirmPasswordPlaceholder: 'Re-enter new password',
    notFoundTitle: 'Page not found',
    notFoundDesc: 'The page may have been deleted, renamed, or never existed.',
    backToSearch: 'Back to search',
    retrying: 'Retrying…',
    changePassword: 'Change password',
    field: 'Field',
    langShortZh: 'ZH',
    langShortEn: 'EN',
    langNameZh: 'Chinese',
    langNameEn: 'English',
    totalPrefix: 'Total',
    imageNamingHint: 'R5 naming: oem2/{oem}.jpg',
  },
  dict: {
    colId: 'ID',
    colSort: 'Order',
    colXref: 'Refs',
    colUpdated: 'Updated',
    colStatus: 'Status',
    // 🔧 fix(审查): 字典页 title/subtitle i18n 化 (原硬编码中文)
    pageTitles: {
      oemBrands: { title: 'OEM Brands', subtitle: 'P1.3 Admin · autocomplete for product form section 2' },
      productName1s: { title: 'Product Name 1', subtitle: 'P2.2 Admin · autocomplete for product form section 1' },
      productName2s: { title: 'Product Name 2', subtitle: 'P2.2 Admin · autocomplete for product form section 1' },
      types: { title: 'Types', subtitle: 'P2.2 Admin · fixed categories: hydraulic / air / fuel / oil / cabin / separator / breather / process / accessory / others · drag to reorder' },
      oemNo3s: { title: 'OEM No.3', subtitle: 'P2.2 Admin · autocomplete for cross-reference section oem_no_3' },
      medias: { title: 'Media', subtitle: 'P2.2 Admin · 2 fields: Media name + model · product form section 4' },
      machines: { title: 'Machines', subtitle: 'P2.2 Admin · 3 fields: brand + model + name · product form section 7' },
      engines: { title: 'Engines', subtitle: 'P2.2 Admin · 2 fields: brand + type · product form section 7' },
      compare: 'Product Compare',
      errors: 'Error Logs',
      perf: 'Performance Monitor',
      siteContent: 'Site Content',
      // 🔧 fix(审查): 站点内容维护页表单标签 i18n
      site: {
        save: 'Save',
        basic_config: 'Site Basics',
        site_name: 'Site Name',
        about: 'About Us',
        contact: 'Contact Us',
        news: 'News',
        add_news: 'Add News',
        no_news: 'No news yet, click "Add News" to publish the first one',
        delete: 'Delete',
      },
      // 🔧 fix(审查): 产品管理页标题/按钮 i18n
      products: {
        page_title: 'Products',
        batch_compare: 'Batch Compare',
        new_product: 'New Product',
        core: 'Core',
        history: 'History',
      },
    },
    // 🔧 fix(i18n 契约): 原误放在 pageTitles 下, 组件引用的是 dict.*, 移到 dict 顶层
    // 🔧 fix(审查): empty-text 拼接后缀
    empty_start: ' to start',
    // 🔧 fix(审查): 字典列表列标题 i18n
    columnLabels: {
      brand: 'Brand',
      productName1: 'Product Name 1',
      productName2: 'Product Name 2',
      mediaName: 'Media Name',
      mediaModel: 'Model',
      model: 'Model',
    },
    bulk: {
      download_template: 'Download Template',
      export_csv: 'Export CSV',
      export_excel: 'Export Excel',
      import_csv: 'Import CSV',
      import_done: 'Import done',
      import_done_detail: 'Created {created}, updated {updated}, deleted {deleted}, skipped {skipped}',
      hint: 'Edit CSV with a plain text editor before importing to avoid Excel auto number conversion (e.g. 00123 → 123, long IDs to scientific notation)',
      export_failed: 'Export failed, retry later',
      import_failed: 'Import failed, check format (each line: value[,sortOrder[,deleted]])',
      import_partial_fail: 'Some rows failed',
    },
    colAction: 'Actions',
    includeDeleted: 'Include deleted',
    statusDeleted: 'Deleted',
    statusActive: 'Active',
    retrying: 'Retrying…',
    retry: 'Retry',
    createButton: 'Add'
  },
  auth: {
    title: 'SakuraFilter',
    subtitle: 'Admin System',
    username: 'Username',
    password: 'Password',
    usernamePlaceholder: 'Enter username',
    passwordPlaceholder: 'Enter password',
    login: 'Login',
    logoutConfirm: 'Sign out now?',
    loggingOut: 'Signing out...',
    logout: 'Logout',
    changePassword: 'Change Password',
    loginSuccess: 'Login successful',
    loginFailed: 'Login failed, please retry',
    authFailed: 'Invalid username or password',
    userDisabled: 'Account disabled, contact administrator',
    userLocked: 'Account locked, please try later',
    turnstileRequired: 'Please complete the verification first',
    turnstileUnavailable: 'Captcha failed to load: add the current domain (e.g. localhost) to your Cloudflare Turnstile settings, then refresh',
    pleaseLogin: 'Please login first',
    defaultAccount: 'Use the account assigned by your administrator'
  },
  search: {
    title: 'Product Search',
    placeholder: 'Search OEM / name / model...',
    startSearch: 'Type keyword to start search',
    startSearchDesc: 'Supports OEM number, product name, vehicle model, etc.',
    clickToSearch: 'Click search button or press Enter',
    currentKeyword: 'Current keyword: {q}',
    noResult: 'No products found for {q}, try other keywords',
    clearRetry: 'Clear and retry',
    tolerance: 'Dimension tolerance',
    toleranceDesc: 'Switching tolerance significantly affects search speed (10mm is 5-10x slower than 1mm). Default ±5mm is the balance for most scenarios.',
    tolerance1: '±1mm (precise)',
    tolerance5: '±5mm (recommended)',
    tolerance10: '±10mm (loose)',
    resultCount: '{total} results (tolerance ±{tol}mm)',
    showingFirst: '(showing first {n})',
    provider: 'Provider: {provider}',
    batchTitle: 'Batch Search',
    singleTitle: 'Single Search',
    // Entry to public search page (8-field typeahead + table + compare, for customers/public)
    advancedSearch: 'Advanced Search'
  },
  product: {
    published: 'Published',
    discontinued: 'Discontinued',
    basicInfo: 'Basic Info',
    dimensions: 'Dimensions',
    performance: 'Performance',
    packaging: 'Packaging',
    crossReference: 'Cross Reference',
    machineApp: 'Machine Application',
    gallery: 'Gallery',
    spec: 'Spec'
  },
  theme: {
    toggle: 'Theme toggle',
    light: 'Light',
    dark: 'Dark',
    switchToLight: 'Switch to light',
    switchToDark: 'Switch to dark'
  },
  error: {
    title: 'Page failed to load',
    desc: 'An unexpected error occurred. Try the following actions',
    copyError: 'Copy error',
    refreshPage: 'Refresh page',
    technicalDetails: 'Technical details',
    timestamp: 'Time',
    copied: 'Copied',
    footer: 'Time: {time} · Contact the administrator if this persists',
    clipboardReport: '[SakuraFilter Error]\nTime: {time}\nURL: {url}\nMessage: {message}\nStack:\n{stack}',
  },
  a11y: {
    skipToContent: 'Skip to main content',
  },
}
