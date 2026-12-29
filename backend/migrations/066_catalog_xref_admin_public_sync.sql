-- idempotent 可重跑: 使用 IF NOT EXISTS / CREATE OR REPLACE，回填只处理映射为空的行。
-- 066_catalog_xref_admin_public_sync.sql
-- 目的: 双存储第三步阶段 C-1 —— OEM 3 排序/白名单管理写路径收敛到 catalog 正式层：
--   1) catalog 侧新增交叉号管理字段表 `catalog.oem_cross_reference_admin`
--      （is_whitelisted / sort_order / is_published / is_discontinued / machine_type / oem_2），
--      以 catalog.oem_cross_references 为主键来源；
--   2) public.products 增加 `catalog_product_id`、public.cross_references 增加 `catalog_xref_id`
--      作为派生投影回指列，并在本迁移中回填已有产品映射；
--   3) 提供 catalog.admin_* SQL 函数：在单事务内先写 catalog（必要时把手动维护的
--      旧投影行收编为 catalog 交叉号），再通过 `catalog.sync_public_xref` 派生同步 public 投影；
--      xmin 乐观锁仍以 public 投影行（前端持有 rowVersion）为准，并发冲突返回 ok=false；
--   4) 既有 public 投影行无 catalog_xref_id 时在首次写入时按产品/品牌/OEM 3 匹配 catalog
--      已有交叉号，匹配不到则使用 `__manual_admin__` 批次补建，避免全表重映射阻塞上线。

BEGIN;

-- 1. 投影回指列
ALTER TABLE public.products
    ADD COLUMN IF NOT EXISTS catalog_product_id BIGINT;

ALTER TABLE public.cross_references
    ADD COLUMN IF NOT EXISTS catalog_xref_id BIGINT;

CREATE INDEX IF NOT EXISTS ix_products_catalog_product_id
    ON public.products (catalog_product_id);

CREATE INDEX IF NOT EXISTS ix_xrefs_catalog_xref_id
    ON public.cross_references (catalog_xref_id);

-- 已有产品映射：public.oem_no_normalized 与 catalog.oem_key 均为规范化 OEM NO 1 键；
-- 仅回填 NULL 行，重复执行幂等。未匹配行（如历史测试数据 ZZ）保持 NULL，写入时显式拒绝。
UPDATE public.products p
   SET catalog_product_id = cp.id
  FROM catalog.oem_products cp
 WHERE p.catalog_product_id IS NULL
   AND cp.oem_key = catalog.normalize_oem_no1(p.oem_no_normalized);

-- 2. 目录交叉号管理字段表（catalog 正式层）
CREATE TABLE IF NOT EXISTS catalog.oem_cross_reference_admin (
    catalog_xref_id   BIGINT PRIMARY KEY
        REFERENCES catalog.oem_cross_references(id) ON DELETE CASCADE,
    is_whitelisted    BOOLEAN NOT NULL DEFAULT false,
    sort_order        INTEGER NOT NULL DEFAULT 0,
    is_published      BOOLEAN NOT NULL DEFAULT true,
    is_discontinued   BOOLEAN NOT NULL DEFAULT false,
    machine_type      TEXT NOT NULL DEFAULT 'others',
    oem_2             TEXT,
    updated_by        TEXT,
    created_at        TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_at        TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT chk_catalog_xref_admin_machine_type
        CHECK (machine_type IN ('agriculture', 'commercial', 'construction', 'industrial', 'others'))
);

-- 手动批次兜底（正常由 064 初始化；空库按顺序执行时也保证存在）
INSERT INTO staging.import_batches (status, specs_file_name, finished_at)
SELECT 'completed', '__manual_admin__', now()
WHERE NOT EXISTS (
    SELECT 1 FROM staging.import_batches WHERE specs_file_name = '__manual_admin__'
);

-- 与 staging 键规范化保持一致：去首尾空白 + 折叠内部连续空白 + 大写（保留内部空格/符号）
CREATE OR REPLACE FUNCTION catalog.normalize_xref_key(p_value TEXT)
RETURNS TEXT
LANGUAGE sql
IMMUTABLE
PARALLEL SAFE
AS $$
    SELECT upper(regexp_replace(btrim(COALESCE(p_value, '')), '\s+', ' ', 'g'))
