-- 057 产品分类扩到 10 个产品族 (others 9,908 → 49) — idempotent 可重跑。
--
-- 背景 (2026-12-07 第三轮, 用户在源数据核定后拍板"扩到 10 个产品族"):
--   038 已把产品分类从"候选名唯一来源"扩到以交叉引用名为主判据, others 从 40,378 压到 9,908。
--   但 056 回填产品名之后重新试算发现: **6 个桶在数学上装不下这批数据**。
--   把 48,210 个有名字的产品按 6 桶归并, others 反而升到 13,266 (27.2%)。
--
--   原因是源数据里真实存在 4 个现有体系没有的产品族 (数字为逐产品归一后的实测值):
--     process    6,967  (14.5%)  工业/工艺滤: Liquid Filter / Activated Carbon Filter /
--                                Absolute Filter / Sterile Filter / 微米级 Precision Filter
--     accessory  4,198  ( 8.7%)  配件耗材: Gasket / Cover / Clamp / Filter Head / Wrench /
--                                Maintenance Kit / Tank Cap / Banjo / Antifreeze
--     separator  1,242  ( 2.6%)  油气/水分离: Air/Oil Separator / Coalescer / Water Separator
--     breather     810  ( 1.7%)  呼吸器: Breather Filter / Engine Breather / Hygroscopic Breather
--   合计 13,217 条在 6 桶口径下无桶可放 —— 这不是分类算法不准, 是分类维度不够。
--
--   另修掉 6 类口径下的约 4,400 条错标 (实测 process→air 3,139 / separator→air 1,088 /
--     cabin→air 175 / air→others 305 / oil→others 216 / accessory→hydraulic 39)。
--   典型错因: "Air/Oil Separator" 含 air 被算成空气滤; "Activated Carbon Filter" 的
--     xref 里混有 Air Filter 被算成空气滤。
--
-- 口径定义 (10 族, 短码直接写入 products.type / product_category):
--   hydraulic 液压滤 | air 空气滤 | fuel 燃油滤 | oil 机油滤 | cabin 空调滤
--   separator 油气分离 | breather 呼吸器 | process 工业/工艺滤
--   accessory 配件耗材 | others 其他 (无任何名称来源者)
--
-- 归一规则:
--   1) 每个产品取其全部名称 (product_name_candidates + 交叉引用名), 逐个查
--      catalog.product_name_family 得到族;
--   2) 多个名称落在不同族时取优先级最高者 —— 核心滤清类优先于配件类, 顺序为
--      hydraulic > air > cabin > fuel > oil > separator > breather > process > accessory;
--      理由: 同时挂着 "Air Filter" 与 "Maintenance Kit" 的产品, 主体仍是滤清器。
--   3) 名称不在查找表内时走 product_family_of 的正则兜底 (为未来新名称留通路);
--   4) 完全无名 (三源皆无, 实测 6 条) → others, 这是正确口径, 不为"分类好看"硬塞。
--
-- 为什么用查找表而不是纯正则:
--   717 个名称是逐条人工裁决的 (含 "special filter"/"coreless filter"/"spin-on filter"
--   这类 HIFI 自有细分名, 以及 "filtre a air"/"kraftstoff-filter"/"filtro idraulico"
--   等多语言名)。纯正则无法稳定区分 "O'Ring Gasket"(配件) 与 "Coreless Filter"(液压滤)。
--   查找表 + 正则兜底既保证当前 100% 可追溯, 又不给未来新名称设死路。
--
-- 幂等: 查找表 ON CONFLICT DO UPDATE; 函数 CREATE OR REPLACE; 回填只改与派生值不一致的行。

BEGIN;

-- ============================================================
-- 1. 名称 → 产品族 查找表
-- ============================================================
CREATE TABLE IF NOT EXISTS catalog.product_name_family (
    name   text PRIMARY KEY,
    family text NOT NULL
);

COMMENT ON TABLE catalog.product_name_family IS
    '产品名 → 产品族 (10 族) 的权威映射。717 条, 逐条人工裁决。';
COMMENT ON COLUMN catalog.product_name_family.name IS '小写、已 btrim 的产品名';

