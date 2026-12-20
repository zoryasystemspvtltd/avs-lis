# Result Review & Approval — Codebase Discovery

**Product:** ZoryaLMS (`avs-lis`)  
**Phase:** 0 — discovery and impact analysis only  
**Date:** 20 December 2026  
**Requirements source:** `docs/Technician_Doctor Approval.docx`, plus the Phase 0 request that expands that document  
**Status:** No application code, schema, configuration, or operational data was changed. No migration was executed. No write-capable test was run. Manual browser acceptance was not performed.

| Classification | Meaning |
|---|---|
| **Confirmed** | Read from current source, entity, or migration source. |
| **Inferred** | Follows from confirmed code, but was not executed against a running system. |
| **Recommended** | Proposed future design. Not implemented. |
| **Unverified** | Cannot be established from the repository alone. The live database was not queried. |
| **Blocked** | Requires unavailable access, configuration, or a product decision. |

---

## 1. Executive Summary

ZoryaLMS already has separate Technician Approval and Doctor Approval workflows. Approval is stored on each `TestRequestDetails` row (`ReportStatus`), not on a barcode record. The barcode printed and searched in the laboratory is `SampleNo`. One `SampleNo` can cover several tests when those tests share the same invoice number and specimen code.

The current approval screens are list-and-detail screens. The technician list is `/technicianapprovals`. The doctor list is `/doctorapprovals`. Detail screens approve, reject, or re-run one test request. They do not edit results. Result correction is a different screen, `EditTestResultsComponent`, on `/lab-result-entry/:sampleNo` and `/edit-test-results/:sampleNo`.

A multi-select approval action already exists on the generic list component. It approves selected **test-request rows**, not grouped barcodes, and it does not show or correct results. The server endpoint behind that action, `PUT api/Patients`, accepts a list and calls the existing review methods one by one. Each repository update calls `SaveChanges` immediately. There is no batch transaction and no per-item success response.

Result editing currently allows New, Sent To Equipment, Report Generated, and Technician Approved. A saved change on a Technician Approved request resets that request to Report Generated and clears `ReviewedBy`, `ReviewDate`, `AuthorizedBy`, and `AuthorizationDate`. Doctor Approved results cannot be edited. The save API does not know whether the caller is a technician or a doctor.

The Calculated Parameter Framework is implemented in the current workspace. Calculated fields are skipped on save, recalculated by `CalculatedParameterEngine`, and shown read-only on the result-entry screen. Analyzer discrepancies are stored on `TestResultDetails` and displayed by the result-entry screen. The new approval screen must reuse that path. It must not add a second calculation engine.

**Recommended architecture (not implemented):** a new barcode orchestration layer that calls the existing result-save and review methods, with stage-specific server authorization. Do not call `PUT api/Patients` from the new screen without first closing its authorization gap. Do not change the existing approval screens.

**Blocked on product-owner and Pathologist decisions:** doctor correction versus the existing approval reset, barcode approval granularity, mixed statuses, bulk approval of barcodes that were not opened, discrepancy and incomplete-result rules, and whether Reject and Re-run belong on the new screen.

The earlier Calculated Parameter Framework discovery report, dated 12 December 2026, described a system with no formula engine. That description is no longer current. The framework is implemented in source. Live database migration state was not re-checked in this discovery.

---

## 2. Requirements Understanding

The requirements document asks for one approval page used by both technicians and doctors.

| Requirement | Current system | Gap |
|---|---|---|
| Left panel of pending barcodes | Pending queues list one row per test request, labelled Barcode No | No barcode-grouped pending list |
| Select a barcode and show patient, sample, tests, and results | Detail screen loads one test request and its runs | Not a barcode-wide review panel |
| Edit results before approval | Approval detail screens do not edit results | Correction exists only on Lab Result Entry / Test Result Edit |
| Approve the selected barcode | Approval is per test-request id | Barcode approval does not exist as its own operation |
| Approve all selected barcodes | List screen can approve selected test-request rows | Not barcode-level, no result review, no partial-failure response |
| Same page for doctor approval | Doctor has a separate list and detail screen | Shared screen does not exist |
| Doctor may correct results before approval | Existing save resets Technician Approved to Report Generated | Conflicts with “correct, then approve” unless a new rule is confirmed |
| Keep existing screens | Existing routes and menus are present | New module must be additive |

The Phase 0 request adds calculated-parameter review, discrepancy review, permission isolation, audit, concurrency, and regression constraints. Those constraints are treated as design requirements. They are not implemented by this discovery.

---

## 3. Current Solution Architecture

**Confirmed.**

| Project | Path | Responsibility |
|---|---|---|
| `Lis.Api` | `web/Lis.Api` | .NET Framework Web API, `QAuthorize`, SimpleInjector |
| `LIS.Businesslogic` | `LIS.Businesslogic` | Managers, including approval, result edit, and calculation |
| `LIS.DtoModel` | `LIS.DtoModel` | Entities and DTOs |
| `LIS.DataAccess` | `LIS.DataModel` | EF 6.4.4, `ApplicationDBContext`, `ModuleRepo`, `GenericUnitOfWork` |
| `Lis.Web` | `web/Lis.Web` | Angular 10 |
| `LIS.Masters.Tests` | `LIS.Masters.Tests` | MSTest |
| Analyzer console | `LisTCPIPConsole`, `LIS.Com.Businesslogic` | Parses analyzer traffic and posts to the API |

Entity Framework migrations live in `LIS.DataModel/Migrations`. `AutomaticMigrationsEnabled` is false in `LIS.DataModel/Migrations/Configuration.cs`. History is `dbo.MigrationHistory`, not `__MigrationHistory`.

`ModuleRepo.Add`, `Update`, and `Delete` each call `GenericUnitOfWork.SaveChanges()` (`LIS.DataModel/Repo/ModuleRepo.cs`, lines 29, 44, 58, 145). `GenericUnitOfWork.BeginTransaction()` exists (`LIS.DataModel/Repo/GenericUnitOfWork.cs`, line 22) and is used by invoice, visit, and commission managers. Approval review does not open a transaction.

Dependency injection is SimpleInjector in `web/Lis.Api/App_Start/SimpleInjectorConfig.cs`.

```mermaid
flowchart LR
  UI[Angular Lis.Web] --> API[Lis.Api controllers]
  API --> BL[LIS.Businesslogic managers]
  BL --> Repo[ModuleRepo and GenericUnitOfWork]
  Repo --> DB[(SQL Server)]
  Analyzer[Analyzer TCP console] --> API
```

This diagram is the existing architecture.

---

## 4. Existing Database and Entity Relationships

**Confirmed** from entity classes. Live indexes and foreign-key enforcement were not queried.

| Entity | Table | Key fields |
|---|---|---|
| `PatientDetail` | `PatientDetails` | `Id`, `HisPatientId`, `MRNo`, `VisitId`, `Name`, `Age`, `Gender` |
| `PatientVisit` | `PatientVisit` | `PatientVisitId`, `PatientId`, `VisitId`, `SaleInvoiceId` |
| `SaleInvoice` | `SaleInvoice` | `Id`, `InvoiceNo`, `PatientId`, `PatientVisitId`, `RequestDetailId`, `PaymentStatus` |
| `TestRequestDetail` | `TestRequestDetails` | `Id`, `SampleNo`, `HISTestCode`, `HISRequestNo`, `HISRequestId`, `SpecimenCode`, `SpecimenName`, `ReportStatus`, `PatientId`, `PatientVisitId`, collection and received dates |
| `TestResult` | `TestResults` | `Id`, `TestRequestId`, `SampleNo`, `ReviewedBy`, `ReviewDate`, `AuthorizedBy`, `AuthorizationDate`, notes |
| `TestResultDetails` | `TestResultDetails` | `Id`, `TestResultId`, `ParamValue`, calculation columns |
| `TestResultDetailsHist` | mapped class only | Class exists at `LIS.DtoModel/Models/DTO/Outflow/TestResultDetailsHist.cs`. No `DbSet` and no business-logic usage were found. |

