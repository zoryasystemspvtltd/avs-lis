# Result Review & Approval — Baseline Report

**Product:** ZoryaLMS (`avs-lis`)  
**Phase:** 0 — pre-implementation baseline  
**Date:** 20 December 2026  
**Branch:** `sougata`  
**Commit:** `a13df01` — Add calculated parameter framework and formula library for lab test results

No application code was changed before this baseline was recorded. No migration was executed. No operational database write was performed. No deployment was performed.

---

## 1. Repository state

| Item | Observed value |
|---|---|
| Current branch | `sougata` |
| Current commit | `a13df01` |
| Tracked application changes | None |
| Untracked files | `docs/Calculated Parameter Formulas - Implementation and Manual Test Guide.docx`, `docs/Result-Review-Approval-Codebase-Discovery.md`, `docs/Technician_Doctor Approval.docx`, `docs/~$chnician_Doctor Approval.docx` |

The untracked documents were left untouched. No user file was reverted or deleted.

### Relevant projects

| Project | Role |
|---|---|
| `LIS.DtoModel` | Entities, DTOs, manager interfaces |
| `LIS.DataModel` (`LIS.DataAccess`) | EF6 context, repositories, `GenericUnitOfWork`, migrations |
| `LIS.Businesslogic` (`LIS.BusinessLogic`) | Approval, result edit, calculation, notification |
| `web/Lis.Api` | Web API, `QAuthorize`, `MenuCatalog` |
| `web/Lis.Web` | Angular 10 portal |
| `LIS.Masters.Tests` | MSTest suite |

---

## 2. Discovery re-verification

The discovery report `docs/Result-Review-Approval-Codebase-Discovery.md` was checked against the current source on this commit. The following findings remain current.

| Finding | Current source evidence |
|---|---|
| Technician queue eligibility | `PatientDetailManager.Get` keeps `ReportStatus == ReportGenerated` and then `FilterRequestsWithEnteredResults(..., requireTechnicianReview: false)` |
| Doctor queue eligibility | Same method keeps `ReportStatus == TechnicianApproved` and requires entered values plus `ReviewedBy` |
| Approval unit | `TestRequestDetails.Id`. `TechnicianReview` / `DoctorReview` call `ReviewProcess` |
| Existing approve/reject API | `POST api/sample` requires Reports `CanAuthorize\|CanReject`. `PUT api/sample` requires DoctorsApprovals `CanAuthorize\|CanReject` |
| Existing bulk path | `PUT api/Patients` accepts a list. Not reused by the new module |
| Result edit lookup | `TestResultEditManager.GetBySampleNo` matches `SampleNo` **or** `HISRequestNo` |
| Exact sample lookup already exists | `TestRequestDetailsManager.GetTestRequestsBySampleNo` matches `SampleNo` only |
| Result edit rules | `CanEditStatus` blocks rejected and Doctor Approved. Save skips calculated codes and calls `ApplyApprovalReset` for Technician Approved |
| Calculation | `CalculatedParameterEngine`, preview, and calculated-result policy are implemented |
| Persistence | `ModuleRepo.Update` calls `SaveChanges` immediately |
| Transactions | `GenericUnitOfWork.BeginTransaction` exists. Existing approval does not use it |
| Notification | `DoctorReview` calls `TryCreateReportReleasedNotification` after `ReviewProcess`. `NotificationManager.RaiseNotificationEvent` enqueues and then `NotificationBackgroundDispatcher.ScheduleProcessing` |
| Menus | Working Board technician approval order 70, lab result edit 80, doctor approval 90 |
| Permissions | `QAuthorize` ORs permission bits. Administrator bypasses. Menu keys must stay aligned between `MenuCatalog.cs` and `role-permission-catalog.ts` |
| JSON | Web API uses camelCase |

The latest implementation prompt supersedes earlier discovery recommendations. Doctor editing, bulk rejection, extra barcode eligibility, mandatory individual review before bulk approval, and a barcode-level approval status are out of scope.

---

## 3. Existing behaviour baseline

### Technician Approval eligibility

A request is listed when its status is Report Generated and the latest result has at least one non-blank parameter value.

### Doctor Approval eligibility

A request is listed when its status is Technician Approved, the latest result has at least one non-blank parameter value, and `ReviewedBy` is set.

### Approval and rejection

