-- OEM 数据质量只读视图。idempotent 可重跑: CREATE OR REPLACE VIEW，重复执行安全。
-- WHY: 不修改 raw/clean 历史数据，只把候选值按业务归一化结果分类，供后台审核使用。

BEGIN;

CREATE OR REPLACE VIEW staging.product_spec_conflict_summary AS
SELECT
    c.id,
    c.batch_id,
    c.oem_no_1_normalized,
    c.field_name,
    c.candidate_values,
    c.source_row_count,
    CASE
        WHEN (
            SELECT COUNT(DISTINCT NULLIF(lower(btrim(value)), ''))
            FROM jsonb_array_elements_text(c.candidate_values) AS values(value)
        ) <= 1 THEN 'format_only'
        ELSE 'value_conflict'
    END AS conflict_classification
FROM staging.product_spec_field_conflicts c;

CREATE INDEX IF NOT EXISTS idx_staging_validation_quality_queue
    ON staging.validation_issues (batch_id, issue_code, source_kind, source_row_no);

COMMENT ON VIEW staging.product_spec_conflict_summary IS
    '产品规格候选冲突分类：format_only 仅大小写/首尾空白差异，value_conflict 为真实多值冲突。';

COMMIT;
