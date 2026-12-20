# Result Review & Approval — Technical Design

**Product:** ZoryaLMS  
**Date:** 20 December 2026  
**Status:** Implemented as an additive module. Ready for manual QA. Not released.

This design follows the frozen implementation prompt. Doctor result editing, bulk rejection, extra barcode eligibility, mandatory individual review before bulk approval, and a barcode-level approval status are out of scope.

---

## 1. Final requirements

One Working Board screen lets an authorized user review pending barcodes and perform individual or bulk approval through the existing Technician Approval and Doctor Approval workflows. Technicians may correct measured results through the existing result-edit rules. Doctors see results read-only. Rejection remains an individual existing rejection. Existing screens, eligibility, status values, report release, and notifications are unchanged.

SampleNo and Barcode are the same identifier. The new screen matches SampleNo exactly and does not use the existing `HISRequestNo` fallback.

---

## 2. Architecture

New components orchestrate existing managers. They do not replace approval, rejection, result edit, or calculation.

```mermaid
flowchart TD
    Portal[Existing Angular Portal]
    Nav[Working Board]
    Screen[Result Review and Approval Component - NEW]
    Service[Result Review Approval Service - NEW]
    Api[Result Review Controller - NEW]
    Manager[Result Review Manager - NEW]
    Eligibility[PatientDetailManager.Get - EXISTING]
    Edit[TestResultEditManager - EXISTING]
    Approval[TechnicianReview and DoctorReview - EXISTING]
    Calc[CalculatedParameterEngine - EXISTING]
    Uow[GenericUnitOfWork - EXISTING]
    Db[(SQL Server)]

    Portal --> Nav --> Screen --> Service --> Api --> Manager
    Manager --> Eligibility
    Manager --> Edit
    Manager --> Approval
    Edit --> Calc
    Eligibility --> Uow
    Edit --> Uow
    Approval --> Uow
    Uow --> Db
```

---

## 3. Component design

| Component | Responsibility |
|---|---|
| `ResultReviewApprovalComponent` | Two-panel screen, stage mode, selection, unsaved-change prompt |
| `ResultReviewApprovalService` | Calls `/api/ResultReview` |
| `ResultReviewController` | Authenticated API. Stage status is fixed on the server |
| `ResultReviewAccess` | Builds the acting user from the server identity and claims |
| `ResultReviewManager` | Eligibility reuse, exact barcode load, save, approve, reject, bulk approve |
| `ResultReviewRules` | Exact SampleNo grouping, bulk normalization, fingerprint, bulk summary |
| `TestResultEditManager.GetByExactSampleNo` | New exact SampleNo retrieval. `GetBySampleNo` is unchanged |

---

## 4. API design

| Method | Route | Purpose |
|---|---|---|
| GET | `/api/ResultReview/context` | Authorized stages for the current user |
| GET | `/api/ResultReview/pending` | Pending barcodes for one stage |
| GET | `/api/ResultReview/barcode` | Exact barcode review details |
| PUT | `/api/ResultReview/results` | Technician result correction |
| POST | `/api/ResultReview/preview` | Existing calculation preview |
| POST | `/api/ResultReview/approve` | Individual approval of the active barcode |
| POST | `/api/ResultReview/reject` | Individual rejection of one test request |
| POST | `/api/ResultReview/approve-bulk` | Bulk approval |

There is no bulk rejection endpoint and no endpoint that accepts an arbitrary target status.

Existing routes remain available and unchanged.

---

## 5. Authorization design

```mermaid
flowchart TD
    Request[API request]
    Authn{Authenticated?}
    Admin{Administrator?}
    Module{ResultReviewApproval CanView and menu?}
    Stage{Requested stage authorized?}
    Action[Execute existing workflow]
    Deny[Reject]

    Request --> Authn
    Authn -->|No| Deny
    Authn -->|Yes| Admin
    Admin -->|Yes| Action
    Admin -->|No| Module
    Module -->|No| Deny
    Module -->|Yes| Stage
    Stage -->|No| Deny
    Stage -->|Yes| Action
```