`TestRequestDetail.SampleNo` is `MaxLength(30)`. There is no separate Barcode column on that entity. `BarCodeDto.SampleNo` is the barcode field used for printing.

```mermaid
erDiagram
  PatientDetails ||--o{ PatientVisit : has
  PatientDetails ||--o{ SaleInvoice : billed
  PatientVisit ||--o{ SaleInvoice : optional
  PatientDetails ||--o{ TestRequestDetails : owns
  PatientVisit ||--o{ TestRequestDetails : optional
  SaleInvoice ||--o{ TestRequestDetails : "HISRequestNo equals InvoiceNo"
  TestRequestDetails ||--o{ TestResults : "TestRequestId"
  TestResults ||--o{ TestResultDetails : "TestResultId"
  TestRequestDetails {
    long Id
    string SampleNo
    string HISRequestNo
    string HISTestCode
    string SpecimenCode
    int ReportStatus
  }
```

Cardinalities that are confirmed from write paths:

- One invoice number can create many `TestRequestDetails` rows, one per test (`SaleInvoiceManager`, around line 1010).
- Tests on the same invoice and specimen share one `SampleNo` (`SaleInvoiceManager` lines 996–1008; `SampleCollectionManager.EnsureBarcodeInternal`, lines 174–185).
- One test request can have more than one `TestResults` row over time. Result entry and approval screens use the latest or the request-linked result. Analyzer ingest skips a request that already has a result (`ResultManager.SaveTestResult`, lines 102–120).

**Confirmed in source, not re-checked on the live database:** `ApplicationDBContext.OnModelCreating` defines a unique index on `(SampleNo, HISTestCode, ReportStatus)` (line 99). There is no unique index on `SampleNo` alone. Application code allows the same `SampleNo` on several rows of the same `HISRequestNo` and rejects the same `SampleNo` on a different `HISRequestNo` (`SampleCollectionManager.ValidateBarcodeUnique`, lines 210–226). The unique index still allows the same sample and test to exist again after the earlier row changes status.

---

## 5. Barcode and Sample Relationship Analysis

| Question | Answer | Classification |
|---|---|---|
| Is a barcode equivalent to `SampleNo`? | Yes. Collection stores the barcode in `TestRequestDetail.SampleNo`. Lists label that field Barcode No. | Confirmed |
| Can one barcode contain multiple tests? | Yes, when tests share invoice number and specimen code and therefore share `SampleNo`. | Confirmed |
| Can one order contain multiple barcodes? | Yes. Different specimen codes produce different `SampleNo` values. | Confirmed |
| Can one patient have multiple barcodes under the same order? | Yes, by specimen. | Confirmed |
| Can one barcode contain tests with different approval statuses? | Yes. `ReportStatus` is per test-request row. Nothing forces sibling tests on one `SampleNo` to share a status. | Inferred from the per-row status model |
| Is approval barcode-level? | No. The API approves `TestRequestDetail.Id`. | Confirmed |
| Can one barcode contain multiple specimens? | The generated barcode includes the specimen code, and sharing is by invoice plus specimen. A manually entered barcode could theoretically be reused only within the same invoice, subject to `ValidateBarcodeUnique`. Mixed specimens on one generated barcode are not the normal path. | Confirmed for generated barcodes; manual reuse across specimens on the same invoice is not fully proven |
| Can one barcode contain analyzer and manual results? | Yes, across tests. For one test request, the first stored result wins and a later analyzer post is skipped. | Confirmed |
| Can one barcode have multiple result headers? | Yes. Each test request has its own `TestResults` rows. Re-runs add another request and result. | Confirmed |
| How are re-runs identified? | `CreateNewTestRequest` sets the old request to Finally Rejected and inserts a new request with the same `SampleNo` and test code, and a copied patient row. Detail screens list runs by `TestRequestId` as `RunIndex`. | Confirmed |
| How are rejected or cancelled tests represented? | Status values Technician Rejected, Doctor Rejected, and Finally Rejected. Collection rejection sets Finally Rejected. There is no separate cancelled-test status. Invoice cancellation blocks report print. | Confirmed |
| Can multiple test requests share a barcode? | Yes. | Confirmed |
| Unique identifier for loading a barcode? | `SampleNo` loads all matching requests in `GetBySampleNo`. Approval still needs each `TestRequestDetail.Id`. | Confirmed |
| Are barcode numbers globally unique? | No unique index on `SampleNo` alone. Source defines unique `(SampleNo, HISTestCode, ReportStatus)`. Application uniqueness rejects the same barcode on a different invoice. | Confirmed in source; live database unverified |

`GetBySampleNo` also matches `HISRequestNo` (`TestResultEditManager.cs`, lines 219–221). A barcode search and an invoice search are not the same key. The new screen must load by `SampleNo` only, or it can pull every test on the invoice.

Invoice and collection generate `SampleNo` as the normalized invoice number plus specimen code (`Helper.BuildSampleNo`). Older HIS intake still builds `SampleNo` as request number plus a specimen group tag. Receiving rejection clears `SampleNo` and returns the same request to New. Invoice cancellation does not change `TestRequestDetail.ReportStatus`. Collection and receiving lookup by barcode returns one matching row, not every test on that barcode.

Correct approval identity remains `TestRequestDetail.Id`. `SampleNo` is the display and grouping key. `HISRequestNo` is the invoice / order number shown as Invoice No on the approval lists.

---

## 6. Existing Technician Approval Workflow

**Confirmed.**

| Step | Location |
|---|---|
| Menu | `MenuCatalog.cs` line 30: `WORKING_BOARD_TECHNICIAN_APPROVAL`, module `Reports`, route `/technicianapprovals`, order 70. Left nav label is Technician's Approval. |
| Route guard | `permission.util.ts` line 31: module `Reports`, menu `WORKING_BOARD_TECHNICIAN_APPROVAL` |
| List | `list-testedsample.component.ts`: heading Samples to be reviewed by technician, `filterStatus: 2`, module `Patients` |
| List API | `GET api/Patients` with status Report Generated. `PatientDetailManager.Get` keeps only requests whose latest result has a non-blank parameter value. |
| Detail route | `/technicianapprovals/:id`, `TechnicianSampleDetailsComponent` |
| Detail API | `GET api/sample/{id}` → `SampleController.Get` → `GetTestResultByRequestId` |
| Approve | Button “Verified and ready for doctor's approval” posts status 3 to `POST api/sample` |
| Reject | Status 4 |
| Re-run | Status 0, which `ReviewProcess` treats as `ReportStatusType.New` and creates a new request |
| Authorization | `SampleController.Post` requires module `Reports` and `CanAuthorize` or `CanReject`. No `MenuKey` is set. |

```mermaid
sequenceDiagram
  participant UI as Technician list or detail
  participant API as SampleController or PatientsController
  participant BL as TestRequestDetailsManager
  participant DB as TestRequestDetails and TestResults
  UI->>API: POST api/sample or PUT api/Patients
  API->>BL: TechnicianReview(id, status, note, runIndex)
  BL->>BL: ValidateStatusTransition
  BL->>DB: Update ReportStatus and ReviewedBy
  API-->>UI: HTTP 200 or 400
```

