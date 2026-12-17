-- idempotent 幂等可重跑: CREATE OR REPLACE FUNCTION + DROP/CREATE TRIGGER
-- 2026-12-17: engine_brand 上游清洗 (客户可见联想的脏品牌治理)
--
-- 背景: 客户源 Excel 机型区 "Engine brand" 列混入非品牌值
--   (ISO 日期 2024-01-01 / 排放标准 97/68 Ec / 发动机型号错位 4Jj1-Tc 等,
--    共 7 组 45 条), 经 staging → applications_clean → catalog.oem_machine_applications
--    → 公开联想 (engine-brand) 暴露给客户。
--
-- 清洗层位置: staging.applications_clean 是 raw → catalog 之间的清洗层,
--   在此加 BEFORE INSERT/UPDATE 触发器, 无论 refresh_oem_clean() 怎么填充都生效。
--   raw_payload 保留原始值 (审计溯源), 仅规范化列 engine_brand 置 NULL。
--
-- 规则经生产库全量验证: 446 个 distinct engine_brand 中精确命中 7 组 45 行, 正常品牌零误伤。
--   1) ISO 日期 ^\d{4}-\d{2}-\d{2}$
--   2) 排放标准 ^\d+/\d+\s*ec$
--   3) 已知型号错位黑名单 (精确值)
-- WHY 不用宽泛正则: 合法品牌含数字/斜杠 (如 "Cummins QSB6.7"), 宽泛规则会误伤。

CREATE OR REPLACE FUNCTION staging.sanitize_engine_brand_trigger()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
    IF NEW.engine_brand IS NOT NULL AND (
        NEW.engine_brand ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
        OR NEW.engine_brand ~* '^[0-9]+/[0-9]+ *ec$'
        OR lower(btrim(NEW.engine_brand)) IN ('0hv','2.7t','404j-e22t','49 awf','4jj1-tc')
    ) THEN
        NEW.engine_brand := NULL;
    END IF;
    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_applications_clean_engine_brand ON staging.applications_clean;
CREATE TRIGGER trg_applications_clean_engine_brand
    BEFORE INSERT OR UPDATE OF engine_brand ON staging.applications_clean
    FOR EACH ROW
    EXECUTE FUNCTION staging.sanitize_engine_brand_trigger();

COMMENT ON FUNCTION staging.sanitize_engine_brand_trigger() IS
    '2026-12-17: engine_brand 非品牌脏值清洗 (ISO日期/排放标准/型号错位), 防客户联想出现假品牌';
