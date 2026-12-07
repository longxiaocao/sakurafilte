-- OEM 目录图片：以 catalog.oem_products 为唯一归属，不依赖旧 products/MR.1。idempotent 可重跑: CREATE TABLE IF NOT EXISTS。
BEGIN;

CREATE TABLE IF NOT EXISTS catalog.oem_product_images (
    oem_product_id BIGINT NOT NULL REFERENCES catalog.oem_products(id) ON DELETE CASCADE,
    slot SMALLINT NOT NULL CHECK (slot BETWEEN 1 AND 6),
    image_key TEXT NOT NULL,
    content_type TEXT NOT NULL,
    size_bytes BIGINT NOT NULL CHECK (size_bytes >= 0),
    uploaded_by TEXT,
    uploaded_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (oem_product_id, slot),
    UNIQUE (image_key)
);

CREATE INDEX IF NOT EXISTS idx_oem_product_images_updated
    ON catalog.oem_product_images (oem_product_id, slot);

COMMIT;