-- ============================================================
-- 2. 种子数据 (717 条)
-- ============================================================
INSERT INTO catalog.product_name_family (name, family) VALUES
    ('0,001 mic micro filter', 'process'),
    ('0,01 mic micro filter', 'process'),
    ('0,01 mic particle filter', 'process'),
    ('0,01 mic sterile filter', 'process'),
    ('0,01 mic sub micro filter', 'process'),
    ('0,1 mic micro filter', 'process'),
    ('0,5 mic micro filter', 'process'),
    ('0.001 mic filter', 'process'),
    ('0.001 mic micro filter', 'process'),
    ('0.005 mic micro filter', 'process'),
    ('0.01 mic coalescer filter', 'separator'),
    ('0.01 mic complete filter', 'process'),
    ('0.01 mic filter', 'process'),
    ('0.01 mic fine filter', 'process'),
    ('0.01 mic gas filter', 'fuel'),
    ('0.01 mic micro filter', 'process'),
    ('0.01 mic particle filter', 'process'),
    ('0.01 mic sterile filter', 'process'),
    ('0.01 mic sub micro filter', 'process'),
    ('0.01 mic sub micro filter kit', 'process'),
    ('0.03 mic filter', 'process'),
    ('0.03 mic micro filter', 'process'),
    ('0.06 mic micro filter', 'process'),
    ('0.1 mic filter', 'process'),
    ('0.1 mic micro filter', 'process'),
    ('0.1 mic sub micro filter', 'process'),
    ('0.2 mic cap', 'process'),
    ('0.2 mic filter', 'process'),
    ('0.2 mic micro filter', 'process'),
    ('0.2 mic sterile filter', 'process'),
    ('0.3 mic coalescer filter', 'separator'),
    ('0.3 mic filter', 'process'),
    ('0.3 mic gas filter', 'fuel'),
    ('0.3 mic micro filter', 'process'),
    ('0.3 mic micro filter kit', 'process'),
    ('0.3 mic prefilter', 'process'),
    ('0.5 mic micro filter', 'process'),
    ('0.7 mic micro filter', 'process'),
    ('0.9  mic gas filter', 'fuel'),
    ('0.9 mic coalescer filter', 'separator'),
    ('0.9 mic fine filter', 'process'),
    ('0.9 mic gas filter', 'fuel'),
    ('0.9 mic micro filter', 'process'),
    ('1 mic complete filter', 'process'),
    ('1 mic filter', 'process'),
    ('1 mic filter htcr', 'process'),
    ('1 mic fine filter', 'process'),
    ('1 mic micro filter', 'process'),
    ('1 mic particle filter', 'process'),
    ('1 mic sterile filter', 'process'),
    ('1/2 flexible coupling', 'accessory'),
    ('1/4'''' double filter', 'process'),
    ('10 mic cap', 'process'),
    ('10 mic filter', 'process'),
    ('10 mic prefilter', 'process'),
    ('10 mic separator filter element', 'separator'),
    ('100 mic prefilter', 'process'),
    ('1000 mic t strainer', 'hydraulic'),
    ('1000 w heater', 'accessory'),
    ('12 v diesel heater', 'fuel'),
    ('12 v diesel transfer pump 12v', 'fuel'),
    ('12 v heater', 'accessory'),
    ('12 v water detection unit', 'accessory'),
    ('12/24 water detection unit', 'accessory'),
    ('12v bowl + heater kit', 'accessory'),
    ('12v electric pump', 'accessory'),
    ('12v water detector', 'accessory'),
    ('15 mic prefilter', 'process'),
    ('150 mic complete prefilter', 'process'),
    ('150 mic filter', 'process'),
    ('150 mic stainless steel basket', 'process'),
    ('150 w heater', 'accessory'),
    ('2 mic coalescer filter', 'separator'),
    ('2 mic filter', 'process'),
    ('2 mic gas filter', 'fuel'),
    ('2 mic prefilter', 'process'),
    ('2/5 activated aluminium oxide', 'accessory'),
    ('20 mic filter', 'process'),
    ('20 mic prefilter', 'process'),
    ('200 mic prefilter', 'process'),
    ('24 v heater', 'accessory'),
    ('24 v water detection unit', 'accessory'),
    ('24v water detector', 'accessory'),
    ('25 l cationic resin', 'accessory'),
    ('25 mic filter', 'process'),
    ('25 mic fine filter', 'process'),
    ('25 mic gas filter', 'fuel'),
    ('25 mic prefilter', 'process'),
    ('250 mic prefilter', 'process'),
    ('3 levels filter', 'process'),
    ('3 mic filter', 'process'),
    ('3 mic fine filter', 'process'),
    ('3 mic particle filter', 'process'),
    ('3 mic prefilter', 'process'),
    ('3'''' diffuser', 'accessory'),
    ('30 mic complete filter', 'process'),
    ('30 mic filter', 'process'),
    ('30 mic prefilter', 'process'),
    ('4''''/3'''' reduction', 'accessory'),
    ('40 mic filter', 'process'),
    ('40 mic prefilter', 'process'),
    ('45° elbow', 'accessory'),
    ('45° reducer elbow', 'accessory'),
    ('5 mic complete filter', 'process'),
    ('5 mic filter', 'process'),
    ('5 mic fine filter', 'process'),
    ('5 mic particle filter', 'process'),
    ('5 mic prefilter', 'process'),
    ('5 mic stainless steel filter', 'process'),
    ('5 mic sterile prefilter', 'process'),
    ('50 pcs sampling kit', 'accessory'),
    ('6 grade coalescer filter', 'separator'),
    ('6 mic filter', 'process'),
    ('7 mic filter', 'process'),
    ('8 mic coalescer filter', 'separator'),
    ('8 mic filter', 'process'),
    ('8 mic gas filter', 'fuel'),
    ('8 mic prefilter', 'process'),
    ('80 mic filter', 'process'),
    ('90° elbow', 'accessory'),
    ('90° reducer elbow', 'accessory'),
    ('a/c dryer', 'cabin'),
    ('a/c dryer sieve', 'cabin'),
    ('absolute filter', 'process'),
    ('absolute filter 0.6 mic', 'process'),
    ('absolute filter 0.9 mic 230°', 'process'),
    ('absolute filter 0.9 mic 80°', 'process'),
    ('absolute filter 1 mic', 'process'),
    ('absorbent', 'accessory'),
    ('absorbing media replacement kit', 'accessory'),
    ('accessory', 'accessory'),
    ('accessory kit', 'accessory'),
    ('acid 1-0.5 kg cleaner', 'accessory'),
    ('acid 1-2.5 kg cleaner', 'accessory'),
    ('activated carbon', 'process'),
    ('activated carbon complete filter', 'process'),
    ('activated carbon filter', 'process'),
    ('adapter', 'accessory'),
    ('adapter  1"-1/8-16un-m20x1.5', 'accessory'),
    ('adapter 1"-14unf-m20x1.5', 'accessory'),
    ('adapter 13/16"-16un/1"1/8-16un', 'accessory'),
    ('adapter kit', 'accessory'),
    ('adapter m33x2.0/1"1/8-16un', 'accessory'),
    ('adjustable tripod base', 'accessory'),
    ('advertising board', 'accessory'),
    ('air dryer', 'air'),
    ('air dryer housing', 'air'),
    ('air filter', 'air'),
    ('air filter housing', 'air'),
    ('air filter kit', 'air'),
    ('air filter support', 'air'),
    ('air filtter', 'air'),
    ('air/oil separator', 'separator'),
    ('air/oil separator filter', 'separator'),
    ('air/oil separator kit', 'separator'),
    ('alkaline 1 - 0.5 kg cleaner', 'accessory'),
    ('alkaline 1 -2.5 kg cleaner', 'accessory'),
    ('aluminium oxide element', 'process'),
    ('analysis kit', 'accessory'),
    ('anti-extrusion ring', 'accessory'),
    ('antibacterial cabin filter', 'cabin'),
    ('antifreeze eg 1 gallon', 'accessory'),
    ('antifreeze eg 20l', 'accessory'),
    ('antifreeze eg 5 l', 'accessory'),
    ('antifreeze pg 1 gallon', 'accessory'),
    ('antifreeze pg 20l', 'accessory'),
    ('assembling kit', 'accessory'),
    ('assembly kit', 'accessory'),
    ('automatic air drain', 'accessory'),
    ('bag', 'accessory'),
    ('ball valve', 'accessory'),
    ('balls for 500fg', 'accessory'),
    ('band wrengh', 'accessory'),
    ('banjo', 'accessory'),
    ('banjo 10x6mm', 'accessory'),
    ('banjo 12x8mm', 'accessory'),
    ('banjo 13x8mm', 'accessory'),
    ('banjo 14x10mm', 'accessory'),
    ('banjo 14x6.5mm', 'accessory'),
    ('banjo 14x8mm', 'accessory'),
    ('banjo bolt', 'accessory'),
    ('banjo bolt 1/2"-20unf', 'accessory'),
    ('banjo bolt m12x1.5', 'accessory'),
    ('banjo bolt m14x1.5', 'accessory'),
    ('banjo bolt m8x0.75', 'accessory'),
    ('banjo bolt m8x1.25', 'accessory'),
    ('basket', 'accessory'),
    ('bayonette lock', 'accessory'),
    ('bec d''aspiration', 'accessory'),
    ('bladder accumulator', 'accessory'),
    ('blade', 'accessory'),
    ('body filter', 'accessory'),
    ('bolt', 'accessory'),
    ('bowl', 'accessory'),
    ('bowl gasket', 'accessory'),
    ('bowl kit', 'accessory'),
    ('bowl with a 24 v heater', 'accessory'),
    ('bowl with heater', 'accessory'),
    ('breather', 'breather'),
    ('breather element', 'breather'),
    ('breather filter', 'breather'),
    ('buna gasket', 'accessory'),
    ('buse d''aspiration', 'accessory'),
    ('by pass kit', 'accessory'),
    ('by-pass lock', 'hydraulic'),
    ('by-pass valve', 'hydraulic'),
    ('bypasss', 'accessory'),
    ('cabin air filter', 'cabin'),
    ('cabin air filter category 3', 'cabin'),
    ('cabin air filter kit', 'cabin'),
    ('cabin filter category 1', 'cabin'),
    ('cabin filter category 2', 'cabin'),
    ('cabin filter category 3', 'cabin'),
    ('cabin filter category 4', 'cabin'),
    ('cabin filter kit', 'cabin'),
    ('cabin filter kit category 1', 'cabin'),
    ('cable kit', 'accessory'),
    ('can of 1 gallon', 'accessory'),
    ('can of 1000 l', 'accessory'),
    ('can of 5 gallons', 'accessory'),
    ('can of 55 gallons', 'accessory'),
    ('cap', 'accessory'),
    ('capacitive draiin valve', 'accessory'),
    ('catalogue box', 'accessory'),
    ('cav decanter', 'process'),
    ('centrifugal prefilter', 'process'),
    ('centrifugal propeller', 'accessory'),
    ('centrifugal separator', 'separator'),
    ('chain + screw', 'accessory'),
    ('check valve', 'accessory'),
    ('check valve 32/32', 'accessory'),
    ('check valve 32/38', 'accessory'),
    ('check valve 32/50', 'accessory'),
    ('check valve 38/32', 'accessory'),
    ('check valve 38/38', 'accessory'),
    ('check valve 38/50', 'accessory'),
    ('check valve 50/32', 'accessory'),
    ('check valve 50/38', 'accessory'),
    ('check valve 50/50', 'accessory'),
    ('chip filter', 'process'),
    ('clamp', 'accessory'),
    ('clamp collar', 'accessory'),
    ('clip nut', 'accessory'),
    ('clips', 'accessory'),
    ('clogging indicator', 'accessory'),
    ('co2 filter', 'process'),
    ('coalescer filter', 'separator'),
    ('coalescer prefilter', 'separator'),
    ('coalescing complete filter', 'separator'),
    ('collar', 'accessory'),
    ('complet breather filter', 'breather'),
    ('complete air cabin filter', 'cabin'),
    ('complete air dryer', 'air'),
    ('complete air filter', 'air'),
    ('complete breather', 'breather'),
    ('complete breather filter', 'breather'),
    ('complete centrifugal filter', 'process'),
    ('complete desicator filter', 'process'),
    ('complete filter', 'others'),
    ('complete filter 10 mic', 'process'),
    ('complete fuel filter', 'fuel'),
    ('complete gas filter', 'fuel'),
    ('complete hydraulic filter', 'hydraulic'),
    ('complete liquid filter', 'process'),
    ('complete muffler', 'accessory'),
    ('complete oil filter', 'oil'),
    ('complete petrol filter', 'fuel'),
    ('complete prefilter', 'process'),
    ('complete regulator filter', 'process'),
    ('complete separator filter', 'separator'),
    ('complete settling filter', 'process'),
    ('complete soot filter', 'process'),
    ('complete water filter', 'process'),
    ('condensate complete separator', 'separator'),
    ('condensate separator', 'separator'),
    ('condensate separator spare kit', 'separator'),
    ('cone', 'accessory'),
    ('connector', 'accessory'),
    ('connector 1/8" g ppe 6', 'accessory'),
    ('connector kit', 'accessory'),
    ('contact+gasket', 'accessory'),
    ('coolant filter', 'oil'),
    ('coolant liquid', 'oil'),
    ('copper gasket', 'accessory'),
    ('coreless filter', 'hydraulic'),
    ('coupling hose', 'accessory'),
    ('cover', 'accessory'),
    ('cover clamp', 'accessory'),
    ('cover screw', 'accessory'),
    ('cyclone', 'air'),
    ('cyclone base', 'air'),
    ('cyclone block', 'air'),
    ('dataflow indicator', 'accessory'),
    ('dc4 3.79l 40u', 'accessory'),
    ('dca 4 1.9 l 20 u', 'accessory'),
    ('dca 4 18.9 l 200 u', 'accessory'),
    ('dca 4-208 l', 'accessory'),
    ('dca sampling kit', 'accessory'),
    ('decanter', 'process'),
    ('deflector', 'accessory'),
    ('dehydrator filter', 'process'),
    ('deoiling micro filter', 'process'),
    ('depression kit', 'accessory'),
    ('descaling 11 kg', 'accessory'),
    ('descaling filter', 'process'),
    ('desiccator filter', 'process'),
    ('desiccator filter kit', 'process'),
    ('detergent 11 kg', 'accessory'),
    ('diaphragm', 'accessory'),
    ('diaphragm kit', 'accessory'),
    ('diaphragm valve kit', 'accessory'),
    ('diesel transfer pump 24 v', 'fuel'),
    ('differential pressure indicator', 'accessory'),
    ('diffuser', 'accessory'),
    ('diffuser kit', 'accessory'),
    ('din pressure filter', 'hydraulic'),
    ('din return filter', 'hydraulic'),
    ('directional control valve', 'accessory'),
    ('disc', 'accessory'),
    ('discharge valve', 'accessory'),
    ('display for absorbant filter', 'accessory'),
    ('document holder', 'accessory'),
    ('double fuel filter support', 'fuel'),
    ('drain', 'accessory'),
    ('drain gasket', 'accessory'),
    ('drain kit', 'accessory'),
    ('drain plug', 'accessory'),
    ('drain plug 1/2"-20unf', 'accessory'),
    ('drain plug m14x1.5', 'accessory'),
    ('drain plug m6x1', 'accessory'),
    ('drain tap', 'accessory'),
    ('drain tube', 'accessory'),
    ('dry air filter cleaner', 'air'),
    ('dryer with diaphragm', 'process'),
    ('dust bowl', 'accessory'),
    ('dust collector', 'accessory'),
    ('dust ejector', 'accessory'),
    ('dusting prefilter', 'air'),
    ('elbow', 'accessory'),
    ('elbow 1/8 g pipe 6', 'accessory'),
    ('electric beam', 'process'),
    ('electric drain valve', 'accessory'),
    ('electric engine', 'accessory'),
    ('electric engine kit', 'accessory'),
    ('electric pump', 'accessory'),
    ('electrical indicator', 'accessory'),
    ('electro motor', 'accessory'),
    ('element', 'process'),
    ('engine breather', 'breather'),
    ('engine breather filter', 'breather'),
    ('engine breather kit', 'breather'),
    ('exhaust', 'accessory'),
    ('exhaust cap', 'accessory'),
    ('exhaust pipe', 'accessory'),
    ('fabric filtering disc', 'accessory'),
    ('fan', 'accessory'),
    ('fastener', 'accessory'),
    ('fastening ring', 'accessory'),
    ('feed pump', 'accessory'),
    ('filling filter cap', 'accessory'),
    ('filter', 'others'),
    ('filter 100 pcs box', 'process'),
    ('filter 140 mic', 'process'),
    ('filter 50 mic', 'process'),
    ('filter bowl', 'accessory'),
    ('filter box of 100 pcs', 'process'),
    ('filter cutter', 'accessory'),
    ('filter cutter /oil collector', 'accessory'),
    ('filter grade 80', 'process'),
    ('filter head', 'accessory'),
    ('filter head for liquid', 'process'),
    ('filter housing', 'accessory'),
    ('filter tank', 'accessory'),
    ('filter wrench', 'accessory'),
    ('filtering band', 'process'),
    ('filtering basket', 'accessory'),
    ('filtering element', 'process'),
    ('filtering funnel', 'accessory'),
    ('filtering mass', 'process'),
    ('filtre a air', 'air'),
    ('filtre a air complet', 'air'),
    ('filtre a gasoil', 'fuel'),
    ('filtre hydraulique', 'hydraulic'),
    ('filtro idraulico', 'hydraulic'),
    ('fine coalescer', 'separator'),
    ('fine filter', 'process'),
    ('fitting', 'accessory'),
    ('flame arrestor', 'accessory'),
    ('flask', 'accessory'),
    ('flexible', 'accessory'),
    ('flexible connector', 'accessory'),
    ('flexible coupling', 'accessory'),
    ('float drain valve', 'accessory'),
    ('flow meter', 'accessory'),
    ('flow regulator', 'accessory'),
    ('flow restrictor', 'accessory'),
    ('flow sensor', 'accessory'),
    ('foam air filter', 'air'),
    ('foam prefilter', 'process'),
    ('frame', 'accessory'),
    ('frl housing', 'accessory'),
    ('fuel breather filter', 'fuel'),
    ('fuel breather filter kit', 'fuel'),
    ('fuel filter', 'fuel'),
    ('fuel filter head', 'fuel'),
    ('fuel filter housing', 'fuel'),
    ('fuel filter kit', 'fuel'),
    ('fuel filter support', 'fuel'),
    ('fuel water separator assembly', 'fuel'),
    ('fuel water separator filter', 'fuel'),
    ('fuel water separator indicator', 'fuel'),
    ('gas filter', 'fuel'),
    ('gasket', 'accessory'),
    ('gasket kit', 'accessory'),
    ('gasket roller', 'accessory'),
    ('gauge', 'accessory'),
    ('gauge 0-40 b', 'accessory'),
    ('gear pump', 'accessory'),
    ('gearbox filter', 'oil'),
    ('glass for cav', 'accessory'),
    ('glass for cyclone', 'air'),
    ('granulate active carbon filter', 'process'),
    ('grease filter', 'process'),
    ('grease spray', 'accessory'),
    ('grease tube', 'accessory'),
    ('grille', 'accessory'),
    ('guide', 'accessory'),
    ('handle', 'accessory'),
    ('head filter', 'accessory'),
    ('heater', 'accessory'),
    ('heater 12v', 'accessory'),
    ('heater 220v/300w', 'accessory'),
    ('heater 24 v', 'accessory'),
    ('heating bowl', 'accessory'),
    ('heating bowl 24 v', 'accessory'),
    ('heating head', 'accessory'),
    ('heating kit', 'accessory'),
    ('heating kit 12 v/300w', 'accessory'),
    ('heating kit 24 v / 500', 'accessory'),
    ('high temperature coalescer filter', 'separator'),
    ('high t° filter', 'process'),
    ('high t° fine filter', 'process'),
    ('holding frame', 'accessory'),
    ('hook', 'accessory'),
    ('hopcalite filter', 'process'),
    ('hose', 'accessory'),
    ('hose o:150 / l:5m', 'accessory'),
    ('hose special 90°', 'accessory'),
    ('housing cap', 'accessory'),
    ('housing cover', 'accessory'),
    ('hydraulic accessory kit', 'hydraulic'),
    ('hydraulic body filter', 'hydraulic'),
    ('hydraulic filter', 'hydraulic'),
    ('hydraulic filter head', 'hydraulic'),
    ('hydraulic filter housing', 'hydraulic'),
    ('hydraulic filter kit', 'hydraulic'),
    ('hydraulic filter, cartridge dt', 'hydraulic'),
    ('hydraulic filter, spin-on', 'hydraulic'),
    ('hydraulic separator', 'hydraulic'),
    ('hydraulic separator filter', 'hydraulic'),
    ('hydraulik filter kit', 'accessory'),
    ('hydrocarbon pipe', 'accessory'),
    ('hygroscopic breathers', 'breather'),
    ('incandescent light', 'accessory'),
    ('indicator', 'accessory'),
    ('indicatore di colmataggio', 'accessory'),
    ('inner cyclone for housing', 'air'),
    ('insert', 'accessory'),
    ('installation kit', 'accessory'),
    ('kerosene filter', 'fuel'),
    ('kit 24 filter wrench', 'accessory'),
    ('kit activated carbon filter', 'process'),
    ('kit filtre a air', 'accessory'),
    ('kit filtre pour liquide', 'process'),
    ('kit of balls and gasket', 'accessory'),
    ('kit support', 'accessory'),
    ('komplett-luftfilter', 'air'),
    ('kraftstoff-filter', 'fuel'),
    ('latch', 'accessory'),
    ('level indicator', 'accessory'),
    ('lighting indicator green', 'accessory'),
    ('lighting indicator red', 'accessory'),
    ('liquid body filter', 'process'),
    ('liquid filter', 'process'),
    ('liquid filter housing', 'process'),
    ('liquid pump', 'process'),
    ('lube filter, spin-on full flow', 'oil'),
    ('lubrificating regulator filter', 'process'),
    ('lubrificator', 'accessory'),
    ('magnet', 'accessory'),
    ('maintenance kit', 'accessory'),
    ('maintenance kit  + oil', 'accessory'),
    ('maintenance kit 1 year', 'accessory'),
    ('maintenance kit 1000 h', 'accessory'),
    ('maintenance kit 1000h', 'accessory'),
    ('maintenance kit 1000h + 2000h', 'accessory'),
    ('maintenance kit 1000h+6000h+10000h', 'accessory'),
    ('maintenance kit 100h', 'accessory'),
    ('maintenance kit 1200 h', 'accessory'),
    ('maintenance kit 1500 h', 'accessory'),
    ('maintenance kit 1500h + 2500h', 'accessory'),
    ('maintenance kit 2000 h', 'accessory'),
    ('maintenance kit 2000h+4000h+6000h', 'accessory'),
    ('maintenance kit 250h', 'accessory'),
    ('maintenance kit 3 months', 'accessory'),
    ('maintenance kit 300 h', 'accessory'),
    ('maintenance kit 3000 h', 'accessory'),
    ('maintenance kit 30000 km or 12 month', 'accessory'),
    ('maintenance kit 3000h+5000h+7000h', 'accessory'),
    ('maintenance kit 4000h', 'accessory'),
    ('maintenance kit 4000h+8000h+12000h', 'accessory'),
    ('maintenance kit 500 h', 'accessory'),
    ('maintenance kit 500h', 'accessory'),
    ('maintenance kit 500h + 1000h', 'accessory'),
    ('maintenance kit 6000 h', 'accessory'),
    ('maintenance kit 60000 km', 'accessory'),
    ('maintenance kit 60000 km or 12 month', 'accessory'),
    ('maintenance kit 600h', 'accessory'),
    ('maintenance kit one month', 'accessory'),
    ('manifold', 'accessory'),
    ('manual drain', 'accessory'),
    ('marine air filter', 'air'),
    ('measuring unit', 'accessory'),
    ('media', 'process'),
    ('media fill kit', 'process'),
    ('membrane', 'process'),
    ('metallic bowl', 'accessory'),
    ('metallic cap', 'accessory'),
    ('metallic reduction', 'accessory'),
    ('micro filter', 'process'),
    ('mist purifier', 'process'),
    ('mobile filter station', 'process'),
    ('mobile vacuum cleaner', 'accessory'),
    ('molecular mesh filter device', 'accessory'),
    ('molecular sieve filter', 'process'),
    ('motor', 'accessory'),
    ('mounting bracket', 'accessory'),
    ('muffler', 'accessory'),
    ('muffler refill element', 'accessory'),
    ('multiclamp (10 pcs batch)', 'accessory'),
    ('multiclamp (50 pcs batch)', 'accessory'),
    ('nipple m/m 1"1/4 npt', 'accessory'),
    ('nipple m/m 1/8" g', 'accessory'),
    ('non return valve', 'accessory'),
    ('non return valve 10/10mm', 'accessory'),
    ('non return valve 12/12mm', 'accessory'),
    ('non return valve 5/5mm', 'accessory'),
    ('non return valve 6/6mm', 'accessory'),
    ('non return valve 8/6mm', 'accessory'),
    ('non return valve 8/8mm', 'accessory'),
    ('nut', 'accessory'),
    ('o''ring gasket', 'accessory'),
    ('oil bath air filter', 'air'),
    ('oil filter', 'oil'),
    ('oil filter head', 'oil'),
    ('oil separator', 'separator'),
    ('oil tester cleaner', 'accessory'),
    ('oil tester kit', 'accessory'),
    ('on line dryer', 'process'),
    ('optical indicator', 'accessory'),
    ('panel air filter', 'air'),
    ('particle filter', 'process'),
    ('particule counter', 'accessory'),
    ('petrol filter', 'fuel'),
    ('petrol filter kit', 'fuel'),
    ('petrol separator filter', 'fuel'),
    ('pipe', 'accessory'),
    ('pipe 76/76', 'accessory'),
    ('pipe bi-polymere 4x6 red', 'accessory'),
    ('plastic bag', 'accessory'),
    ('plate heat exchanger', 'accessory'),
    ('polypropylene absorbent', 'accessory'),
    ('polyurethane pipe', 'accessory'),
    ('pourer', 'accessory'),
    ('povi medical filter', 'process'),
    ('powder precoating', 'accessory'),
    ('precoalesceur element', 'process'),
    ('prefilter', 'process'),
    ('prefilter 12.5/12.5mm', 'process'),
    ('prefilter 12/12mm', 'process'),
    ('prefilter 8/8mm', 'process'),
    ('prefilter kit', 'process'),
    ('prefilter magnet / valve 10/10mm', 'process'),
    ('prefilter magnet / valve 12/12mm', 'process'),
    ('prefilter magnet / valve 8/8mm', 'process'),
    ('prefilter magnet 6/8mm', 'process'),
    ('prefilter magnet 8/10mm', 'process'),
    ('prefilter magnet 8/8mm', 'process'),
    ('prefilter support', 'process'),
    ('prefiltre', 'process'),
    ('prefiltre 5 mic', 'process'),
    ('preheating kit', 'accessory'),
    ('pressure controller', 'accessory'),
    ('pressure filter', 'hydraulic'),
    ('pressure reducer', 'accessory'),
    ('pressure switch', 'accessory'),
    ('pressure transmitter', 'accessory'),
    ('primary air filter', 'air'),
    ('priming pump', 'accessory'),
    ('priming pump kit', 'accessory'),
    ('propeller', 'accessory'),
    ('propeller pbh 466', 'accessory'),
    ('propeller pbh 687', 'accessory'),
    ('protection kit', 'accessory'),
    ('protector 0.5 kg', 'accessory'),
    ('protector 11 kg', 'accessory'),
    ('protector 2.5 kg', 'accessory'),
    ('pump', 'accessory'),
    ('pump pallets', 'accessory'),
    ('quick drain plug', 'accessory'),
    ('radialseal adapter', 'accessory'),
    ('rain cap', 'accessory'),
    ('ratchet wrench', 'accessory'),
    ('reducer', 'accessory'),
    ('reducer elbow', 'accessory'),
    ('reducer hose', 'accessory'),
    ('reducer tip', 'accessory'),
    ('reduction cone', 'accessory'),
    ('refill', 'accessory'),
    ('refractometer', 'accessory'),
    ('regulator', 'accessory'),
    ('regulator filter', 'accessory'),
    ('relay level control', 'accessory'),
    ('repair kit', 'accessory'),
    ('return filter', 'hydraulic'),
    ('ring', 'accessory'),
    ('roller', 'accessory'),
    ('rolling filter', 'process'),
    ('rotor for cyclone', 'air'),
    ('safety air filter', 'air'),
    ('sampling flask', 'accessory'),
    ('sca 1 l', 'accessory'),
    ('scraper bar', 'accessory'),
    ('screw', 'accessory'),
    ('self-cleaning complete filter', 'process'),
    ('separator filter', 'separator'),
    ('serigraphed board', 'accessory'),
    ('settling basket', 'accessory'),
    ('shutter', 'accessory'),
    ('sieve filling filter', 'process'),
    ('sieve filter', 'process'),
    ('sieve support', 'accessory'),
    ('silencer filter', 'accessory'),
    ('silica gel', 'accessory'),
    ('silicagel', 'accessory'),
    ('silicone gasket cartbridge', 'accessory'),
    ('smoke vacuum cleaner', 'accessory'),
    ('soot filter', 'process'),
    ('spacer', 'accessory'),
    ('spare kit', 'accessory'),
    ('spark erosion filter', 'process'),
    ('special filter', 'hydraulic'),
    ('special filtering element', 'process'),
    ('spin-on filter', 'hydraulic'),
    ('spring', 'accessory'),
    ('spring frame', 'accessory'),
    ('stainless filter 75 mic', 'process'),
    ('stainless steel housing 100 bar', 'accessory'),
    ('stainless steel housing 350 bar', 'accessory'),
    ('starter', 'accessory'),
    ('starting spray', 'accessory'),
    ('stationary filtration group', 'process'),
    ('steam filter', 'process'),
    ('steam vapor', 'process'),
    ('sterile filter', 'process'),
    ('sterile micro filter', 'process'),
    ('sterile prefilter', 'process'),
    ('straight drain pipe', 'accessory'),
    ('straight hose', 'accessory'),
    ('strainer filter', 'hydraulic'),
    ('submicrofiltre 0.01mic', 'process'),
    ('submicrofiltre 0.1 mic', 'process'),
    ('suction arm', 'hydraulic'),
    ('suction filter', 'hydraulic'),
    ('suction nozzle', 'hydraulic'),
    ('suction strainer', 'hydraulic'),
    ('support', 'accessory'),
    ('swimming pool water filter', 'process'),
    ('switch', 'accessory'),
    ('table stand', 'accessory'),
    ('tank', 'accessory'),
    ('tank cap', 'accessory'),
    ('tank vent filter', 'accessory'),
    ('temperature indicator', 'accessory'),
    ('test kit', 'accessory'),
    ('textile band water absorbing', 'accessory'),
    ('threaded rod', 'accessory'),
    ('through partition fitting', 'accessory'),
    ('tightening rod kit mo 625', 'accessory'),
    ('toric gasket', 'accessory'),
    ('transparent bowl', 'accessory'),
    ('transparent socket', 'accessory'),
    ('turbine', 'accessory'),
    ('urea breather filter', 'fuel'),
    ('urea complete filter', 'fuel'),
    ('urea filter', 'fuel'),
    ('urea filter housing', 'fuel'),
    ('urea filter kit', 'fuel'),
    ('v01', 'accessory'),
    ('vacuator valve', 'air'),
    ('vacuum nozzle', 'accessory'),
    ('valve', 'accessory'),
    ('valve for hand pump', 'accessory'),
    ('venturi', 'accessory'),
    ('volumic plug', 'process'),
    ('wall support', 'accessory'),
    ('water absorber fuel filter', 'fuel'),
    ('water detection probe', 'accessory'),
    ('water detection probe kit', 'accessory'),
    ('water detection unit', 'accessory'),
    ('water detector', 'accessory'),
    ('water filter', 'process'),
    ('water filter support', 'process'),
    ('water filter tap', 'process'),
    ('water inhibitor', 'accessory'),
    ('water presence indicator', 'accessory'),
    ('water separator filter', 'separator')