$$;

COMMENT ON FUNCTION catalog.normalize_xref_key(text) IS
    'OEM 交叉号键规范化：与 staging 导入一致（trim + 折叠空白 + 大写），不删除内部字符。';

-- 3. 由旧投影产品解析/补全目录产品映射
CREATE OR REPLACE FUNCTION catalog.resolve_catalog_product_id(p_legacy_product_id BIGINT)
RETURNS BIGINT
LANGUAGE plpgsql
AS $$
DECLARE
    v_cpid BIGINT;
    v_norm VARCHAR(100);
BEGIN
    SELECT p.catalog_product_id, p.oem_no_normalized
      INTO v_cpid, v_norm
      FROM public.products p
     WHERE p.id = p_legacy_product_id;
    IF NOT FOUND THEN
        RETURN NULL;
    END IF;
    IF v_cpid IS NOT NULL
       AND EXISTS (SELECT 1 FROM catalog.oem_products cp WHERE cp.id = v_cpid) THEN
        RETURN v_cpid;
    END IF;
    SELECT cp.id
      INTO v_cpid
      FROM catalog.oem_products cp
     WHERE cp.oem_key = catalog.normalize_oem_no1(v_norm)
     LIMIT 1;
    IF v_cpid IS NOT NULL THEN
        UPDATE public.products p
           SET catalog_product_id = v_cpid
         WHERE p.id = p_legacy_product_id
           AND p.catalog_product_id IS NULL;
    END IF;
    RETURN v_cpid;
END;
$$;

-- 4. 首次收编旧投影行时，用旧投影当前值初始化管理字段，避免覆盖既有白名单/排序状态
CREATE OR REPLACE FUNCTION catalog.seed_xref_admin_from_public(
    p_catalog_xref_id BIGINT,
    p_legacy_xref_id BIGINT)
RETURNS VOID
LANGUAGE plpgsql
AS $$
BEGIN
    IF p_legacy_xref_id IS NULL THEN
        RETURN;
    END IF;
    INSERT INTO catalog.oem_cross_reference_admin
        (catalog_xref_id, is_whitelisted, sort_order, is_published, is_discontinued,
         machine_type, oem_2, created_at, updated_at)
    SELECT p_catalog_xref_id, cr.is_whitelisted, cr.sort_order, cr.is_published, cr.is_discontinued,
           COALESCE(NULLIF(btrim(cr.machine_type), ''), 'others'), cr.oem_2, now(), now()
      FROM public.cross_references cr
     WHERE cr.id = p_legacy_xref_id
    ON CONFLICT (catalog_xref_id) DO NOTHING;
END;
$$;

-- 5. 确保一条旧投影交叉号在 catalog 中有对应正式记录（按产品 + 品牌 + OEM 3 匹配，匹配不到补建）
CREATE OR REPLACE FUNCTION catalog.ensure_catalog_xref_for_legacy(p_legacy_xref_id BIGINT)
RETURNS BIGINT
LANGUAGE plpgsql
AS $$
DECLARE
    v_cr public.cross_references%ROWTYPE;
    v_cpid BIGINT;
    v_cxid BIGINT;
    v_batch BIGINT;
    v_brand_key TEXT;
    v_no3_key TEXT;
    v_name_key TEXT;
    v_name TEXT;