The new menu permission grants access to the module. Technician actions also require Reports authorize or reject bits. Doctor actions require DoctorsApprovals authorize or reject bits. Result correction also requires the existing result-edit save bits. The client cannot supply the acting user, and the server ignores any client attempt to choose a status.

If a user has both stage authorities, the screen shows a stage selector. The server still validates the selected stage.

The new permission is not assigned to existing roles. Administrator continues to use the existing administrator bypass.

---

## 6. UI design

Route: `/result-review-approval`  
Menu: Working Board → Result Review & Approval  
Layout: pending barcode list on the left, patient and result details on the right.

Active barcode and checkbox selection are independent. Select All applies only to the currently displayed list. The screen does not select barcodes on load.

Technician mode shows Save. Doctor mode does not. There is no bulk reject button. Rejection applies to the selected test on the active barcode.

---

## 7. Data flow

### Technician review and approval

```mermaid
sequenceDiagram
    participant UI as Result Review screen
    participant API as ResultReviewController
    participant Mgr as ResultReviewManager
    participant Queue as PatientDetailManager
    participant Edit as TestResultEditManager
    participant Review as TechnicianReview

    UI->>API: GET pending Technician
    API->>Mgr: GetPending
    Mgr->>Queue: Get ReportGenerated
    Queue-->>Mgr: Eligible test requests
    Mgr-->>UI: Distinct exact SampleNo values
    UI->>API: GET barcode
    Mgr->>Edit: GetByExactSampleNo
    Edit-->>UI: Read or edit details
    UI->>API: PUT results
    Mgr->>Edit: Save
    UI->>API: POST approve
    Mgr->>Review: TechnicianReview for each eligible request
```

### Doctor review and approval

```mermaid
sequenceDiagram
    participant UI as Result Review screen
    participant Mgr as ResultReviewManager
    participant Queue as PatientDetailManager
    participant Review as DoctorReview

    UI->>Mgr: GET pending Doctor
    Mgr->>Queue: Get TechnicianApproved
    UI->>Mgr: GET barcode
    Mgr-->>UI: Read-only details
    UI->>Mgr: POST approve
    Mgr->>Review: DoctorReview
    Review-->>Review: Existing report-release notification
```

### Individual rejection

```mermaid
sequenceDiagram
    participant UI as Result Review screen
    participant Mgr as ResultReviewManager
    participant Review as Existing review method

    UI->>Mgr: POST reject with one testRequestId
    Mgr->>Mgr: Confirm exact SampleNo and current eligibility
    Mgr->>Review: TechnicianRejected or DoctorRejected
```

Checkbox selection is not used as the rejection target.

### Bulk approval

```mermaid
sequenceDiagram
    participant UI as Result Review screen
    participant Mgr as ResultReviewManager
    participant Review as Existing review method

    UI->>Mgr: POST approve-bulk with selected SampleNo values
    loop Each distinct barcode
        Mgr->>Mgr: Revalidate current eligibility
        alt Eligible
            Mgr->>Review: Approve each eligible test request
        else Not eligible
            Mgr-->>UI: Skipped
        end
    end
    Mgr-->>UI: Success, failed, and skipped counts
```

---

## 8. Transaction and partial failure

Each test request is processed independently. A successful approval is committed before the next test is attempted. A later conflict or failure does not roll back an earlier successful approval on the same barcode or in the same bulk request.

Barcode-level transaction atomicity is not a requirement.

Doctor notification remains after `DoctorReview` commits the status change. Notification scheduling is unchanged.

---

## 9. Concurrency

Optimistic concurrency is enforced at the individual test-request level.