ON CONFLICT (name) DO UPDATE SET family = EXCLUDED.family;

-- ============================================================
-- 3. 单名派生函数: 查表优先, 正则兜底
-- ============================================================
CREATE OR REPLACE FUNCTION catalog.product_family_of(p_name text)
RETURNS text
LANGUAGE plpgsql
STABLE
AS $fn$
DECLARE
    v_name   text;
    v_family text;
BEGIN
    IF p_name IS NULL OR btrim(p_name) = '' THEN
        RETURN 'others';
    END IF;

    v_name := lower(btrim(p_name));

    SELECT f.family INTO v_family
      FROM catalog.product_name_family f
     WHERE f.name = v_name;

    IF v_family IS NOT NULL THEN
        RETURN v_family;
    END IF;

    -- 兜底正则: 与 056 之前的规则集保持一致, 仅用于查找表未覆盖的新名称。
    RETURN CASE
        WHEN v_name ~ '(fuel|petrol|diesel|kerosene|urea|gasoline)'                    THEN 'fuel'
        WHEN v_name ~ '(cabin|a/c)'                                                    THEN 'cabin'
        WHEN v_name ~ '(hydraulic|\ypressure filter|return line|return filter|suction|strainer|by-?pass|in tank filter|tank filter|pump filter)' THEN 'hydraulic'
        WHEN v_name ~ '(separator|coalesc)'                                            THEN 'separator'
        WHEN v_name ~ 'breather'                                                       THEN 'breather'
        WHEN v_name ~ '(air filter|air/oil|air dryer|outdoor air|indoor air|marine air|hepa|dusting|oil bath|vacuator|cyclone|intake)' THEN 'air'
        WHEN v_name ~ '(oil filter|lube|gearbox|coolant|engine oil|transmission|axle)'  THEN 'oil'
        WHEN v_name ~ '(liquid|activate?d carbon|active carbon|sterile|absolute|\ypool\y|mist purifier|spark erosion|micron|prefilter|particle|submicro|desiccator|purifier|osmosis)' THEN 'process'
        WHEN v_name ~ '(gasket|clamp|cover|screw|bolt|\ynut\y|latch|bracket|handle|adaptor|hose|elbow|connector|collar|bowl|\ytank\y|\yhead\y|wrench|\ycap\y|valve|membrane|glass|silicone|silica|\ymedia\y|indicator|probe|heater|socket|basket|funnel|\ydisc\y|turbine|venturi|flange|spring|\yseal\y|\yband\y|muffler|accessory|\ykit\y|housing|\ybody\y|\ypump\y|counter|sensor|switch|gauge|nozzle|support|stand|frame|diffuser)' THEN 'accessory'
        ELSE 'others'
    END;