BEGIN
    SELECT cr.* INTO v_cr
      FROM public.cross_references cr
     WHERE cr.id = p_legacy_xref_id
       FOR UPDATE;
    IF NOT FOUND THEN
        RETURN NULL;
    END IF;

    IF v_cr.catalog_xref_id IS NOT NULL
       AND EXISTS (SELECT 1 FROM catalog.oem_cross_references x WHERE x.id = v_cr.catalog_xref_id) THEN
        PERFORM catalog.seed_xref_admin_from_public(v_cr.catalog_xref_id, v_cr.id);
        RETURN v_cr.catalog_xref_id;
    END IF;

    v_cpid := catalog.resolve_catalog_product_id(v_cr.product_id);
    IF v_cpid IS NULL THEN
        RETURN NULL;
    END IF;

    v_brand_key := catalog.normalize_xref_key(v_cr.oem_brand);
    v_no3_key := catalog.normalize_xref_key(v_cr.oem_no_3);

    SELECT x.id
      INTO v_cxid
      FROM catalog.oem_cross_references x
     WHERE x.oem_product_id = v_cpid
       AND (x.oem_brand_key = v_brand_key OR catalog.normalize_xref_key(x.oem_brand) = v_brand_key)
       AND (x.oem_no_3_key = v_no3_key OR catalog.normalize_xref_key(x.oem_no_3) = v_no3_key)
     ORDER BY x.id
     LIMIT 1;

    IF v_cxid IS NULL THEN
        SELECT ib.id
          INTO v_batch
          FROM staging.import_batches ib
         WHERE ib.specs_file_name = '__manual_admin__'
         ORDER BY ib.id
         LIMIT 1;
        v_name := COALESCE(NULLIF(btrim(v_cr.product_name_1), ''),
                           (SELECT NULLIF(btrim(p.product_name_1), '')
                              FROM public.products p WHERE p.id = v_cr.product_id));
        v_name_key := catalog.normalize_xref_key(COALESCE(v_name, ''));
        INSERT INTO catalog.oem_cross_references
            (oem_product_id, source_batch_id, product_name_key, product_name_1,
             oem_brand_key, oem_brand, oem_no_3_key, oem_no_3,
             source_row_nos, merged_source_row_count, created_at)
        VALUES
            (v_cpid, v_batch, v_name_key, v_name,
             v_brand_key, NULLIF(btrim(v_cr.oem_brand), ''),
             v_no3_key, NULLIF(btrim(v_cr.oem_no_3), ''),
             ARRAY[0], 1, now())
        ON CONFLICT (oem_product_id, product_name_key, oem_brand_key, oem_no_3_key)
        DO UPDATE SET product_name_1 = COALESCE(EXCLUDED.product_name_1, catalog.oem_cross_references.product_name_1)
        RETURNING id INTO v_cxid;
    END IF;

    UPDATE public.cross_references cr
       SET catalog_xref_id = v_cxid
     WHERE cr.id = v_cr.id;
    PERFORM catalog.seed_xref_admin_from_public(v_cxid, v_cr.id);
    RETURN v_cxid;
END;
$$;

-- 6. 按旧产品 + 品牌 + OEM 3 确保目录交叉号（POST /items 白名单新增场景）
CREATE OR REPLACE FUNCTION catalog.ensure_catalog_xref(
    p_legacy_product_id BIGINT,
    p_brand TEXT,
    p_no3 TEXT,
    p_product_name_1 TEXT)
RETURNS BIGINT
LANGUAGE plpgsql
AS $$
DECLARE
    v_cpid BIGINT;
    v_cxid BIGINT;
    v_batch BIGINT;
    v_brand_key TEXT := catalog.normalize_xref_key(p_brand);
    v_no3_key TEXT := catalog.normalize_xref_key(p_no3);
    v_name_key TEXT;
    v_prod_name TEXT;
