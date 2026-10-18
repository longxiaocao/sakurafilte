# OEM Catalog Product Management Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make product management read the formal OEM Catalog keyed by OEM NO 1, while keeping MR.1 empty until the customer defines its coding rule.

**Architecture:** Add a catalog-backed product-management list contract that is read-only and separate from legacy `/api/admin/products` mutation endpoints. The page keeps the existing route but renders OEM NO 1, catalog counts, dimensions/specs, and an explicit empty MR.1 state; legacy create/edit/discontinue/image actions are hidden for catalog rows. Existing legacy APIs remain available for historical compatibility.

**Tech Stack:** .NET 8 minimal APIs, PostgreSQL catalog schema, Vue 3 + TypeScript, Element Plus, Playwright.

**Spec:** Approved chat design: OEM Catalog is the source of truth for current product management; OEM NO 1 is the anchor; MR.1 is empty; legacy mutation flow is preserved but not exposed for catalog rows.

## Global Constraints

- OEM NO 1 is the current formal identity anchor.
- MR.1 must remain empty until the customer defines its encoding.
- Do not delete or rewrite legacy products data.
- Do not expose mutation actions that require MR.1 for catalog rows.
- API contracts must be synchronized with TypeScript types and tests.
- Comments and commit messages use Simplified Chinese.

---

### Task 1: Extend the catalog list contract for product-management display

**Files:**
- Modify: `backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs`
- Modify: `frontend/src/api/types.ts`
- Modify: `frontend/src/api/index.ts`
- Test: `backend/tests/SakuraFilter.Api.Tests/` catalog endpoint contract tests

- [ ] Add catalog list fields required by the existing product-management table: dimension fields from `spec_payload`, a stable row identifier, and explicit `activeMr1: null` when unmapped.
- [ ] Keep pagination and `q` search behavior unchanged.
- [ ] Add an API contract test asserting catalog rows never synthesize MR.1 and preserve OEM NO 1.
- [ ] Run the focused API test and verify it fails before implementation and passes after implementation.

### Task 2: Switch product management to catalog read mode

**Files:**
- Modify: `frontend/src/views/admin/AdminProductsView.vue`
- Modify: `frontend/src/api/index.ts`
- Test: `frontend/tests/e2e/admin-products-flow.spec.ts`

- [ ] Load `/api/admin/oem-catalog/products?page=...&pageSize=...&q=...` for the product-management list.
- [ ] Map catalog rows to a dedicated view model without inventing MR.1 or legacy product IDs.
- [ ] Render OEM NO 1 as the primary identity, MR.1 as `—`, and catalog cross-reference/application counts.
- [ ] Render dimensions from catalog `specPayload` where present.
- [ ] Keep advanced filtering available only for fields supported by catalog search; unsupported legacy fields must be visibly disabled or omitted instead of silently querying old data.
- [ ] Hide create/edit/discontinue/restore/image actions in catalog mode and show a concise read-only status.
- [ ] Add E2E assertions that the page displays catalog data and no legacy MR.1 value.

### Task 3: Preserve legacy flows explicitly

**Files:**
- Modify: `frontend/src/views/admin/AdminProductsView.vue`
- Modify: `frontend/src/i18n/locales/zh-CN.ts`
- Modify: `frontend/src/i18n/locales/en-US.ts`
- Test: `frontend/tests/unit/` or contract tests

- [ ] Add a clear catalog-mode label explaining that MR.1 is pending customer definition.
- [ ] Ensure old mutation APIs and edit/new routes remain untouched and reachable only through their existing explicit routes.
- [ ] Add a unit/contract assertion that catalog mode does not call legacy mutation endpoints.

### Task 4: Verify and deploy

**Files:**
- Modify: none unless verification exposes a defect

- [ ] Run `dotnet build backend/SakuraFilter.sln`.
- [ ] Run focused API tests and frontend type-check/build.
- [ ] Build the production web image with a new immutable tag.
- [ ] Recreate production API/web using the existing production volumes and verify both are on the same Compose network.
- [ ] Run production Playwright list/filter/new-page smoke tests with `BASE_URL=https://localhost` and `BACKEND_URL=https://localhost`.
- [ ] Verify `/health/ready` and OEM catalog summary; do not clear or import production data in this change.
- [ ] Commit code and plan in Simplified Chinese.