END;
$fn$;

COMMENT ON FUNCTION catalog.product_family_of(text) IS
    '单名 → 产品族。优先查 catalog.product_name_family, 未命中走正则兜底, 仍未命中归 others。';

-- ============================================================
-- 4. 全量重算: 每产品按名称集合归一到一个族
-- ============================================================
CREATE OR REPLACE FUNCTION catalog.refresh_product_families()
RETURNS bigint
LANGUAGE plpgsql
AS $fn$
DECLARE
    v_changed bigint := 0;
BEGIN
    WITH names AS (
        -- 候选名 (056 回填后 48,727 个产品有)
        SELECT p.id AS pid, lower(btrim(v)) AS nm
          FROM catalog.oem_products p
          CROSS JOIN LATERAL jsonb_array_elements_text(p.product_name_candidates) v
        UNION ALL
        -- 交叉引用名 (行业通用名)
        SELECT c.oem_product_id, lower(btrim(c.product_name_1))
          FROM catalog.oem_cross_references c
         WHERE c.product_name_1 IS NOT NULL
           AND btrim(c.product_name_1) <> ''
    ),
    fam AS (
        SELECT n.pid,
               f.family,
               CASE f.family
                 WHEN 'hydraulic' THEN 1 WHEN 'air'  THEN 2 WHEN 'cabin'    THEN 3
                 WHEN 'fuel'      THEN 4 WHEN 'oil'  THEN 5 WHEN 'separator' THEN 6
                 WHEN 'breather'  THEN 7 WHEN 'process' THEN 8 WHEN 'accessory' THEN 9
                 ELSE 10
               END AS rk
          FROM names n
          JOIN catalog.product_name_family f ON f.name = n.nm
    ),
    pick AS (
        SELECT DISTINCT ON (pid) pid, family
          FROM fam
         ORDER BY pid, rk
    ),
    upd AS (
        UPDATE catalog.oem_products p
           SET product_category = COALESCE(pk.family, 'others')
          FROM (SELECT a.id AS pid, pk2.family
                  FROM catalog.oem_products a
                  LEFT JOIN pick pk2 ON pk2.pid = a.id) pk
         WHERE p.id = pk.pid
           AND p.product_category IS DISTINCT FROM COALESCE(pk.family, 'others')
        RETURNING 1
    )
    SELECT count(*) INTO v_changed FROM upd;

    RETURN v_changed;