Technician approval is allowed from Report Generated or Sent To Equipment (`ValidateStatusTransition`, lines 197–201). The pending list shows only Report Generated rows that already have a result value. That is a frontend/backend discrepancy: the server can approve a Sent To Equipment request that the queue does not list.

The detail screen does not edit parameter values. Result inputs are not part of `review()`.

`ReviewProcess` loads every request with the same `SampleNo` and `HISTestCode`. The selected run, or every run when `runIndex` is 0, receives the requested status. Other non-rejected runs of that same test are set to Technician Rejected (lines 108–138). List bulk approval sends `runIndex: 0`.

Existing bulk approval **does** exist:

- List checkboxes and Select All are in `list-module.component.html`.
- Technician modal button calls `editAll(3)`.
- `editAll` builds one request per selected row and calls `PUT api/Patients`.
- `PatientsController.Put` loops the list and calls `TechnicianReview` or `DoctorReview`.

That bulk path approves test-request rows. It does not group by barcode, does not review results, and does not return per-row failures. If one item throws, earlier items have already been saved. The batch modal buttons are not hidden by `hasAccess`. The API still enforces `QAuthorize`.

`PUT api/Patients` accepts `Reports` or `DoctorsApprovals`. It then chooses `DoctorReview` or `TechnicianReview` from the posted status. A Reports user can post a doctor status, and a DoctorsApprovals user can post a technician status. Detail `rerunSample` posts status 0 without a note or run index.

Reusable without changing current behavior: `TechnicianReview`, `ValidateStatusTransition`, `UpdateTestResulDetails`, `GetTestResultByRequestId`, and the pending-list filter. The new module should call those methods. It should not change their signatures or the existing screens.

---

## 7. Existing Doctor Approval Workflow

**Confirmed.**

| Step | Location |
|---|---|
| Menu | `WORKING_BOARD_DOCTOR_APPROVAL`, module `DoctorsApprovals`, route `/doctorapprovals`, order 90 |
| List | `list-doctorsample.component.ts`, `filterStatus: 3`, `isDoctor: true` |
| Queue rule | Status Technician Approved, latest result has a value, and `ReviewedBy` is set (`PatientDetailManager`, lines 105–108 and 397–433) |
| Detail route | `/doctor-samples/:id` |
| Approve | `authorize(5)` → `PUT api/sample` → `DoctorReview` |
| Second opinion | `authorize(3)` → `DoctorReview` with Technician Approved. Allowed only because `isDoctorReview` is true and current status is already Technician Approved. |
| Reject | `authorize(6)` |
| Authorization | `SampleController.Put` requires `DoctorsApprovals` and `CanAuthorize` or `CanReject` |

```mermaid
sequenceDiagram
  participant UI as Doctor detail
  participant API as SampleController.Put
  participant BL as TestRequestDetailsManager.DoctorReview
  participant N as NotificationManager
  participant DB as Database
  UI->>API: PUT api/sample status 5
  API->>BL: DoctorReview
  BL->>DB: ReportStatus DoctorApproved, AuthorizedBy, AuthorizationDate
  BL->>N: RaiseNotificationEvent
  N->>N: Send only when every invoice test is Doctor Approved
```

Doctor approval requires current status Technician Approved (lines 214–219). After approval, report print requires Doctor Approved (`TestReportManager.ValidateWorkflow`, lines 393–399) and full payment (`TestReportManager`, lines 78–81).

Downstream operations confirmed:

- Report-release notification is raised from `DoctorReview` after status becomes Doctor Approved.
- `NotificationManager.RaiseNotificationEvent` returns without sending unless every test on the invoice is Doctor Approved (lines 129–131).
- HIS submission from `DoctorReview` is commented out. The comment says submission was moved to a SQL job. The job itself was not found in this repository. **Unverified.**
- Report availability changes because print checks Doctor Approved and payment.

The new module must call `DoctorReview` so notification behavior stays in one place. It must not raise a second notification.

Doctor detail does not edit results. `CanEditStatus` allows editing while status is Technician Approved, but only through `TestResultEdit`. `Scripts/SeedRoleBasedPermissions.sql` grants the Doctor role `Reports` as well as `DoctorsApprovals`. If that seed is what the live database uses, a seeded Doctor can open Lab Result Entry and save. Live role rows were not read.

Doctor “Ask for Second Opinion” posts status 3 through `DoctorReview`. Because the request is already Technician Approved, the status stays 3, and `UpdateTestResulDetails` writes technician fields (`ReviewedBy`, `TechnicianNote`), not doctor authorization fields. The doctor detail screen selects the run whose status is 3. If no such run exists, `selectedRunIndex` stays 0, and `ReviewProcess` applies the posted status to every sibling of that sample and test.

---

## 8. Result Editing and Approval Reset Analysis

Verified methods:

| Method | File | Current behavior |
|---|---|---|
| `GetBySampleNo` | `TestResultEditManager.cs` line 211 | Loads requests by `SampleNo` or `HISRequestNo` |
| `Save` | line 349 | Updates one test result |
| `CreateManualResult` | line 508 | Inserts a result and moves New or Sent To Equipment to Report Generated |
| `CanEditStatus` | line 765 | See matrix below. The `isAdministrator` argument is unused. |
| `ApplyApprovalReset` | line 788 | Technician Approved becomes Report Generated |
| `Preview` | `TestResultEditManager.Calculations.cs` line 14 | Does not persist. Doctor Approved returns stored rows. |
| `TechnicianReview` / `DoctorReview` / `ReviewProcess` / `ValidateStatusTransition` / `UpdateTestResulDetails` | `TestRequestDetailsManager.cs` | Present and used by the current screens |

Editable statuses, **Confirmed**: New, Sent To Equipment, Report Generated, Technician Approved. Not editable: Technician Rejected, Doctor Rejected, Finally Rejected, Doctor Approved.

When a Technician Approved result is saved with a real change:

1. `ApplyApprovalReset` sets `ReportStatus` to Report Generated.
2. `ReviewedBy`, `ReviewDate`, `AuthorizedBy`, and `AuthorizationDate` are cleared.
3. The request leaves the doctor queue, because that queue requires Technician Approved and `ReviewedBy`.

The save API cannot distinguish a technician correction from a doctor correction. Authorization is module `Reports` or `Samples` with add, edit, or authorize. A doctor who has only `DoctorsApprovals` cannot save through this API.

Other write paths:

- Analyzer ingest: `ResultManager.SaveTestResult`, first result only. This path does not call `ApplyCalculatedResults`.
- `ResultsController.Post` and `ResultsController.Put` are `AllowAnonymous` and call `ResultManager` directly. `ResultManager.Update` deletes and reinserts detail rows and does not check approval status.
- Manual create: `CreateManualResult`. That path does not call `ApplyApprovalReset`. A Technician Approved request with no detail rows is scaffolded with `TestResultId = 0`, so the first save can leave Technician Approved in place.
- Approval methods update status and notes, not parameter values.

The `/edit-test-results` screen is stricter than the server. It shows and saves only Report Generated tests. `/lab-result-entry/:sampleNo` uses the server `canEdit` flag, so a Technician Approved test can be edited there.

Audit of a correction is appended to `TestResults.TechnicianNote` as old and new values, and also written with `logger.LogInfo`. `TestResultDetailsHist` and `TestResultHist` are not used. `ModuleRepo.Update` calls `SetActivityLog`, which overwrites `CreatedOn` and `CreatedBy` on entities that have those properties.