Technician approve sets Technician Approved. Technician reject sets Technician Rejected. Doctor approve sets Doctor Approved and then attempts report-release notification. Doctor reject sets Doctor Rejected. `ValidateStatusTransition` rejects invalid current statuses and duplicate technician approval. `ReviewProcess` with a non-zero run id applies the requested status to that run and technician-rejects other non-rejected siblings of the same SampleNo and HISTestCode.

### Result editing

Measured values may be saved when `CanEditStatus` allows the current status. Calculated parameters are skipped. A changed Technician Approved result is reset to Report Generated. Doctor Approved results cannot be edited.

### Calculation, H/L, report release

Calculation uses the existing engine, precision, rounding, and discrepancy fields. H/L flags come from existing range evaluation. Diagnostic print requires Doctor Approved and the existing payment gate. Notification is raised only when every invoice test is Doctor Approved, and a previously successful channel send is skipped.

### Permission registration

Role Edit builds its menu tree from the frontend catalog. Saving a menu grant looks up `UserModules` by the catalog module name and skips the grant if that module row is absent.

---

## 4. Build baseline

| Build | Command | Result |
|---|---|---|
| Backend Debug | `MSBuild web\Lis.Api\Lis.Api.csproj /p:Configuration=Debug` | Succeeded |
| Test project Debug | `MSBuild LIS.Masters.Tests\LIS.Masters.Tests.csproj /p:Configuration=Debug` | Succeeded |
| Angular production | `npm run build` in `web/Lis.Web` | Succeeded |

### Toolchain

| Tool | Version |
|---|---|
| MSBuild | 18.11.1 |
| Node | v16.20.2 |
| npm | 8.19.4 |
| Angular | 10.2.5 |

### Existing Angular production warnings

These warnings were present before implementation:

- `test-report.component.css` exceeds the 6 kB budget.
- `sale-invoice-form.component.css` exceeds the 6 kB budget.
- `barcode.component.ts` depends on CommonJS module `ngx-barcode`.
- Initial bundle budgets of 2 MB are exceeded for ES2015 and ES5.

No backend build errors were recorded.

---

## 5. Test database safety

Source `Web.config`, `LIS.DataModel\App.config`, and `LIS.Masters.Tests\App.config` all point at `Server=.\SQLEXPRESS;Database=ZoryaLMS`.

A read-only catalog query on `.\SQLEXPRESS` returned only:

- `master`
- `model`
- `msdb`
- `tempdb`
- `ZoryaLMS`

No isolated test database exists. Database-backed tests, write-capable integration tests, migration execution, and concurrency tests that need SQL Server are **BLOCKED**. They were not run. Credentials were not recorded.

`LIS.Masters.Tests` assembly initialization opens the configured connection. The full test assembly was therefore not executed.

---

## 6. Automated test baseline

### Database-independent backend tests executed

Command: `vstest.console.exe LIS.Masters.Tests.dll` with a `FullyQualifiedName` filter for each class below.

| Suite | Total | Passed | Failed | Skipped |
|---|---:|---:|---:|---:|
| CalculatedParameterEngineTests | 13 | 13 | 0 | 0 |
| FormulaConfigurationValidatorTests | 5 | 5 | 0 | 0 |
| CalculatedResultPolicyTests | 7 | 7 | 0 | 0 |
| FormulaLibraryTests | 9 | 9 | 0 | 0 |
| TestResultRangeEvaluatorTests | 5 | 5 | 0 | 0 |
| SampleNoFormatTests | 5 | 5 | 0 | 0 |
| CalculatedFormulaMenuTests | 1 | 1 | 0 | 0 |
| ReportTemplateConfigurationHttpAuthTests | 3 | 3 | 0 | 0 |
| ReportTemplateConfigurationRbacTests | 4 | 4 | 0 | 0 |
| ReportLayoutConfigurationRbacTests | 5 | 5 | 0 | 0 |
| SampleCollectionDateTimeRulesTests | 11 | 11 | 0 | 0 |
| OperationalDateTimeStandardizationTests | 10 | 10 | 0 | 0 |
| UserSignatureValidationTests | 9 | 9 | 0 | 0 |
| NotificationWebConfigUsageTests | 6 | 6 | 0 | 0 |
| **Safe backend total** | **93** | **93** | **0** | **0** |