BEGIN
    v_cpid := catalog.resolve_catalog_product_id(p_legacy_product_id);
    IF v_cpid IS NULL THEN
        RAISE EXCEPTION '产品未进入目录层: productId=%', p_legacy_product_id USING ERRCODE = 'P0002';
    END IF;

    -- 兼容旧行为：新增交叉号时回填产品名（原实现从 products.ProductName1 复制），
    -- 否则导出投影后 public.cross_references.product_name_1 变 NULL，旧读端点会丢失名称。
    SELECT NULLIF(btrim(p.product_name_1), '')
      INTO v_prod_name
      FROM public.products p
     WHERE p.id = p_legacy_product_id;
    v_prod_name := COALESCE(NULLIF(btrim(p_product_name_1), ''), v_prod_name);
    v_name_key := catalog.normalize_xref_key(COALESCE(v_prod_name, ''));

    SELECT x.id
      INTO v_cxid
      FROM catalog.oem_cross_references x
     WHERE x.oem_product_id = v_cpid
       AND (x.oem_brand_key = v_brand_key OR catalog.normalize_xref_key(x.oem_brand) = v_brand_key)
       AND (x.oem_no_3_key = v_no3_key OR catalog.normalize_xref_key(x.oem_no_3) = v_no3_key)
     ORDER BY x.id
     LIMIT 1;

    IF v_cxid IS NULL THEN
        SELECT ib.id
          INTO v_batch
          FROM staging.import_batches ib
         WHERE ib.specs_file_name = '__manual_admin__'
         ORDER BY ib.id
         LIMIT 1;
        INSERT INTO catalog.oem_cross_references
            (oem_product_id, source_batch_id, product_name_key, product_name_1,
             oem_brand_key, oem_brand, oem_no_3_key, oem_no_3,
             source_row_nos, merged_source_row_count, created_at)
        VALUES
            (v_cpid, v_batch, v_name_key, v_prod_name,
             v_brand_key, NULLIF(btrim(p_brand), ''),
             v_no3_key, NULLIF(btrim(p_no3), ''),
             ARRAY[0], 1, now())
        ON CONFLICT (oem_product_id, product_name_key, oem_brand_key, oem_no_3_key)
        DO UPDATE SET
            oem_brand = COALESCE(EXCLUDED.oem_brand, catalog.oem_cross_references.oem_brand),
            oem_no_3 = COALESCE(EXCLUDED.oem_no_3, catalog.oem_cross_references.oem_no_3)
        RETURNING id INTO v_cxid;
    END IF;

    INSERT INTO catalog.oem_cross_reference_admin (catalog_xref_id)
    VALUES (v_cxid)
    ON CONFLICT (catalog_xref_id) DO NOTHING;
    RETURN v_cxid;
END;
$$;

-- 7. 从 catalog 派生同步单条 public 交叉号投影（同一事务内调用）
CREATE OR REPLACE FUNCTION catalog.sync_public_xref(p_catalog_xref_id BIGINT)
RETURNS TABLE (legacy_xref_id BIGINT, row_version TEXT, legacy_product_id BIGINT)
LANGUAGE plpgsql
AS $$
DECLARE
    v_x catalog.oem_cross_references%ROWTYPE;
    v_cp catalog.oem_products%ROWTYPE;
    v_a catalog.oem_cross_reference_admin%ROWTYPE;
    v_legacy_pid BIGINT;
    v_legacy_xid BIGINT;
    v_brand TEXT;
    v_no3 TEXT;
    v_pname TEXT;
    v_xmin TEXT;