Correction and approval are not atomic today. They are separate HTTP calls and separate `SaveChanges` calls.

### Critical scenario — doctor correction

The reset behavior still exists.

| Option | Clinical effect | Feasibility | Authorization | Audit | Transaction | Existing impact | Risk |
|---|---|---|---|---|---|---|---|
| A. Keep reset | Doctor correction returns the test to the technician queue | Reuse `Save` unchanged | Doctor needs result-edit permission | Existing note audit | Separate save | Existing edit screen keeps current behavior | High. Contradicts the requirements document. |
| B. Controlled doctor correction | Doctor corrects a Technician Approved result and it stays eligible for doctor approval | New save path or a flag. Must not change technician save behavior. | New server check for doctor correction | Must record doctor identity and old/new values | Save and later approval are still two steps | Existing technician edit must still reset | High if the flag is client-controlled |
| C. Atomic correction and approval | Doctor submits corrections and approval together | Orchestration calls a doctor-safe save, then `DoctorReview` | Doctor approval permission required | Both correction and approval recorded | One transaction per test or barcode | Existing screens unchanged if new methods are additive | Medium if transaction boundaries are explicit |

**Recommended for confirmation, not selected:** Option C for the doctor Approve action, and Option B only if the product owner also wants a separate doctor Save that does not approve. Option A preserves current code and fails the stated doctor workflow. No business rule is finalized here.

---

## 9. Existing Approval Status Lifecycle

**Confirmed** from `LIS.DtoModel/Models/DTOEnums.cs`.

| Status | Value | Meaning | Edit | Technician approve | Doctor approve | Reject | Re-run |
|---|---|---|---|---|---|---|---|
| New | 0 | Booked / collected path before result | Yes | No | No | Collection reject is separate | Used as the re-run command value |
| Sent To Equipment | 1 | Sent to analyzer | Yes | Server allows | No | No technician-reject rule from this status except the listed cases | No |
| Report Generated | 2 | Result present | Yes | Yes | No | Technician reject allowed | No |
| Technician Approved | 3 | Waiting for doctor | Yes, and save resets to Report Generated | Duplicate technician approve rejected | Yes | Technician reject allowed | No |
| Technician Rejected | 4 | Technician rejected | No | No | No | Already rejected | UI offers re-run from rejected lists |
| Doctor Approved | 5 | Final approval | No | No | Duplicate rejected because current is not Technician Approved | No | No |
| Doctor Rejected | 6 | Doctor rejected | No | No | No | Already rejected | Re-run available from rejected workflow |
| Finally Rejected | 7 | Re-run source or collection rejection | No | No | No | Terminal for that row | New request is created from the old id |

```mermaid
stateDiagram-v2
  [*] --> New
  New --> SentToEquipment
  New --> ReportGenerated: manual or analyzer result
  SentToEquipment --> ReportGenerated: result saved
  SentToEquipment --> TechnicianApproved: server allows
  ReportGenerated --> TechnicianApproved
  ReportGenerated --> TechnicianRejected
  TechnicianApproved --> DoctorApproved
  TechnicianApproved --> DoctorRejected
  TechnicianApproved --> TechnicianRejected
  TechnicianApproved --> ReportGenerated: result edited
  TechnicianRejected --> New: re-run creates a new request
  DoctorRejected --> New: re-run creates a new request
  New --> FinallyRejected: old row after re-run or collection reject
```

Report release is a print gate, not a status. Print requires Doctor Approved and paid invoice.

Discrepancies:

- Queue lists Report Generated only. Server technician approval also accepts Sent To Equipment.
- Detail approve buttons are hidden by permission bits, not by a client status check. The server is the transition authority.
- List bulk approval sends `runIndex: 0`, which approves every run of that sample and test code. Detail approval sends the selected run id.

---

## 10. Barcode-Level Approval Feasibility

Barcode approval is feasible only as an orchestration over test-request approvals. It does not exist today.

| Scenario | Recommended handling | Decision needed |
|---|---|---|
| One test on the barcode | Call the existing review method for that request id | No |
| Several eligible tests | Approve each eligible request | Yes: all tests, or only eligible tests |
| Mixed statuses | Do not approve the whole barcode silently | Yes |
| Already approved test | Skip or fail that test. Server already rejects a duplicate doctor approval and a duplicate technician approval. | Yes: skip versus fail the barcode |
| Rejected test | Exclude from approval. Do not change its status. | Yes |
| Incomplete test | Current queues already hide requests with no result value. Approval methods do not themselves require every parameter. | Yes |
| Re-run | Approve the active request, not the Finally Rejected source row. Detail screens use `RunIndex`. | Yes: which run is active |
| Cancelled test | Finally Rejected rows must be excluded | Yes |
| Calculated parameter error | Existing save can persist a failed calculation message. Approval methods do not inspect `CalculationStatus`. | Yes, Pathologist |
| Analyzer discrepancy | Existing approval does not block on `HasCalculationDiscrepancy`. | Yes, Pathologist |

Approving every test on the barcode is unsafe when statuses differ. Approving only eligible tests matches the current per-request model. Individually selected tests inside the barcode are the safest clinical model and the largest UI change.

**Recommended pending confirmation:** the left list is barcode-based; Approve acts on eligible test requests of the active barcode; mixed or incomplete barcodes are shown and are not approved silently.

---

## 11. Bulk Approval Feasibility

Existing reusable pieces:

- Checkbox selection and Select All on the current list page, current page only.
- `PUT api/Patients` list processing.
- `TechnicianReview` and `DoctorReview`.

Unsafe to reuse unchanged:

- `PatientsController.Put` authorizes `Reports` or `DoctorsApprovals`. A Reports user can submit status Doctor Approved, and the controller calls `DoctorReview` without checking `DoctorsApprovals`.
- The loop is not transactional.
- The response is only HTTP 200 or an error.
- `runIndex: 0` approves sibling runs.
- The list action does not require the barcode to have been opened.

### Transaction handling

**Recommended:** one transaction per barcode, containing every eligible test request of that barcode. A failed test rolls back that barcode only. The batch response reports partial success across barcodes. A single transaction for the whole batch makes one bad barcode undo unrelated approvals and holds locks longer. A transaction per test request can leave one barcode half approved.

`BeginTransaction` exists. Approval managers do not use it today. Adding a transaction around existing review calls is feasible only if those calls share the same `DbContext`. That sharing is **Inferred** from SimpleInjector scoped context and was not executed.

### Eligibility

The server must re-check permission, current status, `SampleNo`, request id, result presence, rejection, and stale status. Client selection is not authority.

### Concurrency

`TestRequestDetail` has no row-version column. Duplicate technician approval is rejected by status check. Two concurrent approvals can both read Report Generated before either saves. **Inferred** lost-update risk. No optimistic concurrency token exists.

| Event | Current behavior |
|---|---|
| Two technicians approve the same request | Second call should fail after the first save, if the second read sees Technician Approved. A race is possible. |
| Two doctors approve | Second call fails because status is no longer Technician Approved, subject to the same race. |
| Edit during approval | No lock. Last writer wins at row level. |
| Approve a request no longer pending | Server throws. |
| Bulk request submitted twice | Second pass fails items already approved. Earlier successful items stay approved. |
| Partial failure | Already possible on `PUT api/Patients`. |

### Bulk response

**Recommended** response, not an existing DTO:

- total selected barcodes
- approved barcodes
- failed barcodes
- skipped barcodes
- per-barcode reason
- resulting status of each test request

---

## 12. Role-Based Access and Permission Analysis