### Database-backed backend tests

| Suite | Status | Reason |
|---|---|---|
| All `IntegrationTestBase` suites, including `TestResultEditManagerTests` | BLOCKED | Only operational `ZoryaLMS` is available |
| Notification tests that open the database | BLOCKED | Same |
| Approval, rejection, transaction, and concurrency integration tests | BLOCKED | No isolated database; no existing approval manager tests |

No Technician Approval or Doctor Approval characterization tests exist today.

### Angular tests

| Execution | Result |
|---|---|
| Full suite `ng test --watch=false --browsers=ChromeHeadless` | 73 specs discovered. Run aborted by a pre-existing Karma/`webpack-dev-middleware` error: `Cannot read properties of undefined (reading 'range')` |
| Observed failures before abort | `ChangePasswordComponent should create` — missing `FormBuilder`. `EditModuleComponent should create` — missing `HttpClient` |
| Relevant subset: edit-test-results, report layout RBAC, report template RBAC, report template configuration | 42 passed, 0 failed |

The full Angular suite is a pre-existing incomplete baseline. It does not block implementation of the new screen, but full frontend regression cannot be claimed until that suite completes.

Coverage reports were not generated at baseline. No coverage tool was configured for a safe, database-independent run.

---

## 7. Verified implementation plan

The new module is additive.

1. Reuse `PatientDetailManager.Get` for stage eligibility, then group by exact `SampleNo`.
2. Add `GetByExactSampleNo` so the new screen never uses the `HISRequestNo` fallback. Leave `GetBySampleNo` unchanged for existing consumers.
3. Save technician corrections through `TestResultEditManager.Save` and preview through `TestResultEditManager.Preview`.
4. Approve and reject through `TechnicianReview` and `DoctorReview`, with the target status fixed on the server.
5. Add one menu, one module, one route, and one Angular screen.
6. Do not grant the new permission to existing roles.
7. Prepare a `UserModules` migration and do not apply it to `ZoryaLMS`.

### Proposed files

- `LIS.DtoModel/Models/ResultReview/ResultReviewDtos.cs`
- `LIS.DtoModel/Interfaces/IResultReviewManager.cs`
- `LIS.Businesslogic/ResultReviewRules.cs`
- `LIS.Businesslogic/ResultReviewManager.cs`
- `web/Lis.Api/Controllers/Api/ResultReviewController.cs`
- `web/Lis.Api/Providers/ResultReviewAccess.cs`
- `web/Lis.Web/src/app/LIS/samples/result-review-approval/*`
- `web/Lis.Web/src/app/_services/result-review-approval.service.ts`
- `LIS.DataModel/Migrations/202612201200000_ResultReviewApprovalRbac.cs`
- Backend and Angular tests for the new module

### Shared dependencies that may be touched

| File | Intended change |
|---|---|
| `TestResultEditManager.cs` / `ITestResultEditManager.cs` | Add exact SampleNo retrieval. Existing `GetBySampleNo` behaviour stays |
| `MenuCatalog.cs`, `role-permission-catalog.ts`, left nav, routing, permission rules, DI, project files | Additive registration only |

### Risks

| Risk | Handling |
|---|---|
| `GetBySampleNo` HISRequestNo fallback | New exact-match path |
| `PUT api/Patients` authorization gap | New module does not call it |
| Immediate `SaveChanges` and notification scheduling | Technician barcode approval can join the existing DbContext transaction. Doctor approval cannot be wrapped safely because notification processing is scheduled before an outer commit. Documented limitation |
| No row version | Re-read eligibility and result fingerprint immediately before individual approval or save |
| No isolated database | Database integration, transaction, and concurrency tests remain BLOCKED |
| New module absent from operational `UserModules` until an approved migration | Administrator can use the screen through the existing administrator bypass. Other roles cannot be granted the menu until the migration is approved and applied |

---

## 8. Prerequisites

| Prerequisite | Status |
|---|---|
| Architecture confirmed against current source | Established |
| Existing eligibility and approval methods identified | Established |
| Backend and Angular production builds succeed | Established |
| Safe automated tests recorded | Established |
| Isolated test database | Not available — database tests BLOCKED |
| Operational database unchanged | Confirmed — no migration executed |

Implementation may proceed. Database-backed validation remains blocked and must not be reported as passed.
