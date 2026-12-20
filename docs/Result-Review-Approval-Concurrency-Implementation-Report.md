# Result Review & Approval — Concurrency Implementation Report

**Product:** ZoryaLMS  
**Date:** 20 December 2026  
**Release status:** NOT RELEASED  
**Implementation status:** DEVELOPMENT COMPLETE — READY FOR MANUAL QA

Barcode-level atomicity is not a requirement. Successful test approvals are retained when another test fails.

---

## 1. Selected concurrency mechanism

Optimistic concurrency at the individual test-request level, strengthening the existing SHA-256 result fingerprint.

| Mechanism | Decision |
|---|---|
| Fingerprint of request id, result id, status, and parameter values | Reused and moved inside the persistence transaction |
| SQL Server `UPDLOCK, ROWLOCK` on `dbo.TestRequestDetails` | Selected. Short per-test lock. No schema change |
| EF6 transaction on the existing scoped `DbContext` | Selected. `ModuleRepo.SaveChanges` joins the ambient transaction |
| Row-version column | Not used. Would require a schema change |
| Barcode lock, user-lock table, Redis | Not used |

Two writers of the same test request serialize on the row lock. After the first writer commits, the second writer reloads, sees the new fingerprint or status, and is rejected.

`GetBarcode` takes no lock, so two users can review the same barcode at the same time.

---

## 2. Confirmed behaviour

- SampleNo and Barcode remain the same identifier. Approval and rejection remain per test request.
- Technician may edit, approve, and reject. Doctor may approve and reject and cannot edit.
- Bulk approval continues after a conflicting or already processed test.
- A successful approval is not rolled back because another test fails.
- Re-run with `ReportStatusType.New` is unchanged.
- Doctor notification still runs after `DoctorReview` commits.

User messages:

- Stale result: `The test result has been modified by another user. Please refresh and review the latest result.`
- Already processed: `This test has already been processed or is no longer eligible for this action.`

---

## 3. Modified files and methods

| File | Change |
|---|---|
| `LIS.Businesslogic/ResultReviewConcurrency.cs` | New lock, reload, eligibility, and message helper |
| `LIS.Businesslogic/ResultReviewRules.cs` | Stale fingerprint uses the confirmed message. Bulk summary accepts partial barcode outcomes |
| `LIS.Businesslogic/ResultReviewManager.cs` | Per-test approve/save/reject. Barcode transaction removed. Partial outcomes retained |
| `LIS.Businesslogic/TestResultEditManager.cs` | Per-test fingerprint on load. Save locks, reloads, and optionally validates fingerprint |
| `LIS.Businesslogic/TestRequestDetailsManager.cs` | Review locks sibling run rows, reloads, optionally validates fingerprint. Notification after commit |
| `LIS.DtoModel` DTOs and interfaces | Optional fingerprint fields and review overloads. Existing signatures retained |
| `edit-test-results.component.ts` | Sends optional `expectedFingerprint` |
| `result-review-approval.component.ts` | Sends per-test fingerprints on save, approve, reject, and opened-barcode bulk approval |
| `SampleController` / `PatientsController` | Pass optional `ExpectedFingerprint` into the existing five-argument review methods |
| `GET api/sample/{id}` | Adds optional `Fingerprint` on the loaded review test |
| `GET api/Patients` | Adds optional `Fingerprint` on pending approval list rows |
| Technician and doctor detail screens | Submit the loaded fingerprint on individual approval and rejection |
| Existing list bulk approval | Submits `expectedFingerprint` when the list row has one. Workflow is otherwise unchanged |
| `LIS.Masters.Tests` infrastructure | Fail-closed database gate. Operational `ZoryaLMS` is refused before open |

Existing `TechnicianReview` / `DoctorReview` four-argument methods remain. Existing callers keep their contracts.

---

## 4. Existing functionality impact

| Area | Impact |
|---|---|
| Eligibility, status transitions, calculated parameters, re-run | Unchanged rules |
| Existing approval screens | Same methods. Details load a fingerprint. Individual approve and reject submit it. Bulk submits it when present |
| Existing result edit | Same save rules. Optional fingerprint added |
| Report release and notification architecture | Unchanged. Duplicate doctor approval does not call `DoctorReview` again |
| API contracts | Additive optional fields only |
| RBAC, menus, analyzer communication | Unchanged by this concurrency activity |

---

## 5. Database schema impact

No clinical schema change. The Result Review RBAC migration was applied to `ZoryaLMS_ResultReview_QA` only. It was not applied to operational `ZoryaLMS`.

---

## 6. Database safety incident

During an extra notification-suite run, `NotificationPhase2Tests.Processor_Does_Not_Retry_Successful_Notification` executed against operational `ZoryaLMS` because that suite was not excluded and the database was reachable.

Read-only inspection after the run:

| Object | Observed state |
|---|---|
| Catalog | `ZoryaLMS` on `DESKTOP-9DK33VA\SQLEXPRESS` |
| `NotificationConfiguration` | One row inserted at `2026-12-20 21:50:11`, `CreatedBy`/`ModifiedBy` = `unit-test`, `IsEnabled` = 1 |
| `NotificationAudit` | One row, `InvoiceNo` = `INV-PROC-1`, `Status` = Sent, mock processor path |

No restore, delete, or configuration revert was performed, because operational writes require authorization. `Web.config` still has `Notification:UseMockProviders` = `true`.

A fail-closed test database gate is implemented. The authorized correction later deleted the two incident rows. `GetConfiguration()` on operational `ZoryaLMS` returns `IsEnabled = false`.

This incident is outside the concurrency design. It is recorded here because the operational database was written.

---

## 7. Remaining limitations

- Two-connection database concurrency tests passed on `ZoryaLMS_ResultReview_QA`.
- Existing approval clients that omit a fingerprint still rely on locked status revalidation. The updated existing screens require the fingerprint.
- Analyzer processing and technician approval are sequential under the confirmed business workflow. Analyzer-side review locking is not a requirement and was not independently tested.
- New Result Review business logic line coverage is 97.20%. See the test report.
- Manual browser acceptance was not executed.
- Operational notification tables are empty after the authorized correction.