**Confirmed** permission bits in `QAuthorize.cs`:

| Bit | Value |
|---|---|
| CanAdd | 1 |
| CanEdit | 2 |
| CanAuthorize | 4 |
| CanReject | 8 |
| CanDelete | 16 |
| CanView | 32 |

There is no separate Save, bulk, technician, or doctor bit. Technician versus doctor is a module split: `Reports` versus `DoctorsApprovals`.

Administrator bypasses `QAuthorize`. Menu checks are optional. If `MenuKey` is empty, module bits alone authorize the API. Current approval APIs do not set `MenuKey`.

Registration path for a new menu:

1. Add the item to `web/Lis.Api/Providers/MenuCatalog.cs`.
2. Add the same item to `web/Lis.Web/src/app/administration/roles/role-permission-catalog.ts`.
3. Add the route guard in `permission.util.ts`.
4. Add the left-nav link.
5. Grant role menu rows. Existing roles must not receive the new grant automatically.
6. Protect every new API with `QAuthorize` and a `MenuKey`.

Suggested key `WORKING_BOARD_RESULT_REVIEW_APPROVAL` matches the `WORKING_BOARD_*` pattern, but one menu key cannot express two authorities. **Recommended naming, not registered:**

- `WORKING_BOARD_TECH_RESULT_REVIEW` for technician mode
- `WORKING_BOARD_DOCTOR_RESULT_REVIEW` for doctor mode

One Angular screen can serve both modes. The server must still require the matching module and authorize bit. Technician permission must not approve as doctor. New grants must not be seeded onto existing roles without approval.

View-only users may open the screen only if CanView is granted. Save needs edit authority for the stage. Approve needs CanAuthorize. Reject, if added later, needs CanReject.

---

## 13. Calculated Parameter Framework Integration

**Confirmed: implemented in source.**

| Concern | Location |
|---|---|
| Engine | `LIS.Businesslogic/CalculatedParameters/CalculatedParameterEngine.cs` |
| Formula library | `FormulaLibrary.cs`, `CalculatedFormulaManager.cs`, `CalculatedFormulaController.cs` |
| Mapping fields | `TestParameterMappingMaster` formula fields and `FormulaVersionId` |
| Save and preview | `TestResultEditManager.Save`, `Preview`, `ApplyCalculatedResults` |
| Read-only | Save skips calculated codes. UI marks calculated parameters read-only. |
| Discrepancy | `HasCalculationDiscrepancy`, `CalculatedValue`, UI text `Analyzer value differs from calculated value. Please review.` |
| Snapshot | `FormulaSnapshot`, `CalculationStatus`, `CalculationMessage`, `CalculatedOn`, `ResultOrigin` |
| Tests | `CalculatedParameterEngineTests`, `FormulaLibraryTests`, `CalculatedFormulaMenuTests`, `edit-test-results.component.spec.ts` |

The framework is implemented and has automated tests. This discovery did not re-run those tests and did not verify the live database.

Result save and preview calculate from `FormulaExpression`, `DisplayDecimalPlaces`, and `RoundingMode` stored on the mapping. `FormulaVersionId` links the mapping to the formula library. `TestResultEditManager` does not look up the version table at calculation time. Analyzer ingest does not recalculate.

Integration points:

- Technician correction: reuse `TestResultEditManager.Save` and `Preview`.
- Doctor correction: cannot reuse `Save` unchanged, because that method resets Technician Approved.
- Approval review: display `IsCalculated`, `HasDiscrepancy`, `CalculatedValue`, and `CalculationMessage` from the existing DTO.
- Do not calculate in the approval manager or at report generation.

The 12 December discovery report said the framework did not exist. Current source supersedes that report.

---

## 14. Existing UI Architecture and Component Reuse

**Confirmed** Angular 10, one `AppModule`, route guards, Bootstrap button classes `btn btn-primary` and `btn btn-default`, shared `alert`, list search, and paging.

Reusable:

- `EditTestResultsComponent` result grid behavior: read-only calculated fields, discrepancy text, preview, Enter-key movement. Reuse the behavior. Do not modify that component for the new screen if a separate component can call the same APIs.
- `GetBySampleNo` already returns patient name, patient id, age, gender, invoice, sample number, tests, parameters, units, ranges, flags, method, calculated flags, and discrepancies.
- `GetTestResultByRequestId` already returns collection date, received date, and specimen. `TestResultEditSampleDto` does not currently expose collection date, received date, or specimen. The new screen needs those fields from the request or result header.
- List paging pattern exists, but `PatientDetailManager.Get` loads matching requests into memory and then pages. Default page size is 10.

A single component with a mode input is feasible. The existing result-entry component should remain the Lab Result Entry screen.

Usability recommendations:

- Keep active barcode separate from checkbox selection.
- Warn before switching the active barcode when corrections are unsaved.
- Reload the active barcode after save or approval failure.
- Remove approved barcodes from the pending list after success.
- Do not let Select All mean every pending barcode in the database. Current Select All selects the current page only. Keep that meaning unless the product owner decides otherwise.
- Use server paging. Do not load thousands of barcodes into the browser.
- Ignore stale detail responses when the active barcode has changed.
- Follow existing `btn` classes and Working Board navigation. Do not restyle other screens.

---

## 15. Audit and Clinical Traceability

| Event | Current record | Classification |
|---|---|---|
| Manual correction | Old and new values appended to `TechnicianNote`; info log | Confirmed |
| Analyzer receipt | Result row and details; origin set on newer calculated-parameter path | Confirmed for current save path |
| Technician approval | `ReviewedBy`, `ReviewDate`, technician note | Confirmed |
| Doctor approval | `AuthorizedBy`, `AuthorizationDate`, doctor note | Confirmed |
| Rejection and re-run | Status change and notes; re-run creates a new request | Confirmed |
| Report release | Notification event after doctor approval, gated by invoice completeness | Confirmed |
| `TestResultDetailsHist` | Class exists, not registered on the context, not written by managers | Confirmed unused |

Gaps for the new module:

- Doctor correction would currently be written into `TechnicianNote`.
- Barcode approval has no barcode-level audit row. Per-request approval fields are sufficient if every approved request is updated through the existing review method.
- Bulk approval needs the same per-request audit, plus a record of partial failure.
- Recalculation already appends calculation audit text during save.
- Discrepancy review is not recorded as a separate acknowledgement.

**Recommended minimum:** keep writing through the existing note and approval fields, and add the acting role to the correction note. Do not create a parallel audit subsystem unless the Pathologist requires a structured history. Do not start writing `TestResultDetailsHist` without a migration review. Live table existence is unverified.

---

## 16. Rejection and Re-run Analysis

**Confirmed.**

- Technician reject and re-run require `Reports` reject bit on the detail screen.
- Doctor reject requires `DoctorsApprovals` reject bit.
- Rejection is per test request, and `ReviewProcess` can also mark sibling runs of the same sample and test as Technician Rejected.
- The approval note is optional in the API. Collection rejection requires a reason. Approval rejection does not.
- Re-run creates a new test request with the same `SampleNo`. It does not generate a new barcode.
- The old request becomes Finally Rejected. Old results remain on the old request id.
- Rejected rows leave the pending approval queues because those queues filter by Report Generated or Technician Approved.
- Analyzer order effects of rejection were not fully traced. **Unverified.**

Reject and Re-run are not in the requirements document. **Recommended:** leave them on the existing screens for the first release, and add them to the new screen only after confirmation.

---

## 17. API Reuse and Proposed API Operations

Existing APIs that can be reused:

| Operation | Method and route | Notes |
|---|---|---|
| Pending technician rows | `GET api/Patients` status 2 | Per test request |
| Pending doctor rows | `GET api/Patients` status 3 | Per test request |
| Barcode results | `GET api/TestResultEdit/{sampleNo}` | Also matches invoice number |
| Save correction | `PUT api/TestResultEdit` | Resets technician approval |
| Preview calculation | `POST api/TestResultEdit/preview` | No persist |
| Technician approve one request | `POST api/sample` | Existing |
| Doctor approve one request | `PUT api/sample` | Existing |
| Multi-row approve | `PUT api/Patients` | Exists, unsafe as the new module contract |

Proposed operations, **not implemented**:

| Proposal | Method | Route | Permission | Reuse | Risk |
|---|---|---|---|---|---|
| Pending barcodes | GET | `api/ResultReview/pending` | Stage view permission | Queue filters from `PatientDetailManager` | Medium |
| Barcode detail | GET | `api/ResultReview/{sampleNo}` | Stage view permission | `GetBySampleNo` plus dates and specimen | Low |
| Save measured corrections | PUT | `api/ResultReview/results` | Stage edit permission | Technician: existing `Save`. Doctor: new non-resetting path after decision | High |
| Preview | POST | `api/ResultReview/preview` | Stage edit permission | Existing `Preview` | Low |
| Approve one barcode | POST | `api/ResultReview/approve` | Stage authorize permission | `TechnicianReview` or `DoctorReview` per eligible request | High |
| Approve selected barcodes | POST | `api/ResultReview/approve-batch` | Stage authorize permission | Same methods, per-barcode transaction | High |

Each proposal needs server validation of stage, status, and barcode membership. Responses must stay additive. Existing routes must keep their current contracts.

---

## 18. Database Impact Analysis

**Recommended, not executed.**

| Change | Needed? |
|---|---|
| New result or approval tables | No, if approval stays on `TestRequestDetails` and `TestResults` |
| New result columns | No. Calculated-parameter columns already exist in source. |
| Permission seed rows | Yes, for the new menu keys, after approval |
| Schema migration | Only if permission seed is delivered as a migration |
| Existing clinical data migration | No |
| Concurrency column | Optional. A row version would reduce double-approval races. Not present today. |
| Index on `SampleNo` and `ReportStatus` | Source already has unique `(SampleNo, HISTestCode, ReportStatus)`. A pending-barcode query may still need a status-oriented index. Live indexes are unverified. |

Do not add a second result store. Live schema was not queried, so column presence in the operational database is **Unverified** even though the entity and migration source contain the calculated-parameter fields.

---

## 19. Transaction and Concurrency Analysis

Current approval updates are immediate and independent. A barcode with three tests can be partly approved if the second review throws.

**Recommended:**

- Reload each request inside the transaction.
- Fail the barcode if any required eligible test is no longer in the expected status.
- Do not approve a barcode whose displayed result version is older than the stored result. A result timestamp or detail update marker would be needed. None exists today. **Unverified** whether `ResultDate` is sufficient.
- Treat a repeated approve of an already approved request as a skip or a conflict, and return that fact. Do not report success for a no-op doctor approval. Current doctor approval of an already approved request throws because status is not Technician Approved.

---

## 20. Performance and Scalability

No benchmark was run.

Confirmed query risks:

- `PatientDetailManager.Get` loads all patients and all requests of the requested status, filters in memory, then pages.
- `GetBySampleNo` loads all ranges, all parameters, and all equipment.
- Approval detail loads runs with joins.
- List paging defaults to 10 rows.

**Recommended:** server-side barcode grouping and paging, search by `SampleNo`, lazy load of the active barcode only, and no calculation preview for every pending barcode. Analyzer ingest can change a pending barcode while it is displayed, so the approve call must re-read status.

---

## 21. Architectural Alternatives and Recommendation

| Criterion | A. UI calls existing APIs | B. Shared approval service extracted from current managers | C. New orchestration layer |
|---|---|---|---|
| Compatibility | High if existing contracts stay | Medium, touches current managers | High if current managers stay callable |
| Reuse | High | High | High |
| Maintainability | UI owns barcode rules | Shared, but extraction can regress current screens | Barcode rules stay out of current screens |
| Authorization | Weak if UI calls `PUT api/Patients` | Can be fixed in the service | New APIs can require the correct stage |
| Transactions | Poor | Possible | Possible per barcode |
| Bulk | Existing list bulk is row-based | Can be redesigned | Can be redesigned |
| Concurrency | None added | Can be added | Can be added |
| Regression | Low for old screens if unused by them | Higher | Low for old screens |
| Complexity | Low | Medium | Medium |

**Recommendation:** Option C. Add an orchestration layer and new endpoints. Call `TestResultEditManager` for technician correction and preview, and call `TechnicianReview` and `DoctorReview` for approval. Do not extract or rewrite the current managers in the first implementation. Do not point the new screen at `PUT api/Patients`.

Option A is acceptable only for a read-only prototype. It cannot safely express barcode eligibility, doctor correction, or partial batch results.

---

## 22. Backward Compatibility and Regression Impact Matrix

| Area | Impact | Evidence |
|---|---|---|
| Patient registration | None | New module reads patient fields only |
| Test booking | Low | Reads `TestRequestDetails` |
| Sample collection | Low | Barcode identity is `SampleNo` created here |
| Sample receiving | Low | Received date is displayed; approval queues do not key off receiving alone |
| Analyzer order download | Low | Approval status changes can affect later analyzer expectations. Not fully traced. |
| Analyzer result upload | Medium | Shared result tables. First result wins. |
| Lab Result Entry | Medium | Shared save and calculation path. Existing screen must stay unchanged. |
| Test Result Edit | Medium | Same manager |
| Technician Approval | High | Shared review method. Existing screen must keep working. |
| Doctor Approval | High | Shared review and notification |
| Rejection | Medium | Shared `ReviewProcess` sibling-run behavior |
| Re-run | Medium | Same `SampleNo`, new request id |
| Calculated parameters | High | Must reuse the engine |
| H/L flags | Low | `TestResultRangeEvaluator` already used by result edit |
| Report generation | Medium | Reads stored `ParamValue` after approval |
| Report release | High | Doctor approval is the print gate |
| Notifications | High | `DoctorReview` raises the event; invoice completeness suppresses duplicates |
| HIS integration | Unverified | In-process submit is commented out |
| Role access | High | New keys must not widen doctor authority |
| Menus | Medium | Additive Working Board entries |
| Audit | Medium | Correction notes and approval fields |
| Billing print gate | Low | Print already requires Paid. Approval itself does not check payment. |

---

## 23. Existing Automated Test Coverage

**Confirmed** projects and frameworks:

- Backend: MSTest in `LIS.Masters.Tests`.
- Frontend: Angular spec for result entry, `edit-test-results.component.spec.ts`.
- Calculated parameters: engine, formula library, and menu tests.
- Result edit: `TestResultEditManagerTests`, which is an integration test and becomes inconclusive when the database has no editable result.
- Ranges: `TestResultRangeEvaluatorTests`.
- No test file is named for technician or doctor approval.

`LIS.Masters.Tests/App.config` points at `.\SQLEXPRESS` / `ZoryaLMS`. `DatabaseSetup` opens that connection at assembly start. Write-capable tests were not run in this discovery.

Coverage gaps: barcode grouping, doctor correction, bulk partial failure, stage authorization, notification idempotency through a new caller, and concurrent approval.

---

## 24. Proposed Test Scenario Inventory

These scenarios are for future implementation. None were executed.

