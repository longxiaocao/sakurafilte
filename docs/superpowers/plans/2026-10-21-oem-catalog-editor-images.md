# OEM Catalog Editor and Images Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task with review checkpoints.

**Goal:** Restore a sectioned, image-capable editing experience for OEM catalog rows while keeping OEM NO 1 as the only anchor and leaving MR.1 empty.

**Architecture:** Catalog edits continue through `catalog.apply_oem_product_override`; no catalog row is sent to the legacy `products` editor. Catalog images get their own `catalog.oem_product_images` table and service endpoints keyed by normalized OEM NO 1, so the existing product image service and `product_images` table remain unchanged.

**Tech Stack:** .NET 8 minimal APIs, PostgreSQL SQL migrations, Vue 3 + Element Plus, TypeScript, Vitest, Playwright.

**Spec:** `.ai/decisions.md` and the OEM NO 1 catalog editing decision recorded in the current task context.

## Global Constraints

- OEM NO 1 is the immutable catalog anchor.
- MR.1 is currently undefined: display it as empty and never require or write it.
- Catalog writes must not call legacy `/api/admin/products/{id}` update endpoints.
- Existing legacy product editing and `product_images` behavior must remain unchanged.
- Comments, docs, and commit messages use Simplified Chinese.

---

### Task 1: Catalog image persistence and API

**Files:**
- Create: `backend/migrations/046_oem_catalog_images.sql`
- Create: `backend/src/SakuraFilter.Api/Services/OemCatalogImageService.cs`
- Modify: `backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs`
- Test: `backend/tests/SakuraFilter.Api.Tests/OemCatalogImageServiceTests.cs`

**Interfaces:**
- `GET /api/admin/oem-catalog/products/{oemNo1}/images`
- `POST /api/admin/oem-catalog/products/{oemNo1}/images?slot=1..6`
- `DELETE /api/admin/oem-catalog/products/{oemNo1}/images/{slot}`
- `OemCatalogImageService` resolves `catalog.oem_products.id` by `catalog.normalize_oem_no1`, stores object keys below `catalog-products/{normalized-oem}/`, and never queries `public.products`.

- [ ] Write tests proving normalized OEM NO 1 resolves the catalog row, unknown anchors return not-found, and image writes use `catalog.oem_product_images`.
- [ ] Run the focused backend test and observe failure because the table/service/endpoints do not exist.
- [ ] Add the migration with a primary key `(oem_product_id, slot)`, unique object key, content metadata, audit timestamps, and FK cascade to `catalog.oem_products`.
- [ ] Implement the service using the existing `IObjectStorage` abstraction with image type/size validation and replacement semantics.
- [ ] Add authenticated minimal API endpoints with consistent ProblemDetails responses.
- [ ] Run focused tests, then backend build.

### Task 2: Catalog edit contract and sectioned UI

**Files:**
- Modify: `frontend/src/api/types.ts`
- Modify: `frontend/src/api/index.ts`
- Modify: `frontend/src/views/admin/AdminProductsView.vue`
- Test: `frontend/tests/unit/admin-products-route-contract.test.ts`
- Test: `frontend/tests/e2e/admin-products-flow.spec.ts`

**Interfaces:**
- Add `OemCatalogImage` and `oemCatalogApi.images/listImage/uploadImage/removeImage`.
- Keep `oemCatalogApi.updateOverride` as the only field-save API; expose section tabs for 基础信息、尺寸、性能、图片.

- [ ] Add a failing contract assertion for section tabs, OEM NO 1 read-only, MR.1 disabled, image API calls, and absence of legacy editor navigation for catalog rows.
- [ ] Run the focused Vitest test and observe failure.
- [ ] Replace the compact catalog drawer form with sectioned tabs using the existing catalog form state; keep only catalog-supported fields editable and use numeric controls for dimensions.
- [ ] Add image list/load, upload, preview, replace, delete, and loading/error states using OEM NO 1.
- [ ] Keep legacy non-catalog rows routed to `AdminProductFormView.vue` unchanged.
- [ ] Run unit tests and type-check.

### Task 3: Browser verification and deployment

**Files:**
- Modify: `frontend/tests/e2e/admin-products-flow.spec.ts`
- Modify: `.ai/context.md`
- Modify: `.ai/decisions.md` only if the final API decision needs an ADR entry.

- [ ] Add Playwright coverage for opening catalog edit, switching sections, uploading/replacing/removing a catalog image, and preserving MR.1 empty.
- [ ] Run targeted Playwright tests with API routes mocked, then the existing admin product flow suite.
- [ ] Run `npm run type-check`, `npm run build`, backend build, and focused backend tests.
- [ ] Review the diff, create a local backup commit, and deploy only after all targeted checks pass.