BEGIN
    SELECT x.* INTO v_x FROM catalog.oem_cross_references x WHERE x.id = p_catalog_xref_id;
    IF NOT FOUND THEN
        RETURN;
    END IF;
    SELECT cp.* INTO v_cp FROM catalog.oem_products cp WHERE cp.id = v_x.oem_product_id;

    SELECT p.id
      INTO v_legacy_pid
      FROM public.products p
     WHERE p.catalog_product_id = v_cp.id
        OR (p.catalog_product_id IS NULL
            AND catalog.normalize_oem_no1(p.oem_no_normalized) = v_cp.oem_key)
     ORDER BY CASE WHEN p.catalog_product_id = v_cp.id THEN 0 ELSE 1 END, p.id
     LIMIT 1;
    IF v_legacy_pid IS NULL THEN
        RAISE EXCEPTION '目录产品缺少 public 投影: catalog_product_id=%', v_cp.id USING ERRCODE = 'P0002';
    END IF;
    UPDATE public.products p
       SET catalog_product_id = v_cp.id
     WHERE p.id = v_legacy_pid
       AND p.catalog_product_id IS NULL;

    INSERT INTO catalog.oem_cross_reference_admin (catalog_xref_id)
    VALUES (p_catalog_xref_id)
    ON CONFLICT (catalog_xref_id) DO NOTHING;
    SELECT a.* INTO v_a FROM catalog.oem_cross_reference_admin a WHERE a.catalog_xref_id = p_catalog_xref_id;

    v_brand := COALESCE(NULLIF(btrim(v_x.oem_brand), ''), v_x.oem_brand_key);
    v_no3 := COALESCE(NULLIF(btrim(v_x.oem_no_3), ''), v_x.oem_no_3_key);
    SELECT NULLIF(btrim(p.product_name_1), '')
      INTO v_pname
      FROM public.products p
     WHERE p.id = v_legacy_pid;

    SELECT cr.id
      INTO v_legacy_xid
      FROM public.cross_references cr
     WHERE cr.catalog_xref_id = p_catalog_xref_id
     LIMIT 1;
    IF v_legacy_xid IS NULL THEN
        SELECT cr.id
          INTO v_legacy_xid
          FROM public.cross_references cr
         WHERE cr.product_id = v_legacy_pid
           AND cr.oem_brand = v_brand
           AND cr.oem_no_3 = v_no3
           AND (cr.catalog_xref_id IS NULL OR cr.catalog_xref_id = p_catalog_xref_id)
         ORDER BY CASE WHEN cr.catalog_xref_id = p_catalog_xref_id THEN 0 ELSE 1 END, cr.id
         LIMIT 1;
    END IF;

    IF v_legacy_xid IS NOT NULL THEN
        UPDATE public.cross_references cr
           SET product_id = v_legacy_pid,
               product_name_1 = COALESCE(v_x.product_name_1, cr.product_name_1),
               oem_brand = v_brand,
               oem_no_3 = v_no3,
               oem_2 = v_a.oem_2,
               sort_order = v_a.sort_order,
               is_published = v_a.is_published,
               is_discontinued = v_a.is_discontinued,
               machine_type = v_a.machine_type,
               is_whitelisted = v_a.is_whitelisted,
               catalog_xref_id = p_catalog_xref_id
         WHERE cr.id = v_legacy_xid;
    ELSE
        INSERT INTO public.cross_references
            (product_id, product_name_1, oem_brand, oem_no_3, is_discontinued,
             created_at, is_published, machine_type, oem_2, sort_order, is_whitelisted, catalog_xref_id)
        VALUES
            (v_legacy_pid, COALESCE(v_x.product_name_1, v_pname), v_brand, v_no3, v_a.is_discontinued,
             (now() AT TIME ZONE 'UTC'), v_a.is_published, v_a.machine_type, v_a.oem_2,
             v_a.sort_order, v_a.is_whitelisted, p_catalog_xref_id)
        RETURNING id INTO v_legacy_xid;
    END IF;

    SELECT cr.xmin::text INTO v_xmin FROM public.cross_references cr WHERE cr.id = v_legacy_xid;
    RETURN QUERY SELECT v_legacy_xid, v_xmin, v_legacy_pid;
END;
$$;

-- 8. 新增/升级白名单条目（对应 POST /api/admin/xrefs/reorder/items）
CREATE OR REPLACE FUNCTION catalog.whitelist_admin_xref(
    p_legacy_product_id BIGINT,
    p_existing_legacy_id BIGINT,
    p_brand TEXT,
    p_no3 TEXT,
    p_oem2 TEXT,
    p_machine_type TEXT,
    p_is_published BOOLEAN)
RETURNS TABLE (legacy_xref_id BIGINT, row_version TEXT, catalog_xref_id BIGINT, sort_order INTEGER)
LANGUAGE plpgsql
AS $$
DECLARE
    v_existing public.cross_references%ROWTYPE;
    v_legacy_pid BIGINT;
    v_cxid BIGINT;
    v_brand TEXT := p_brand;
    v_no3 TEXT := p_no3;
    v_sort INT;
    v_mt TEXT := COALESCE(NULLIF(btrim(p_machine_type), ''), 'others');
    v_ret RECORD;
