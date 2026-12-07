-- 052 机型分类派生 (机型目录五分类) — idempotent 可重跑: 幂等迁移，重复执行安全。
--
-- 背景 (2026-12-07 用户走查):
--   042/047 的刷新函数把 machine_category 硬编码为 others,
--   导致 catalog.oem_machine_dictionary 全部 104,331 行落在 others:
--   前台左侧"机型目录"的 Agriculture/Commercial/Construction/Industrial 永远为空,
--   点进去 0 结果 (用户实测「机型全部都在 other 里」「点击很多目录没有任何数据」)。
--
-- 真实数据: 源 Excel 没有分类列, 但 machine_name (机型类型) 有 450 种真实取值
--   (Light vehicle 17371 / Tractor 9981 / Truck 8591 / Excavator 3164 ...)。
--   故按机型类型派生五大类, 与前台 machineCategory 过滤参数 (小写) 对齐。
--
-- 幂等: 函数用替换式定义, 回填只改与派生值不一致的行。

BEGIN;

-- 机型类型 -> 五分类派生函数 (纯函数, 也可在 ETL 侧复用)。
--   取值与前台 machineCategory 参数一致: agriculture|commercial|construction|industrial|others
CREATE OR REPLACE FUNCTION catalog.machine_category_of(p_name TEXT)
RETURNS TEXT
LANGUAGE sql
IMMUTABLE
AS $$
    SELECT CASE
        WHEN p_name IS NULL OR btrim(p_name) = '' THEN 'others'
        -- 农机 / 园林绿化: 拖拉机、收割机、割草机、喷雾机、播种、打捆、林业采伐
        WHEN lower(btrim(p_name)) ~ '(tractor|harvester|combine|forage|mower|mowing|lawn|turf|sprayer|seeder|sower|spread|tiller|cultivat|rotovat|\yhoe\y|transplant|bale|hay\y|\yrake\y|silage|stump|forest|forwarder|skidder|feller|chainsaw|brushcutter|hedge|\ytrim|pruner|flail|straw|potato|beet\y|corn\y|cotton|flax|grape|olive|endive|\ycane\y|irrigat|plough|subsoiler|aerator|wood chipper|sod\y)'
            THEN 'agriculture'
        -- 道路商用车辆 / 乘用车: 卡车、客车、轻型车、摩托、全地形车
        WHEN lower(btrim(p_name)) ~ '(truck|lorry|\ybus\y|coach|\yvan\y|light vehicle|commercial vehicle|motorbike|motorcycle|moped|scooter|\yatv\y|\yssv\y|jet ski|snowmobile|karting|trike|pickup|4x4|tourist train|trailer|ambulance)'
            THEN 'commercial'
        -- 工程机械: 挖机、装载机、推土机、起重机、压实、路面、钻机、混凝土
        WHEN lower(btrim(p_name)) ~ '(excavat|digger|loader|\ydozer|bulldozer|grader|scraper|paver|compactor|\yroller\y|rammer|vibrating plate|trench|backhoe|dumper|crane|\ylift\y|mewp|\yboom\y|telehandler|telescopic|concrete|cement|mixer|asphalt|bitumen|milling|crush|\yscreen|pile|piling|drill|demolition|breaker|hammer|\ysaw\y|cutter|cutting|\yroad\y|street|sweeper|snow|salt\y|pipelayer|stabiliz|slipform|curb|scarifier|straddle|grout|excavation)'
            THEN 'construction'
        -- 工业设备: 空压机、发电机组、泵阀、暖通、电梯、机床、焊接、包装、真空
        WHEN lower(btrim(p_name)) ~ '(compress|generat|vacuum|pump|hvac|heating|cooler|chiller|dryer|dehumidifier|air conditioner|refrigerat|elevator|escalator|conveyor|weld|press|cnc|machining|lathe|\ymill|planer|dust collector|filtrat|\yfume|boiler|turbine|packaging|printing|injection|extruder|winder|robot|toolholder|gear\ybox|spindle|silo|\ytank\y|\ymotor\y|blender|separator|purif|\yblower|\yfan\y|light tower|thermal|hydraulic|lubricat|dosing|agitator|heater|ventilat|edm|shredder|scrubber|machine tool|turning center|grinding|punch|nibbl|slitter|flatten|\yfolder|shear|\ybend|reach stacker|pallet|carrier|winch|feeder|sorter|sandblast|shot blast|shotblast|paint|\yslicer|splitter|auger|extractor)'
            THEN 'industrial'
        ELSE 'others'
    END;