1. Multiple users may open and review the same barcode. `GetBarcode` takes no lock.
2. Each test DTO carries a fingerprint of request id, result id, status, and parameter values.
3. Save, approve, and reject compare that fingerprint after a short `UPDLOCK, ROWLOCK` on `dbo.TestRequestDetails`, inside the same transaction that persists the change.
4. A stale fingerprint is rejected with: `The test result has been modified by another user. Please refresh and review the latest result.`
5. An already processed or ineligible test is rejected with: `This test has already been processed or is no longer eligible for this action.`
6. Bulk approval continues with remaining eligible tests and reports skipped or failed tests individually.
7. Existing `TechnicianReview` and `DoctorReview` take the same row lock and re-read status. Existing Technician Approval, Doctor Approval, and Patients bulk approval submit the loaded fingerprint. Those updated screens refuse the action when the fingerprint is missing. The API still accepts an omitted fingerprint from an older client; status is then re-read under the lock. The existing result-edit screen sends the optional fingerprint.
8. Re-run (`ReportStatusType.New`) is unchanged and does not use the fingerprint guard.
9. Analyzer processing and technician approval are sequential for the same test request. Analyzer order download, result upload, ASTM/HL7 communication, and re-run are unchanged. Analyzer-side review locking is not a requirement. This is a confirmed business workflow assumption. Analyzer-side concurrency was not independently tested.

No schema change, row-version column, user-lock table, or distributed lock was added.

---

## 10. Calculated parameter integration

```mermaid
flowchart LR
    Measured[Measured value change]
    Preview[Existing TestResultEdit preview]
    Engine[CalculatedParameterEngine]
    Display[Read-only calculated field and discrepancy mark]
    Save[Existing Save]
    Persist[ApplyCalculatedResults]

    Measured --> Preview --> Engine --> Display
    Measured --> Save --> Persist
```

Calculated fields stay read-only. Doctor mode does not preview or save. No new formula engine was added.

---

## 11. Existing functionality reuse

| Concern | Existing component |
|---|---|
| Technician eligibility | `PatientDetailManager.Get` with Report Generated |
| Doctor eligibility | `PatientDetailManager.Get` with Technician Approved |
| Result display and save | `TestResultEditManager` |
| Calculation preview | `TestResultEditManager.Preview` |
| Approval and rejection | `TechnicianReview` / `DoctorReview` |
| Authorization framework | `QAuthorize`, `MenuCatalog`, role menu catalog |
| Notifications | Existing `DoctorReview` path |

---

## 12. Database impact

No clinical table was added. A migration registers `UserModules.ResultReviewApproval` so Role Edit can grant the new menu. The migration does not grant the permission to existing roles. It was not applied to `ZoryaLMS`.

---

## 13. Security considerations

The new API requires authentication, module access, and stage authority. Exact SampleNo matching prevents a barcode from resolving an unrelated `HISRequestNo`.

Existing findings that were not silently remediated:

| Endpoint | Evidence | Severity | Impact | Recommendation |
|---|---|---|---|---|
| `PUT api/Patients` | Authorization is Reports OR DoctorsApprovals, then status selects the review method | High | Cross-stage approval if a caller can reach the endpoint | Separate stage authorization. Not changed in this module |
| `ResultsController` Post/Put | `AllowAnonymous` and writes results outside `TestResultEditManager` | High | Unauthenticated result write | Require authentication and existing edit rules |
| `POST/PUT api/sample` | Client supplies the target status | Medium | A caller with authorize/reject bits can request either approve or reject | Existing screens already use this contract. The new API fixes the status on the server |

The new module does not call those write paths.

---

## 14. Design decisions

1. One module and one menu, with stage authority taken from existing Reports and DoctorsApprovals permissions.
2. Eligibility is reused, then grouped by exact SampleNo. No rule requires every test on a barcode to share one status.
3. Approval remains per test request. The barcode is an orchestration key only.
4. Rejection stays at test-request granularity.
5. `GetBySampleNo` keeps its historical `HISRequestNo` fallback for existing consumers.

---

## 15. Known limitations

- Two-connection concurrency tests passed against `ZoryaLMS_ResultReview_QA`. They were not run against operational `ZoryaLMS`.
- Existing approval clients that omit a fingerprint still rely on the locked status re-read. The updated Technician Approval, Doctor Approval, and Patients bulk screens require the fingerprint.
- Analyzer processing is sequential with technician review under the confirmed business workflow. Analyzer-side review locking is out of scope and was not independently tested.
- The new module row is present on the QA catalog only. It is not present in operational `ZoryaLMS` until the prepared migration is separately approved and applied.
- Automated database-backed tests remain fail-closed against operational `ZoryaLMS`.
- Full Angular regression cannot be claimed while the existing Karma suite aborts.
- Manual acceptance testing was not executed.