### Technician

| ID | Scenario | Expected outcome |
|---|---|---|
| TA-01 | One barcode, one eligible test | Detail loads; approve moves that request to Technician Approved |
| TA-02 | One barcode, several eligible tests | Each eligible request is approved, or the barcode fails as one unit, according to the confirmed rule |
| TA-03 | Correct a measured result and save | Value saved; dependent calculated value refreshed |
| TA-04 | Approve after save | Status Technician Approved; `ReviewedBy` set |
| TA-05 | Approve a request that is not eligible | Server rejects; status unchanged |
| TA-06 | User without technician authorize permission | API returns forbidden |
| TA-07 | Approve an already technician-approved request | Rejected as duplicate |
| TA-08 | Request with no result value | Not approvable |
| TA-09 | Rejected test on the barcode | Not approved |
| TA-10 | Re-run request | Active request identified; Finally Rejected source row not approved |

### Doctor

| ID | Scenario | Expected outcome |
|---|---|---|
| DA-01 | Approve one barcode | Eligible requests become Doctor Approved |
| DA-02 | Several tests on one barcode | Confirmed granularity is applied |
| DA-03 | Doctor corrects a measured result | Behavior matches the confirmed option A, B, or C |
| DA-04 | Status after doctor correction | Matches the confirmed option |
| DA-05 | Correction audit | Old value, new value, doctor identity, and time are stored |
| DA-06 | Report print after approval | Print allowed only when existing print gates pass |
| DA-07 | Notification | One release notification when the invoice rule is satisfied |
| DA-08 | Second approval of the same request | No second notification |
| DA-09 | Technician attempts doctor approval | Forbidden |
| DA-10 | Edit after Doctor Approved | Rejected; stored value unchanged |

### Bulk

| ID | Scenario | Expected outcome |
|---|---|---|
| BK-01 | Several eligible barcodes | All approved; counts match |
| BK-02 | Mix of eligible and ineligible barcodes | Eligible succeed or fail according to the confirmed partial-success rule |
| BK-03 | Mixed statuses inside one barcode | Barcode is not silently fully approved |
| BK-04 | One barcode fails | Response names that barcode and reason |
| BK-05 | Two users approve the same barcode | One succeeds; the other receives a conflict |
| BK-06 | Same batch submitted twice | No second clinical approval |
| BK-07 | Pending list is stale | Server rejects the stale barcode |
| BK-08 | Failure inside one barcode transaction | That barcode rolls back |
| BK-09 | Response counts | Selected, approved, failed, and skipped counts are consistent |

### Calculated parameters

| ID | Scenario | Expected outcome |
|---|---|---|
| CP-01 | Calculated field | Read-only |
| CP-02 | Measured input corrected | Dependent value recalculated |
| CP-03 | Missing input | No numeric calculated result; message shown |
| CP-04 | Non-numeric input | No numeric calculated result |
| CP-05 | Analyzer value matches calculation | No discrepancy indicator |
| CP-06 | Analyzer value differs | Analyzer value kept; discrepancy shown |
| CP-07 | Red square | Existing discrepancy text shown |
| CP-08 | Analyzer value preserved | `ParamValue` remains the analyzer value |
| CP-09 | Formula snapshot | Snapshot remains on the result detail |
| CP-10 | Doctor Approved | Calculation and edit do not change the stored result |

### Authorization

| ID | Scenario | Expected outcome |
|---|---|---|
| AZ-01 | Menu visibility | Only granted stage menu is visible |
| AZ-02 | Direct URL | Route guard blocks |
| AZ-03 | API without permission | Forbidden |
| AZ-04 | Technician calls doctor approve | Forbidden |
| AZ-05 | Doctor calls an unrelated authorize action | Forbidden |
| AZ-06 | User with both stage permissions | Each action still checks the stage of the barcode |
| AZ-07 | View-only user | Can view if granted; cannot save or approve |
| AZ-08 | Bulk permission, if separated | Bulk rejected without that grant |

### UI

| ID | Scenario | Expected outcome |
|---|---|---|
| UI-01 | Checkbox selection | Selected count updates; active barcode is independent |
| UI-02 | Multiple selection | Approve All Selected appears |
| UI-03 | Active highlight | Only the reviewed barcode is active |
| UI-04 | Patient load | Patient, order, barcode, collection, and received values match the request |
| UI-05 | Multiple tests | Each test section shows specimen, parameters, units, ranges, flags |
| UI-06 | Unsaved change and barcode switch | User is warned |
| UI-07 | Save failure | Values remain editable; error shown |
| UI-08 | Approval failure | Barcode stays pending |
| UI-09 | Partial bulk failure | Success and failure lists shown |
| UI-10 | Refresh | Approved barcodes leave the pending list |
| UI-11 | Empty queue | Empty state shown |
| UI-12 | Large queue | Server page loads; browser does not receive the full queue |
| UI-13 | Calculated field | Cannot be typed |

### Regression

| ID | Existing function | Expected outcome |
|---|---|---|
| RG-01 | Technician list and detail | Same queue, buttons, and status results |
| RG-02 | Doctor list and detail | Same queue, approve, second opinion, and reject |
| RG-03 | Existing list bulk approve | Unchanged unless a separately approved fix is made |
| RG-04 | Lab Result Entry save | Same reset and calculation behavior |
| RG-05 | Analyzer first-result rule | Unchanged |
| RG-06 | Report print gates | Doctor Approved and Paid still required |
| RG-07 | Notification invoice rule | Unchanged |
| RG-08 | Re-run | Same barcode, new request, old row Finally Rejected |

---

## 25. Risk Register

| ID | Risk | Severity | Likelihood | Mitigation | Decision |
|---|---|---|---|---|---|
| R1 | Bulk approve of barcodes nobody opened | High | High | Require review, or confirm unreviewed bulk approval | PO |
| R2 | Technician permission performs doctor approval | Critical | Medium | Stage-specific API authorization; do not reuse `PUT api/Patients` unchanged | Security |
| R3 | Wrong tests grouped under a barcode | Critical | Medium | Load by `SampleNo` only; approve by request id | Design |
| R4 | Doctor Approved result edited | Critical | Low | Keep `CanEditStatus` denial | None |
| R5 | Doctor correction resets technician approval | High | High if existing save is reused | Confirm option A, B, or C | PO / Pathologist |
| R6 | Duplicate report release or notification | High | Medium | Call `DoctorReview` only | None |
| R7 | Partial barcode approval | High | High | Process each test request independently. Retain successful approvals. Barcode-level atomicity is not required | Confirmed |
| R8 | Concurrent correction and approval | High | Medium | Re-read status inside the transaction | Design |
| R9 | Unsaved corrections lost on barcode switch | Medium | High | Dirty check | PO |
| R10 | Analyzer value overwritten | Critical | Medium | Keep existing preservation rules | None |
| R11 | Wrong recalculation | Critical | Low | Reuse `CalculatedParameterEngine` only | None |
| R12 | Historical approved result changed | Critical | Low | Doctor Approved remains immutable | None |
| R13 | Existing approval screens regress | High | Medium | Additive module; regression scenarios RG-01 to RG-08 | None |
| R14 | `runIndex` 0 approves sibling runs | High | High | New approve path must pass the active request id | Design |
| R15 | Pending query loads the full queue | Medium | High | Server paging by barcode | Design |

---

## 26. Product-Owner and Clinical Decision Register

