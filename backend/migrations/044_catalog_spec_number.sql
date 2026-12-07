-- 为正式 OEM 目录产品管理提供尺寸文本解析。idempotent 可重跑: CREATE OR REPLACE FUNCTION，重复执行安全。
-- WHY: 043 已在生产登记，追加到旧迁移的函数定义不会自动部署；此处幂等补齐。

BEGIN;

CREATE OR REPLACE FUNCTION catalog.spec_number(p_payload JSONB, p_key TEXT)
RETURNS NUMERIC
LANGUAGE SQL
IMMUTABLE
PARALLEL SAFE
AS $$
    SELECT NULLIF((regexp_match(p_payload->>p_key, '[-+]?[0-9]+(?:\.[0-9]+)?'))[1], '')::numeric
$$;

COMMENT ON FUNCTION catalog.spec_number(JSONB, TEXT) IS
    '从尺寸规格文本（例如 42.0 mm）提取数值，供产品管理尺寸范围筛选使用。';

COMMIT;