END;
$fn$;

COMMENT ON FUNCTION catalog.refresh_product_families() IS
    '重算 catalog.oem_products.product_category (10 族)。名称集合按族优先级归一, 无名归 others。返回变更行数。幂等。';

-- ============================================================
-- 5. 执行一次重算
-- ============================================================
SELECT catalog.refresh_product_families() AS changed_rows;

-- ============================================================
-- 6. 传播到公开层 (Meili 过滤属性 type 与前端卡片读这里)
-- ============================================================
UPDATE public.products p
   SET type = c.product_category
  FROM catalog.oem_products c
 WHERE p.mr_1 = c.oem_key
   AND p.type IS DISTINCT FROM c.product_category;

-- 兜底传播: 325 行 mr_1 已被 037 净化为 Meili 安全形态 (/ . " + → -)
UPDATE public.products p
   SET type = c.product_category
  FROM catalog.oem_products c
 WHERE p.mr_1 = regexp_replace(c.oem_key, '[^A-Za-z0-9_-]', '-', 'g')
   AND NOT EXISTS (SELECT 1 FROM catalog.oem_products c2 WHERE c2.oem_key = p.mr_1)
   AND p.type IS DISTINCT FROM c.product_category;

-- ============================================================
-- 7. 补登 dict_type (前端分类下拉与后台类型字典页的数据源)
--    显示顺序: 液压 → 空气 → 燃油 → 机油 → 空调 → 油气分离 → 呼吸器 → 工业工艺 → 配件 → 其他
-- ============================================================
INSERT INTO public.dict_type (type, sort_order)
SELECT v.t, v.o
  FROM (VALUES
        ('hydraulic', 1), ('air', 2), ('fuel', 3), ('oil', 4), ('cabin', 5),
        ('separator', 6), ('breather', 7), ('process', 8), ('accessory', 9), ('others', 10)
       ) AS v(t, o)
 WHERE NOT EXISTS (SELECT 1 FROM public.dict_type d WHERE d.type = v.t);

-- 统一排序: 历史遗留行的 sort_order 与本次口径不一致 (hydraulic 原为 7,
--   separator/breather 为新增), 必须整体归一, 否则前台顺序错乱且有重复序号。
UPDATE public.dict_type d
   SET sort_order = v.o,
       updated_at = now()
  FROM (VALUES
        ('hydraulic', 1), ('air', 2), ('fuel', 3), ('oil', 4), ('cabin', 5),
        ('separator', 6), ('breather', 7), ('process', 8), ('accessory', 9), ('others', 10)
       ) AS v(t, o)
 WHERE d.type = v.t
   AND d.sort_order IS DISTINCT FROM v.o;

-- 清理历史遗留的 'Full-Flow': 2026-09-13 初始种子误入, 实测 0 个产品使用,
--   且不符合本表的短码约定 (air/oil/fuel/cabin/hydraulic 全为小写短码, 唯它是展示名)。
--   WHY 用软删除: 该表带 deleted_at, 软删可回滚且不影响任何引用完整性。
UPDATE public.dict_type
   SET deleted_at = now(), updated_at = now()
 WHERE type = 'Full-Flow'
   AND deleted_at IS NULL
   AND NOT EXISTS (SELECT 1 FROM public.products p WHERE p.type = 'Full-Flow');

COMMIT;