| # | Decision | Existing behavior | Recommended approach | Confirmation |
|---|---|---|---|---|
| 1 | Module and menu name | Separate Technician's Approval and Doctor's Approval | Result Review, with stage in the menu label | PO |
| 2 | One menu or two | Two menus and two modules | Two menu entries, one screen, stage chosen by permission | PO |
| 3 | Approval granularity | Per test request | Show barcode; approve eligible requests only | PO / Pathologist |
| 4 | Mixed statuses | Each row has its own status | Do not approve the barcode as a whole | PO |
| 5 | Doctor correction reset | Save resets Technician Approved to Report Generated | Do not use option A for the new doctor screen | PO / Pathologist |
| 6 | Save versus atomic approve | Separate screens today | Technician may save then approve. Doctor approve should be atomic if correction is allowed. | PO |
| 7 | Bulk approve without opening | Existing list bulk does this for test rows | Require the barcode to have been opened, or explicitly accept unreviewed bulk approval | PO / Pathologist |
| 8 | Analyzer discrepancy | Approval does not block | Pathologist decides whether discrepancy blocks approval | Pathologist |
| 9 | Calculation failure | Approval does not inspect calculation status | Pathologist decides | Pathologist |
| 10 | Incomplete results | Queue requires at least one value, not every parameter | Define complete | Pathologist |
| 11 | Reject on the new screen | Exists on current screens | Leave on current screens for the first release | PO |
| 12 | Re-run on the new screen | Exists on current screens | Leave on current screens for the first release | PO |
| 13 | Bulk transaction boundary | No transaction | Per test request. Successful approvals are retained if another test fails. Barcode-level atomicity is not required | Confirmed |
| 14 | Partial success | Current bulk can partially succeed and returns no item list | Return per-barcode results | PO |
| 15 | Separate bulk permission | No bulk bit exists | Use the same authorize bit unless bulk must be withheld | PO |
| 16 | Select All | Current page only | Keep current-page Select All | PO |
| 17 | Unsaved barcode switch | Not applicable on approval screens | Warn and keep the edits until confirmed | PO |
| 18 | Concurrent correction | No concurrency token | Server re-check; consider a row version later | PO |
| 19 | Calculated framework dependency | Implemented in source | New screen depends on that implementation remaining the only engine | PO |
| 20 | Extra audit | Notes and approval fields | Record doctor corrections under the doctor identity | Pathologist |

No decision in this register is finalized.

---

## 27. Proposed Phased Implementation Roadmap

Implementation must not start until the decision register is approved.

1. Confirm decisions 2, 3, 5, 7, 8, 9, and 13.
2. Add permission keys and menu entries without granting them to existing roles.
3. Add read-only pending-barcode and barcode-detail APIs.
4. Add technician save and approve orchestration that reuses current managers.
5. Add doctor correction only after the reset decision.
6. Add bulk approval with per-barcode transactions and a partial-result response.
7. Add automated tests for authorization, status transitions, calculation reuse, and regression of the existing screens.
8. Build the API and Angular production bundles.
9. Hand manual acceptance to the testing team.
10. Deploy only after explicit approval.

---

## 28. Files, Classes, Methods, APIs and Database Objects Inspected

- `docs/Technician_Doctor Approval.docx`
- `docs/Calculated-Parameter-Framework-Codebase-Discovery.md` (historical; superseded where noted)
- `LIS.DtoModel/Models/DTOEnums.cs` — `ReportStatusType`
- `LIS.DtoModel/Models/DTO/Inflow/TestRequestDetails.cs` — `TestRequestDetail`, `BarCodeDto`
- `LIS.DtoModel/Models/DTO/Inflow/PatientDetails.cs`, `PatientVisit.cs`
- `LIS.DtoModel/Models/DTO/SaleInvoice/SaleInvoice.cs`
- `LIS.DtoModel/Models/DTO/Outflow/TestResult.cs`, `TestResultDetails.cs`, `TestResultDetailsHist.cs`
- `LIS.DtoModel/Models/TestResultEdit/TestResultEditDtos.cs`
- `LIS.Businesslogic/TestRequestDetailsManager.cs` — `TechnicianReview`, `DoctorReview`, `ReviewProcess`, `ValidateStatusTransition`, `UpdateTestResulDetails`, `CreateNewTestRequest`, `GetTestResultByRequestId`, `TryCreateReportReleasedNotification`
- `LIS.Businesslogic/TestResultEditManager.cs` — `GetBySampleNo`, `Save`, `CreateManualResult`, `CanEditStatus`, `ApplyApprovalReset`
- `LIS.Businesslogic/TestResultEditManager.Calculations.cs` — `Preview`, `ApplyCalculatedResults`
- `LIS.Businesslogic/PatientDetailManager.cs` — pending queue filters
- `LIS.Businesslogic/SampleCollectionManager.cs` — barcode assignment and uniqueness
- `LIS.Businesslogic/SaleInvoiceManager.cs` — shared sample number
- `LIS.Businesslogic/Helper/Helper.cs` — `BuildSampleNo`
- `LIS.Businesslogic/ResultManager.cs` — first analyzer result wins
- `LIS.Businesslogic/TestReportManager.cs` — print gates
- `LIS.Businesslogic/TestResultRangeEvaluator.cs`
- `LIS.Businesslogic/Notifications/NotificationManager.cs`
- `LIS.Businesslogic/CalculatedParameters/*`, `CalculatedFormulaManager.cs`
- `web/Lis.Api/Controllers/Api/SampleController.cs`, `PatientsController.cs`, `TestResultEditController.cs`, `CalculatedFormulaController.cs`
- `web/Lis.Api/Providers/QAuthorize.cs`, `MenuCatalog.cs`
- `LIS.DataModel/Repo/ModuleRepo.cs`, `GenericUnitOfWork.cs`, `ApplicationDBContext.cs`
- Angular approval lists and details, `list-module` bulk actions, `sample.service.ts`, `permission.util.ts`, `role-permission-catalog.ts`, `edit-test-results`
- `LIS.Masters.Tests` inventory and `App.config` connection target

---

## 29. Unverified Findings and Limitations

- The live database was not queried. Source defines the unique index on `(SampleNo, HISTestCode, ReportStatus)`. Live indexes, foreign keys, permission grants, and applied migrations are unverified.
- `ResultsController` write paths and the seeded Doctor `Reports` grant were confirmed in source after the first draft of this report. Live grants were not read.
- No approval, save, or notification was executed.
- HIS SQL job submission is mentioned in a comment and was not found as a job definition in this repository.
- Analyzer order behavior after rejection was not fully traced.
- Whether `PatientsController.Put` is called by any client other than the generic list was checked in the Angular services and list component. Other clients are unverified.
- `TestResultEditManagerTests` can write when a database is available. Those tests were not run.
- Manual UI behavior was not observed in a browser during this discovery.
- The requirements document does not define mixed-status, discrepancy, or incomplete-result rules. Those remain decisions.

---

## 30. Final Discovery Conclusion

The Result Review & Approval module can be added without replacing the current Technician Approval, Doctor Approval, or Lab Result Entry screens. The safe design is a new orchestration layer over the existing review, save, preview, and calculation code.

The current system does not approve by barcode. It approves test requests. A barcode is `SampleNo`, and one barcode can contain several tests with different statuses. Existing bulk approval selects test-request rows and does not review results.

Doctor correction cannot reuse the current save unchanged, because that save returns a Technician Approved result to Report Generated. That rule must be confirmed before design is frozen.

Calculated parameters are implemented and must be reused. Existing approval, print, payment, and notification gates must remain the only release path.

No application files, database schemas, or configurations were modified while preparing this report. Implementation must wait for explicit product-owner approval of the architecture, business rules, and design.