$$;

-- ETL 批次刷新: 分类改由机型类型派生 (原硬编码 others)。
--   其余逻辑与 047 完全一致 (停用状态按 brand+model 继承)。
CREATE OR REPLACE FUNCTION catalog.refresh_oem_machine_dictionary(p_batch_id BIGINT)
RETURNS BIGINT
LANGUAGE plpgsql
AS $$
DECLARE
    v_count BIGINT;
BEGIN
    CREATE TEMP TABLE IF NOT EXISTS tmp_oem_machine_disabled (
        machine_brand TEXT NOT NULL,
        machine_model TEXT NOT NULL,
        disabled_at   TIMESTAMPTZ,
        disabled_by   TEXT,
        PRIMARY KEY (machine_brand, machine_model)
    ) ON COMMIT DROP;
    TRUNCATE tmp_oem_machine_disabled;

    INSERT INTO tmp_oem_machine_disabled (machine_brand, machine_model, disabled_at, disabled_by)
    SELECT DISTINCT ON (machine_brand, machine_model)
           machine_brand, machine_model, disabled_at, disabled_by
    FROM catalog.oem_machine_dictionary
    WHERE is_enabled = FALSE
    ORDER BY machine_brand, machine_model, disabled_at DESC NULLS LAST;

    DELETE FROM catalog.oem_machine_dictionary WHERE source_batch_id = p_batch_id;

    INSERT INTO catalog.oem_machine_dictionary (
        source_batch_id, machine_brand, machine_model, machine_name,
        machine_category, oem_product_count, application_row_count,
        first_seen_at, last_seen_at, is_enabled, disabled_at, disabled_by)
    SELECT
        p_batch_id,
        btrim(a.machine_brand),
        btrim(a.machine_model),
        NULLIF(btrim(max(a.model_name)), ''),
        catalog.machine_category_of(max(a.model_name)),
        count(DISTINCT a.oem_product_id),
        count(*),
        min(a.created_at),
        max(a.created_at),
        (t.machine_brand IS NULL),
        t.disabled_at,
        t.disabled_by
    FROM catalog.oem_machine_applications a
    LEFT JOIN tmp_oem_machine_disabled t
           ON t.machine_brand = btrim(a.machine_brand)
          AND t.machine_model = btrim(a.machine_model)
    WHERE a.source_batch_id = p_batch_id
      AND NULLIF(btrim(a.machine_brand), '') IS NOT NULL
      AND NULLIF(btrim(a.machine_model), '') IS NOT NULL
    GROUP BY btrim(a.machine_brand), btrim(a.machine_model), t.machine_brand, t.disabled_at, t.disabled_by;

    GET DIAGNOSTICS v_count = ROW_COUNT;
    RETURN v_count;
END;
$$;

-- 存量回填: 只改与派生值不一致的行 (104,331 行约 1 秒)。
UPDATE catalog.oem_machine_dictionary
   SET machine_category = catalog.machine_category_of(machine_name)
 WHERE machine_category IS DISTINCT FROM catalog.machine_category_of(machine_name);

-- 目录按分类+品牌取数 (前台左侧目录 + 分类过滤共用)。
CREATE INDEX IF NOT EXISTS idx_oem_machine_dictionary_category_brand
    ON catalog.oem_machine_dictionary (machine_category, machine_brand)
    INCLUDE (machine_model, machine_name, oem_product_count)
    WHERE is_enabled;

COMMIT;
