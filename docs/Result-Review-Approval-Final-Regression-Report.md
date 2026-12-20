# Result Review & Approval — Final Regression Report

**Date:** 20 December 2026  
**Release status:** NOT RELEASED  
**Validation status:** DEVELOPMENT COMPLETE — READY FOR MANUAL QA

---

## 1. Baseline comparison

| Item | Previous reported baseline | This closure run |
|---|---|---|
| Safe backend tests | 169 passed | Superseded by the full QA assembly run |
| Relevant Angular tests | 54 passed | 54 passed |
| Backend Debug | Passed | Passed |
| Backend Release | Passed | Passed |
| Angular production hash | `693796e9155d3267661a` | `7fa8f255629871260223` |

The Angular hash changed because the existing approval screens now require a loaded fingerprint. The production build succeeded with the same pre-existing budget and CommonJS warnings.

## 2. Full automated run

`LIS.Masters.Tests` against `ZoryaLMS_ResultReview_QA`:

| Result | Count |
|---|---:|
| Passed | 491 |
| Failed | 1 |
| Skipped | 3 |
| Total | 495 |

The later addition of two lock tests was verified separately. `ResultReviewSqlConcurrencyTests` then passed 24 of 24.

Relevant Angular command completed with `TOTAL: 54 SUCCESS`.

## 3. Regression areas

| ID | Area | Result |
|---|---|---|
| REG-001 to REG-005 | Registration, booking, collection, barcode, receiving | Covered by the QA integration suites that passed |
| REG-006 to REG-007 | Analyzer download and upload | No analyzer source change. No live analyzer hardware was used |
| REG-008 | Manual result entry | Concurrency setup saved synthetic manual results. `Manual_Entry_Creates_Results_For_Sample_Without_Analyzer_Data` passed in a targeted run. Three existing manual-entry tests were inconclusive in the full suite because the newest New request belonged to a `TST` test with no parameter |
| REG-009 | Existing result editing | Edit screen fingerprint submission remains in place. Edit Angular specs are included in the 54 |
| REG-010 to REG-013 | Existing technician and doctor approval and rejection | SQL concurrency tests and existing fingerprint tests passed |
| REG-014 | Re-run | CON-018 passed. Re-run still creates a new request |
| REG-015 to REG-018 | Calculation, preview, discrepancy, ranges | Calculation and range suites passed in the full run |
| REG-019 to REG-020 | Report generation and release | Eight diagnostic print-selection tests passed after a synthetic paid, doctor-approved QA order was created |
| REG-021 | Notifications | Mock providers. Operational notification tables remained empty |
| REG-022 to REG-023 | RBAC and menus | Result Review module is present on QA only |
| REG-024 | API contracts | Optional fingerprint fields only |
| REG-025 to REG-029 | New approval, bulk, rejection, correction, doctor read-only | Manager, access, and SQL tests passed |
| REG-030 | Audit | Existing review note path unchanged |

## 4. Failures and skips

| Item | Classification |
|---|---|
| `TemplateEngine_Supports_Versioned_Active_Template_Fields` | Pre-existing. Default templates do not set `Version` |
| Three manual-entry tests inconclusive in the full suite | Existing tests select the newest New request. On QA that row belonged to a master-data test with no parameter. A later targeted attempt to force those tests to run reached a pre-existing test insert that writes `DateTime` default values into SQL `datetime` columns. Those legacy tests were not changed |
| Full Angular Karma suite | Not re-run. Previous baseline abort remains the `range` error |
| Left-nav, ChangePassword, EditModule scaffold specs | Pre-existing missing providers. Not included in the 54 |

No Result Review test failed.

## 5. Builds

| Build | Result |
|---|---|
| Lis.Api Debug | Succeeded |
| Lis.Api Release | Succeeded |
| LIS.Masters.Tests Debug | Succeeded |
| Angular `npm run build` | Succeeded, hash `7fa8f255629871260223` |

## 6. Database

Operational `ZoryaLMS` after testing: notification configuration 0, notification audit 0, no `ResultReviewApproval` module, 23 domain migrations, 0 patients.  
QA catalog retained: `ZoryaLMS_ResultReview_QA`.