BEGIN
    IF p_existing_legacy_id IS NOT NULL AND p_existing_legacy_id > 0 THEN
        SELECT cr.* INTO v_existing
          FROM public.cross_references cr
         WHERE cr.id = p_existing_legacy_id
           FOR UPDATE;
        IF NOT FOUND THEN
            RAISE EXCEPTION 'OEM 3 不存在: id=%', p_existing_legacy_id USING ERRCODE = 'P0002';
        END IF;
        v_legacy_pid := v_existing.product_id;
        v_brand := COALESCE(v_existing.oem_brand, p_brand);
        v_no3 := COALESCE(v_existing.oem_no_3, p_no3);
        v_cxid := catalog.ensure_catalog_xref_for_legacy(v_existing.id);
    ELSE
        IF p_legacy_product_id IS NULL OR p_legacy_product_id <= 0 THEN
            RAISE EXCEPTION 'productId 必填' USING ERRCODE = '22023';
        END IF;
        v_legacy_pid := p_legacy_product_id;
        v_cxid := catalog.ensure_catalog_xref(v_legacy_pid, p_brand, p_no3, NULL);
    END IF;

    SELECT COALESCE(MAX(a.sort_order), 0) + 1
      INTO v_sort
      FROM catalog.oem_cross_reference_admin a
      JOIN catalog.oem_cross_references x ON x.id = a.catalog_xref_id
     WHERE a.is_whitelisted
       AND catalog.normalize_xref_key(COALESCE(NULLIF(btrim(x.oem_brand), ''), x.oem_brand_key))
           = catalog.normalize_xref_key(v_brand);

    UPDATE catalog.oem_cross_reference_admin a
       SET is_whitelisted = true,
           sort_order = v_sort,
           is_discontinued = false,
           is_published = COALESCE(p_is_published, true),
           machine_type = v_mt,
           oem_2 = COALESCE(p_oem2, a.oem_2),
           updated_at = now()
     WHERE a.catalog_xref_id = v_cxid;

    SELECT * INTO v_ret FROM catalog.sync_public_xref(v_cxid);
    RETURN QUERY SELECT v_ret.legacy_xref_id, v_ret.row_version, v_cxid, v_sort;
END;
$$;

-- 9. 编辑单条（对应 PUT /api/admin/xrefs/reorder/items/{id}）：catalog 改 OEM 3 + 发布/机型类型
CREATE OR REPLACE FUNCTION catalog.update_admin_xref(
    p_legacy_xref_id BIGINT,
    p_expected_xmin TEXT,
    p_new_no3 TEXT,
    p_is_published BOOLEAN,
    p_machine_type TEXT)
RETURNS TABLE (ok BOOLEAN, row_version TEXT, legacy_product_id BIGINT, sort_order INTEGER)
LANGUAGE plpgsql
AS $$
DECLARE
    v_xmin TEXT;
    v_cxid BIGINT;
    v_mt TEXT := COALESCE(NULLIF(btrim(p_machine_type), ''), 'others');
    v_ret RECORD;
BEGIN
    PERFORM 1 FROM public.cross_references cr WHERE cr.id = p_legacy_xref_id FOR UPDATE;
    IF NOT FOUND THEN
        RETURN QUERY SELECT false, NULL::text, NULL::bigint, NULL::integer;
        RETURN;
    END IF;
    SELECT cr.xmin::text INTO v_xmin FROM public.cross_references cr WHERE cr.id = p_legacy_xref_id;
    IF btrim(COALESCE(p_expected_xmin, '')) <> '' AND v_xmin <> btrim(p_expected_xmin) THEN
        RETURN QUERY SELECT false, v_xmin, NULL::bigint, NULL::integer;
        RETURN;
    END IF;

    v_cxid := catalog.ensure_catalog_xref_for_legacy(p_legacy_xref_id);
    IF v_cxid IS NULL THEN
        RAISE EXCEPTION '产品未进入目录层: legacy_xref_id=%', p_legacy_xref_id USING ERRCODE = 'P0002';
    END IF;

    UPDATE catalog.oem_cross_references x
       SET oem_no_3 = p_new_no3,
           oem_no_3_key = catalog.normalize_xref_key(p_new_no3)
     WHERE x.id = v_cxid;
    UPDATE catalog.oem_cross_reference_admin a
       SET is_published = p_is_published,
           machine_type = v_mt,
           updated_at = now()
     WHERE a.catalog_xref_id = v_cxid;

    SELECT * INTO v_ret FROM catalog.sync_public_xref(v_cxid);
    RETURN QUERY SELECT true, v_ret.row_version, v_ret.legacy_product_id,
                        (SELECT a.sort_order FROM catalog.oem_cross_reference_admin a WHERE a.catalog_xref_id = v_cxid);
