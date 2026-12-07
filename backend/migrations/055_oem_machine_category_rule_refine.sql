-- 055 机型分类派生规则补齐 (others 长尾收敛) — idempotent 可重跑: 幂等迁移，重复执行安全。
--
-- 背景 (2026-12-07 走查第二轮):
--   052 让 machine_category 按机型类型派生后, 剩 1,044 行 (1%) 落在 others。
--   逐条核对 116 个 others 类型, 其中一部分是**明确属于整机**却被漏掉的类型:
--     Mining dump tr (矿用自卸车) / Vibrating screed (混凝土整平机) / Line striping (划线机)
--     Compost turner (堆肥翻抛机) / Debarker (剥皮机) / Harvesting machine (采伐机)
--     Grapple (抓具) / Perforator (开孔机) / Weed puller / Picker / Cart / Ice resurfacer ...
--   另一部分是**零部件与服务设备** (Gearbox / Cabin / Carburetor / BOM / Spa / Pool /
--     Hot tub / Various / One seater), 本就不属于整机四大类, 保留 others 是正确口径,
--     不应为了"分类好看"硬塞进去。
--
-- 本迁移只替换派生函数并回填, 不动 ETL 刷新函数 (052 已改) 与任何表结构。
--
-- 幂等: 函数替换式定义; 回填只改与派生值不一致的行。

BEGIN;

CREATE OR REPLACE FUNCTION catalog.machine_category_of(p_name TEXT)
RETURNS TEXT
LANGUAGE sql
IMMUTABLE
AS $$
    SELECT CASE
        WHEN p_name IS NULL OR btrim(p_name) = '' THEN 'others'
        -- 农机 / 园林绿化: 拖拉机、收割机、割草机、喷雾机、播种、打捆、林业采伐
        WHEN lower(btrim(p_name)) ~ '(tractor|harvester|harvest|combine|forage|mower|mowing|lawn|turf|grass|sprayer|seeder|sower|spread|tiller|cultivat|rotovat|\yhoe\y|transplant|bale|hay\y|\yrake\y|silage|stump|forest|forwarder|skidder|feller|chainsaw|brushcutter|hedge|\ytrim|pruner|flail|straw|potato|beet\y|corn\y|cotton|flax|grape|olive|endive|\ycane\y|irrigat|plough|subsoiler|aerator|wood chipper|sod\y|compost turn|debark|\ypicker|soil loosener|soil treatment|round baller|spading|slurry tank|stake planter|post planting|weed pull|chicken machine)'
            THEN 'agriculture'
        -- 道路商用车辆 / 乘用车: 卡车、客车、轻型车、摩托、全地形车
        WHEN lower(btrim(p_name)) ~ '(truck|lorry|\ybus\y|coach|\yvan\y|light vehicle|commercial vehicle|motorbike|motorcycle|moped|scooter|\yatv\y|\yssv\y|jet ski|snowmobile|karting|trike|pickup|4x4|tourist train|trailer|ambulance|\ycart\y|mobile harbour|modular transporter|container cran|tramway|service vessel)'
            THEN 'commercial'
        -- 工程机械: 挖机、装载机、推土机、起重机、压实、路面、钻机、混凝土
        WHEN lower(btrim(p_name)) ~ '(excavat|digger|loader|\ydozer|bulldozer|grader|scraper|paver|compactor|\yroller\y|rammer|vibrating plate|trench|backhoe|dumper|mining dump|crane|\ylift\y|mewp|\yboom\y|telehandler|telescopic|concrete|cement|mixer|asphalt|bitumen|milling|crush|\yscreen|pile|piling|drill|demolition|breaker|hammer|\ysaw\y|cutter|cutting|\yroad\y|street|sweeper|snow|salt\y|pipelayer|stabiliz|slipform|curb|scarifier|straddle|grout|excavation|screed|line strip|wall chaser|perforat|tracked transporter|airless|needle vibrator|roadheader|geotechnical|grapple|cut off|seismic)'
            THEN 'construction'
        -- 工业设备: 空压机、发电机组、泵阀、暖通、电梯、机床、焊接、包装、真空
        WHEN lower(btrim(p_name)) ~ '(compress|generat|vacuum|pump|hvac|heating|cooler|chiller|dryer|dehumidifier|air conditioner|refrigerat|elevator|escalator|conveyor|weld|press|cnc|machining|lathe|\ymill|planer|dust collector|filtrat|\yfume|boiler|turbine|packaging|printing|injection|extruder|winder|robot|toolholder|gear\ybox|spindle|silo|\ytank\y|\ymotor\y|blender|separator|purif|\yblower|\yfan\y|light tower|thermal|hydraulic|lubricat|dosing|agitator|heater|ventilat|edm|shredder|scrubber|machine tool|turning center|grinding|punch|nibbl|slitter|flatten|\yfolder|shear|\ybend|reach stacker|pallet|carrier|winch|feeder|sorter|sandblast|shot blast|shotblast|paint|\yslicer|splitter|auger|extractor|bagging|recycl|atomizer|sander|sanding|air unit|ice cannon|ice resurfacer|recharge|fuel distributor|polisher|sieve shaker|sawing|chip wringer|water jet|laminar flow|enrobing|thermoform|washer|evacuator|suction table|spray gun|spraying|grating|converter|refiner)'
            THEN 'industrial'
        ELSE 'others'
    END;
$$;

-- 回填: 只改与派生值不一致的字典行
UPDATE catalog.oem_machine_dictionary
   SET machine_category = catalog.machine_category_of(machine_name)
 WHERE machine_category IS DISTINCT FROM catalog.machine_category_of(machine_name);

ANALYZE catalog.oem_machine_dictionary;

COMMIT;
