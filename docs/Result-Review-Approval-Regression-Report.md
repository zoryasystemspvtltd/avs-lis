# Result Review & Approval — Regression Report

**Date:** 20 December 2026  
**Comparison:** baseline commit `a13df01` versus the implemented working tree

---

## 1. Baseline versus final

| Verification area | Before | After | Status |
|---|---|---|---|
| Backend build | Succeeded | Succeeded | Pass |
| Angular production build | Succeeded with budget warnings | Succeeded with the same class of warnings | Pass |
| Safe existing backend tests | 93 passed | 93 passed | Pass |
| Relevant existing Angular tests | 42 passed | Included in a 53-spec run that passed | Pass |
| Full Angular suite | Aborted by pre-existing Karma error | Same abort | Pre-existing, not newly introduced |
| Database-backed tests | BLOCKED | BLOCKED | Blocked |
| New module tests | Not applicable | 32 backend passed; 11 Angular specs included in the 53-spec pass | Pass |
| Transaction tests | Not available | BLOCKED | Blocked |
| Concurrency tests | Not available | Unit stale-fingerprint test passed; DB concurrency BLOCKED | Partial |
| Code coverage | Not generated | `.coverage` file produced; percentages not extracted | Unverified |

---

## 2. Existing functionality impact

| ID | Area | Assessment |
|---|---|---|
| REG-001 to REG-006 | Registration, booking, collection, receiving, analyzer | No source change |
| REG-007 to REG-008 | Lab result entry and result edit | `GetBySampleNo` behaviour preserved; new exact method added |
| REG-009 to REG-012 | Existing approval and rejection screens | No source change to those screens or review methods |
| REG-013 | Re-run | No source change |
| REG-014 to REG-016 | Calculation, H/L, formulas | Existing engine reused; calculation tests still pass |
| REG-017 to REG-021 | Reports, release, notifications, HIS, billing | Existing DoctorReview path reused; live release not retested |
| REG-022 to REG-023 | Permissions and menus | Existing entries unchanged; one menu added |
| REG-024 to REG-026 | Audit, API contracts, migrations | Existing contracts unchanged; additive migration prepared and not applied |
| REG-027 to REG-028 | Builds | Pass |
| REG-029 | Other suites | Safe suites re-run. Database suites not run |

---

## 3. Shared-component evidence

`TestResultEditManager.GetBySampleNo` now delegates to a private loader with `exactSampleOnly: false`, so the HISRequestNo fallback remains. `GetByExactSampleNo` uses the same loader with the fallback disabled.

No existing public API route or request contract was changed.

---

## 4. Independent architecture review

- No existing functionality was removed.
- No existing public API contract changed incompatibly.
- Existing eligibility methods are reused rather than rewritten.
- Existing rejection methods and status values are unchanged.
- Existing menus remain. One menu was added.
- The new permission was not granted to existing roles.
- Result-edit rules were not weakened. Doctor save is rejected by the new module.
- Calculation logic was not duplicated.
- Analyzer, report layout, and notification code were not modified.
- No clinical schema change was introduced.
- No existing test was removed or disabled.

Residual concerns:

- Doctor multi-test barcode approval is not atomic.
- The operational database does not yet contain the new module row.
- Live approval equivalence was not executed against a database.

---

## 5. Independent QA review

Frozen functional requirements are implemented in source. Critical authorization, exact matching, doctor read-only, bulk rejection absence, and individual approval/rejection paths have automated unit tests.

Unverified items:

- Database transaction rollback
- Concurrent approval
- Live report release and notification behaviour
- Full Angular regression
- Manual acceptance
- 90% coverage claim

No newly introduced automated test failure remains in the executed suites.

---

## 6. Outstanding risks

1. Applying the RBAC migration requires explicit approval and an isolated verification first.
2. Until that migration is applied, only Administrator can use the new screen through the existing administrator bypass.
3. Existing `PUT api/Patients` and anonymous `ResultsController` findings remain outside this module.
4. Doctor approval of a multi-test barcode can leave earlier tests approved if a later test fails.