END;
$$;

-- 10. 从白名单移除（对应 DELETE /api/admin/xrefs/reorder/items/{id}）
CREATE OR REPLACE FUNCTION catalog.remove_admin_xref(
    p_legacy_xref_id BIGINT,
    p_expected_xmin TEXT)
RETURNS TABLE (ok BOOLEAN, legacy_product_id BIGINT)
LANGUAGE plpgsql
AS $$
DECLARE
    v_xmin TEXT;
    v_cxid BIGINT;
    v_legacy_pid BIGINT;
    v_ret RECORD;
BEGIN
    PERFORM 1 FROM public.cross_references cr WHERE cr.id = p_legacy_xref_id FOR UPDATE;
    IF NOT FOUND THEN
        RETURN QUERY SELECT false, NULL::bigint;
        RETURN;
    END IF;
    SELECT cr.xmin::text, cr.product_id INTO v_xmin, v_legacy_pid
      FROM public.cross_references cr WHERE cr.id = p_legacy_xref_id;
    IF btrim(COALESCE(p_expected_xmin, '')) <> '' AND v_xmin <> btrim(p_expected_xmin) THEN
        RETURN QUERY SELECT false, NULL::bigint;
        RETURN;
    END IF;

    v_cxid := catalog.ensure_catalog_xref_for_legacy(p_legacy_xref_id);
    IF v_cxid IS NULL THEN
        RAISE EXCEPTION '产品未进入目录层: legacy_xref_id=%', p_legacy_xref_id USING ERRCODE = 'P0002';
    END IF;
    UPDATE catalog.oem_cross_reference_admin a
       SET sort_order = 0,
           is_whitelisted = false,
           updated_at = now()
     WHERE a.catalog_xref_id = v_cxid;

    SELECT * INTO v_ret FROM catalog.sync_public_xref(v_cxid);
    RETURN QUERY SELECT true, v_legacy_pid;
END;
$$;

-- 11. 批量排序（对应 POST /api/admin/xrefs/reorder）：单条 xmin 校验 + catalog 排序 + public 同步
CREATE OR REPLACE FUNCTION catalog.set_admin_xref_sort_order(
    p_legacy_xref_id BIGINT,
    p_sort_order INTEGER,
    p_expected_xmin TEXT)
RETURNS TABLE (ok BOOLEAN, row_version TEXT, legacy_product_id BIGINT)
LANGUAGE plpgsql
AS $$
DECLARE
    v_xmin TEXT;
    v_cxid BIGINT;
    v_ret RECORD;
BEGIN
    PERFORM 1 FROM public.cross_references cr WHERE cr.id = p_legacy_xref_id FOR UPDATE;
    IF NOT FOUND THEN
        RETURN QUERY SELECT false, NULL::text, NULL::bigint;
        RETURN;
    END IF;
    SELECT cr.xmin::text INTO v_xmin FROM public.cross_references cr WHERE cr.id = p_legacy_xref_id;
    IF btrim(COALESCE(p_expected_xmin, '')) <> '' AND v_xmin <> btrim(p_expected_xmin) THEN
        RETURN QUERY SELECT false, v_xmin, NULL::bigint;
        RETURN;
    END IF;

    v_cxid := catalog.ensure_catalog_xref_for_legacy(p_legacy_xref_id);
    IF v_cxid IS NULL THEN
        RAISE EXCEPTION '产品未进入目录层: legacy_xref_id=%', p_legacy_xref_id USING ERRCODE = 'P0002';
    END IF;
    UPDATE catalog.oem_cross_reference_admin a
       SET sort_order = p_sort_order,
           updated_at = now()
     WHERE a.catalog_xref_id = v_cxid;

    SELECT * INTO v_ret FROM catalog.sync_public_xref(v_cxid);
    RETURN QUERY SELECT true, v_ret.row_version, v_ret.legacy_product_id;
END;
$$;

COMMIT;
