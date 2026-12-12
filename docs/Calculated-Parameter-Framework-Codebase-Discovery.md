# Calculated Parameter Framework — Codebase Discovery

**Product:** ZoryaLMS (`avs-lis`)  
**Scope:** Discovery only. No code, schema, configuration, or runtime behavior was changed.  
**Date:** 12 December 2026  
**Intended future workflow:** the existing Lab Technician manual result-entry screen. No new result-entry module is proposed.

This document separates four kinds of statement:

| Label | Meaning |
|---|---|
| **Confirmed** | Read from the current source, entity, or migration. |
| **Inferred** | Follows from confirmed code, but was not executed against a running system. |
| **Recommended** | A future design that fits this codebase. Not implemented. |
| **Unverified** | Not proven from this repository. A live database was not queried. |

Clinical formulas, units, reference intervals, and rounding conventions are not invented here. Examples such as Globulin or A/G Ratio are illustrations of dependency shape only.

---

## 1. Executive summary

ZoryaLMS stores every laboratory parameter result as a string on `TestResultDetails.ParamValue`. The manual result screen, technician verification, doctor approval, and the diagnostic report all read that stored string. The report computes High/Low flags when it is built. It does not compute a parameter from other parameters.

There is no calculated-parameter configuration. `HISParameterMaster`, `HISParameterRangMaster`, and `TestParameterMappingMaster` have no formula, result type, decimal-place, or critical-range fields. The word `Calculated` appears only as a method name in seed data (`Scripts/SeedLabResultEntryData.sql`), stored in `HISParamMethod`. That is a label, not an engine.

The manual workflow is one Angular screen, `EditTestResultsComponent`, on `/lab-result-entry/:sampleNo` and `/edit-test-results/:sampleNo`. Saving calls `PUT api/TestResultEdit`, implemented by `TestResultEditManager`. The first save inserts `TestResults` and `TestResultDetails` and moves a New or Sent To Equipment request to Report Generated. Later saves update existing detail rows. There is no separate Submit action. Technician approval and doctor approval are different screens and different status values on `TestRequestDetails.ReportStatus`.

Analyzer results use the same two tables. TCP listeners parse HL7 or ASTM and post to `api/lis`. `ResultManager.SaveTestResult` inserts a result only when that test request has no `TestResults` row yet. A later analyzer message for the same request is skipped. Nothing in that path evaluates a formula. The only numeric rewrite during parse is a fixed ×1000 for a few Erba count codes.

**Recommended direction.** Keep using the existing result row. Configure the formula on the test–parameter mapping, evaluate it inside the existing manual save, and persist the display string in `ParamValue`. Do not calculate during report generation. Record where each stored value came from, because the current columns cannot tell an analyzer value, a typed value, and an LMS-calculated value apart. Phase 1 should be arithmetic on that manual save only, including a calculated parameter that depends on another calculated parameter of the same test. Analyzer parsers should not be redesigned in that phase.

The largest structural gap is not the absence of a formula field. After any detail rows exist, the editor shows only those rows, and the update API cannot insert a parameter that was not already stored. An analyzer that sends Total Protein and Albumin but not Globulin will not show Globulin on the current screen, and the technician cannot add it through the current save.

---

## 2. Existing architecture relevant to result entry

**Confirmed.** The solution is a .NET Framework Web API (`web/Lis.Api`) with Entity Framework models in `LIS.DtoModel` and `LIS.DataModel`, business logic in `LIS.Businesslogic`, and an Angular client in `web/Lis.Web`. Analyzer I/O is a separate TCP console (`LisTCPIPConsole`) plus protocol classes in `LIS.Com.Businesslogic`. The console posts results to the API. It does not write the database itself.

`ApplicationDBContext` (`LIS.DataModel/DAL/ApplicationDBContext.cs`) exposes the masters and the result sets used below. The database initializer is null, so startup does not create or migrate tables.

A test request is one `TestRequestDetails` row: one sample number, one HIS test, one `ReportStatus`. A result header is one `TestResults` row pointing at that request. Parameter values are child `TestResultDetails` rows. Sale invoices point at the request through `SaleInvoiceDetail.RequestDetailId`. Approval status lives on the request, not on the parameter value.

```text
HISTestMaster
    └── TestParameterMappingMaster ── HISParameterMaster
                                            └── HISParameterRangMaster

TestRequestDetails  (ReportStatus)
    └── TestResults  (equipment, notes, review/authorization stamps)
            └── TestResultDetails  (ParamValue string)

TestMappingMaster  (analyzer code → HIS parameter code, per equipment)
```

Two different “mapping” objects are easy to confuse:

| Object | Table | Role |
|---|---|---|
| `TestParameterMappingMaster` | `TestParameterMappingMaster` | Which HIS parameters belong to which HIS test, and in what order. Used by manual result entry. |
| `TestMappingMaster` | `TestMappingMaster` | Which analyzer parameter code (`LISTestCode`) maps to which HIS parameter code, for one equipment. Used when an analyzer result is saved. |

`HISParameterMaster.HisTestId` and `HISParameterMaster.HISTestCode` still exist. Result entry prefers the mapping table and falls back to `HISTestCode` only when the test has no active mappings (`TestResultEditManager.ResolveParametersForTest`). Analyzer request matching still uses `HISParameterMaster.HISTestCode`, not the mapping table (`TestRequestDetailsManager.GetRequestDetails`).

---

## 3. Manual result-entry workflow

**Confirmed** unless marked otherwise. This is the Lab Technician path the calculated-parameter work must extend. It is not a separate module.

### 3.1 Opening a sample

| Step | What happens | Source |
|---|---|---|
| Recent samples | Working Board list at `/samples`. The Results link is `/lab-result-entry/{sampleNo}`. | `ListRawSampleComponent`; route in `web/Lis.Web/src/app/app.routing.ts` |
| Sample details | A Lab Result Entry button uses the same route. | `sample-details.component.html` |
| Direct edit list | `/edit-test-results` searches samples already in Report Generated. Opening one uses the same component. | `EditTestResultsComponent` |

`EditTestResultsComponent` (`web/Lis.Web/src/app/LIS/samples/edit-test-results/`) is both screens. `ngOnInit` treats the URL as edit mode when it contains `/edit-test-results`.

`GET api/TestResultEdit/{sampleNo}` → `TestResultEditController.Get` → `TestResultEditManager.GetBySampleNo`.

The header shows sample number, invoice/lab number (`HISRequestNo`), patient, age, and gender. Each test request on the sample is a tab, ordered by test name then test code.

**Inferred.** Recent Samples is not “every pending status.” `PatientDetailManager.Get` keeps requests that have been received and are New or Sent To Equipment. This review did not re-read that filter line by line; the result-entry load itself does not apply that filter. `GetBySampleNo` loads every request for the sample number or lab number.

### 3.2 How parameters are chosen and shown

`GetBySampleNo` (`TestResultEditManager`, around the request loop starting at line 236):

1. Load the latest `TestResults` row for the request (`OrderByDescending Id`).
2. If there is no header, or the header has no detail rows, and the status is editable, build a scaffold from master data. `TestResultId` is returned as `0`, so the next save creates details.
3. If detail rows exist, show those rows only. Mapped parameters with no stored row are not added.

`ResolveParametersForTest` (line 664):

- Find `HisTestMaster` by `HISTestCode`.
- If active `TestParameterMappingMaster` rows exist, order those parameters by `Sequence`, then description.
- Otherwise use `HISParameterMaster` rows whose `HISTestCode` matches, ordered by description.

`BuildParameters` / `BuildScaffoldParameters` fill the grid: code, name, value, unit (stored `ParamUnit`, otherwise `HISParamUnit`), reference range, H/L flag, method (`HISParamMethod`). Range and flag come from `TestResultRangeEvaluator.Apply`. They are not columns.

**Confirmed UI.** Every value is one text input. There is no numeric, dropdown, or qualitative control.

```147:149:web/Lis.Web/src/app/LIS/samples/edit-test-results/edit-test-results.component.html
<input type="text" class="form-control input-sm result-param-input" [(ngModel)]="p.resultValue"
  [readonly]="!p.isEditable" (ngModelChange)="onValueChange(p)"
  (keydown.enter)="onParameterEnterKey($event)" />
```

Enter moves focus to the next editable input. It does not save (`EditTestResultsComponent.onParameterEnterKey`).

### 3.3 Validation

**Client (`save` in `edit-test-results.component.ts`).** The test must be editable. In edit mode the status must be Report Generated (`2`). At least one parameter must have a non-blank value. There is no numeric parse and no “all parameters required” rule. The client posts only non-blank values. A cleared box is not sent, so the stored value is left as it is.

**Client flag (`recalcFlag`).** `parseFloat` sets H or L by splitting the displayed range text on `-`. Non-numeric text clears the flag. A range that is not `number - number` does not flag on the client.

**Server range (`TestResultRangeEvaluator.Apply`).** This does not reject a save. It selects a `HISParameterRangMaster` row for the parameter (gender, then age), prefers `HISRangeValue` as the display text, and sets L or H only when the value parses as a decimal and a bound is greater than zero. A bound of `0` is not used as a limit. `AgeType` (Year vs Month) is not converted; `patient.Age` is compared with the stored decimals.

**Inferred.** The client hyphen split and the server min/max can disagree for a text range, a range containing a hyphen, or a negative number. The next reload shows the server result.

**Server save (`TestResultEditManager.Save` and `CreateManualResult`).**

- Unknown `DetailId` on an update is skipped. A new parameter cannot be inserted on the update path.
- A blank update of an existing row throws `Result value cannot be empty`.
- An unknown parameter code on create throws.
- If details already exist, create throws `Results already exist for this test`.
- `Remark` is on `TestResultEditParameterSaveDto` and is sent by the client. `Save` never reads it.

### 3.4 Save

`PUT api/TestResultEdit` → `TestResultEditController.Put` → `TestResultEditManager.Save`.

Authorization on the controller: module `Reports`, alternate `Samples`. View allows CanView, CanAdd, CanEdit, or CanAuthorize. Save allows CanAdd, CanEdit, or CanAuthorize. Role `Administrator` is detected in the controller and passed in, but `CanEditStatus` does not use that flag.

DTOs are in `LIS.DtoModel/Models/TestResultEdit/TestResultEditDtos.cs`.

| DTO | Fields used |
|---|---|
| `TestResultEditSaveRequest` | `TestResultId`, `TestRequestId`, `Parameters` |
| `TestResultEditParameterSaveDto` | `DetailId`, `ParameterCode`, `ResultValue`, `Remark` (remark unused) |
| `TestResultEditSaveResult` | `Success`, `Message`, `ReportStatus`, `ReportStatusLabel` |

**Create** (`TestResultId <= 0`, `CreateManualResult`): insert `TestResults` if needed, then one `TestResultDetails` per non-blank posted value. `ParamValue` is the trimmed string. `ParamUnit` is copied from `HISParamUnit`. `EquipmentId` is the first active equipment, or null. If the request was New or Sent To Equipment, status becomes Report Generated. Other editable statuses are not changed on create.

**Update** (`TestResultId > 0`): update `ParamValue` on matching detail rows. Append an HTML line to `TestResult.TechnicianNote`:

`[dd/MM/yyyy HH:mm] {user} edited {LISParamCode}: '{old}' → '{new}'`

If the request was Technician Approved, `ApplyApprovalReset` sets it back to Report Generated and clears `AuthorizedBy`, `AuthorizationDate`, `ReviewedBy`, and `ReviewDate` on the result header.

`ResultManager` is not called from this path.

### 3.5 Edit, verification, and who may change a result

`ReportStatusType` (`LIS.DtoModel/Models/DTOEnums.cs`):

| Value | Name | Editable in `CanEditStatus` |
|---|---|---|
| 0 | New | Yes |
| 1 | Sent To Equipment | Yes |
| 2 | Report Generated | Yes |
| 3 | Technician Approved | Yes. Save demotes it to Report Generated. |
| 4 | Technician Rejected | No |
| 5 | Doctor Approved | No, including for Administrator |
| 6 | Doctor Rejected | No |
| 7 | Finally Rejected | No |

There is no Submit button. The first successful save of a new or sent request is what places the test on the technician queue.

| Queue | Route | API | Manager |
|---|---|---|---|
| Technician | `/technicianapprovals`, detail `/technicianapprovals/:id` | `POST api/Sample` | `TestRequestDetailsManager.TechnicianReview` |
| Doctor | `/doctorapprovals`, detail `/doctor-samples/:id` | `PUT api/Sample` | `TestRequestDetailsManager.DoctorReview` |

`SampleController` has no route prefix. Conventional Web API routing is `api/Sample`. Technician review requires module `Reports` with CanAuthorize or CanReject. Doctor review requires module `DoctorsApprovals` with CanAuthorize or CanReject.

Technician approval is allowed from Report Generated or Sent To Equipment. It sets `ReviewedBy`, `ReviewDate`, and appends the note to `TechnicianNote`. Doctor approval is allowed from Technician Approved. It sets `AuthorizedBy`, `AuthorizationDate`, and appends `DoctorNote`. Doctor approval also calls `TryCreateReportReleasedNotification`. A direct HIS submit in that method is commented out; a comment says HIS submission was moved to a SQL job. **Unverified** whether that job is deployed.

Values on both approval screens are displayed, not edited. **Inferred** from the workflow trace of `TechnicianSampleDetailsComponent` and `DoctorSampleDetailsComponent`; this review confirmed the status methods and did not re-walk every template binding.

Reject and re-run exist on the technician screen (`TechnicianRejected`, and status New via `CreateNewTestRequest`, which marks the old request Finally Rejected and clones a request). That clone path was not line-reviewed here. **Inferred** from `ReviewProcess` when the requested status is New.

### 3.6 What this means for a calculated value

A calculated number has to become a `ParamValue` before verification, because the approver and the report never derive it. The current update method cannot create the row if the analyzer, or an earlier partial save, did not store that parameter. The screen will also hide it. Both behaviors are confirmed.

---

## 4. Test Master and Parameter Master

### 4.1 Test Master

**Confirmed.** Class `HisTestMaster`, table `HISTestMaster` (`LIS.DtoModel/Models/DTO/HIS/HisTestMaster.cs`).

Fields: `Id`, `HISTestCode`, `HISTestCodeDescription`, `HISSpecimenCode`, `HISSpecimenName`, `CreatedOn`, `CreatedBy`, `IsActive`, `DepartmentCode`. `DepartmentName` is not mapped.

Manager: `HISTestMasterManager` (`LIS.Businesslogic/HISTestMasterManager.cs`).  
API: `HisTestController`, prefix `api/HisTest`.  
UI: `/test-master`, `/test-master/create`, `/test-master/:id`, `/test-master/edit/:id` (`TestListComponent`, `TestCreateComponent`, `TestDetailsComponent`, `TestEditComponent`).

Create and edit do not attach parameters. Uniqueness of test code and test name is enforced in the manager, not by a unique index seen in the model configuration. **Inferred** from the manager’s validation and from `OnModelCreating` not adding that index. A live database could still have an index that this repo does not create.

Permission key used by the menu: `MASTER_TESTMASTER` / module `HisTest`.

### 4.2 Parameter Master

**Confirmed.** Class `HISParameterMaster`, table `HISParameterMaster` (`LIS.DtoModel/Models/DTO/HIS/HISParameterMaster.cs`).

| Property | Type | Role |
|---|---|---|
| `Id` | int | Identity |
| `HISParamCode` | string | Globally unique in application code |
| `HISParamDescription` | string | Globally unique in application code |
| `HISParamUnit` | string | Free text. Not a foreign key |
| `HISParamMethod` | string | Free text. Not a foreign key |
| `LISParamCode` | string | Copied from the parameter code on create |
| `Comments` | string | `NVARCHAR(MAX)` added by migration `202607190610000_ParameterMasterComments` |
| `HISTestCode` | string | Legacy denormalized test code |
| `HisTestId` | int? | Legacy nullable FK to `HISTestMaster` |
| `CreatedOn` | DateTime | |

Absent on this class: data type, numeric vs text vs qualitative, decimal places, formula, calculated flag, critical limits, active flag. The Angular form still posts `isActive`. The entity has no such property, so the API ignores it.

Manager: `HisParameterMasterManager` in `LIS.Businesslogic/SetupDomainManagers.cs`.  
`ValidateParameterUniqueness` rejects a duplicate code or a duplicate description, case-insensitive, across all parameters.  
API: `HisParameterMasterController`, prefix `api/HisParameterMaster`, in `web/Lis.Api/Controllers/Api/SetupDomainControllers.cs`.  
UI: generic master screens at `/his-parameters`. Form fields include code, description, unit (dropdown of `UnitMaster` names), method (dropdown of `MethodMaster` names), and comments. The screen does not send `hisTestId`. The form comment in the client says Parameter Master is independent of Test.

`UnitMaster` (table `UnitMaster`, API `api/Unit`) and `MethodMaster` (table `MethodMaster`, API `api/Method`) are separate lookups. The parameter stores the lookup **name** string.

### 4.3 How parameters link to tests

**Confirmed.** Class `TestParameterMappingMaster`, table `TestParameterMappingMaster`.

Fields: `Id`, `HisTestId`, `HisParameterId`, `IsActive`, `Sequence`, `CreatedBy`, `CreatedOn`. Display codes and names are not mapped; the manager fills them for the API.

Migration `202607081220000_LabResultRestructure` creates the table, makes `HISParameterMaster.HisTestId` nullable, copies existing parameter rows that have a test id into the mapping, and adds unique index `UX_TestParameterMappingMaster_Test_Param` on `(HisTestId, HisParameterId)`.

One parameter id can appear on many tests. The same pair cannot appear twice. Parameter codes remain globally unique, so reuse means one master row on many mapping rows, not two parameters with the same code.

`Sequence` was added by migration `202607190636000_TestParameterMappingSequence`: backfill with `ROW_NUMBER()` per test, then `INT NOT NULL` default 1. Validation only requires `Sequence >= 1`. Sequence is not unique within a test.

`TestParameterMappingCrudManager.ExistsDuplicate` checks active rows only. `Delete` sets `IsActive = false` and does not remove the row. **Inferred:** after a soft delete, the application would allow another active row for the same pair, and the unique index would reject the insert. This was not executed.

API: `api/TestParameterMappingMaster`.  
UI: `/test-parameters` (list, create, edit) on the generic master form. Fields: test, parameter, sequence, active. The parameter picker is disabled on edit.

Consumers of sequence:

- Mapping list order (`TestParameterMappingCrudManager.Get`)
- Manual result parameter order (`ResolveParametersForTest`)
- Report value order (`TestRequestDetailsManager.BuildParameterSequenceLookup`)

### 4.4 Reference ranges

**Confirmed.** Class `HISParameterRangMaster` (the source spelling has no second “e”), table `HISParameterRangMaster`.

Fields: `HISRangeCode`, `HISRangeValue` (display text), `Gender`, `AgeFrom`, `AgeTo`, `AgeType` (`Year` or `Month`), `MinValue`, `MaxValue` (`decimal`), `HisParameterId`.

There is no critical-low or critical-high column. A range whose text says “Critical Low” is still an ordinary row. Fresh migration stores the four decimals as `decimal(18,2)`.

API: `api/HisParameterRangeMaster`, including `ByParameter` and `NextRangeCode`.  
UI: `/his-parameter-ranges`.

Ranges belong to the parameter, not to the test–parameter mapping. Every test that reuses the parameter shares the same unit, method, and reference ranges.

### 4.5 Other parameter-shaped objects

These are not the Parameter Master:

| Type | Table | Role |
|---|---|---|
| `TestParameter` | `TestParameters` | Parameter names copied onto a request. Not a formula and not the result value. |
| `TestMappingMaster` | `TestMappingMaster` | Analyzer code mapping. See section 5. |
| `Parameter` | none | In-memory wrapper of a request parameter plus ranges. |

`SQL_Script/vwTestMaster.sql` reads an external database (`LIS_TESTMAST`). It is not a view over `dbo.HISTestMaster`.

---

## 5. Analyzer result-ingestion workflow

**Confirmed** from `LisTCPIPConsole`, `LIS.Com.Businesslogic`, `LisController`, and `ResultManager`.

### 5.1 Receive and parse

The console starts a TCP listener. Protocol `HL7` uses `TCPIPHL7Command`. Protocol `ASTM` uses `TCPIPASTMCommand`. Equipment types wired in `LisContext` are EMA200 (ASTM), Metis6000 (HL7), and ErbaH560 (HL7). Anything else throws `NotImplementedException`. Serial receive is not wired (`InitSerialCommand` throws).

`DXI800.json` under `web/Lis.Api/App_Data/Models/` is a code/description catalog used as a display-name fallback. It is not a parser and not the ingest map.

Each parser builds an in-memory `Result` and `LisContext.SaveTestResult` posts it to `api/lis` with an `accesskey` header. `LisController` is `[AllowAnonymous]` on the result post. `ResultsController` (`api/Results`) can also call `ResultManager.Add`. The console uses `api/lis`.

| Parser | Sample number | Parameter code | Value | Unit |
|---|---|---|---|---|
| `ErbaH560_TCPIPHL7Command` | OBR field 3 | OBX-3 component 2 | OBX-5 | OBX-6 |
| `Metis6000_TCPIPHL7Command` | OBR field 2 | whole OBX-3 | OBX-5 | OBX-6 |
| `EMA200_TCPIPASTMCommand` | O record | R field 2, component 4 | R field 3 | R field 4 |

Erba accepts only OBX type `NM` and a fixed code list. For `WBC`, `RET#`, `NRBC#`, `MON#`, `EOS#`, and `BAS#`, `GetParameterResult` multiplies the numeric field by 1000. Other Erba values, and all Metis and EMA200 values, are copied as strings. A non-numeric Erba count in that list becomes an empty string. This is the only calculation on the ingest path. It is hardcoded, not configured, and it does not use other parameters.

No raw HL7 or ASTM message is stored.

### 5.2 Code mapping and which request receives the result

`TestMappingMaster` (`LIS.DtoModel/Models/DTO/Mapping/TestMappingMaster.cs`): `HISParamCode`, `HISParamDescription`, `LISTestCode`, `LISTestCodeDescription`, `GroupName`, `SpecimenCode`, `SpecimenName`, `IsActive`, `EquipmentId`.

Admin UI: `/test-mappings`, title “Analyzer Parameter Mapping”, API `api/TestMappingMaster`. The older Angular folder `EquipmentParamMapping` does not call a working save. `EquipmentParamMappingManager.Get` / `Save` throw `NotImplementedException`.

On save, `ResultManager.SaveTestResult`:

1. Resolve `EquipmentMaster` by `identity.AccessKey`. No equipment → return 0.
2. `TestRequestDetailsManager.GetRequestDetails(sampleNo, equipmentId)` selects active `TestMappingMaster` rows for that equipment, joins `HISParameterMaster` on `HISParamCode` where `HISTestCode` is not null, and keeps requests on that sample whose `HISTestCode` is in that set and whose status is Sent To Equipment or Report Generated.
3. Build a dictionary of analyzer code → `HISParamCode` from **all** `TestMappingMaster` rows whose `LISTestCode` is in the message. The dictionary is not filtered by equipment. **Confirmed:** a duplicate `LISTestCode` makes `ToDictionary` throw, and the save fails.
4. Skip the request if any `TestResults` row already exists for that `TestRequestId`.
5. Insert the header and one detail per mapped line. Unmapped lines are dropped.
6. Set the request to Report Generated.

`GetRequestDetails` does **not** use `TestParameterMappingMaster`. A parameter that was linked to a test only through the mapping, with `HISParameterMaster.HISTestCode` left empty, will not route an analyzer message onto that test. Manual entry will still show it. **Confirmed** by comparing the two methods.

Order download (host query) does join `TestParameterMappingMaster`. That path tells the analyzer which codes to run. It does not calculate results. **Confirmed** as a separate query from result save; the order method was traced and not re-quoted line by line in this pass.

### 5.3 Storage, repeats, and origin

Analyzer and manual entry write the same `TestResults` / `TestResultDetails` entities.

| Question | Confirmed behavior |
|---|---|
| Multiple messages for one request | The first saved header wins. Later messages are skipped. No merge, no per-parameter update. |
| Two lines with the same code in one message | Two detail rows. No “latest in this message” step. |
| QC | `SaveControlResult` runs only when `LISTestCode` is null. The three parsers set `LISTestCode`, so patient results do not take that path. |
| Calculations | None, other than the Erba ×1000 list. |
| Can a technician edit an analyzer value later? | Yes, while `CanEditStatus` allows it. The editor loads `ParamValue` and does not care which path inserted it. |
| Can the editor add a parameter the analyzer did not send? | No. The load shows stored details only, and the update skips unknown detail ids. |

Origin is not stored per value.

| Field | Analyzer `SaveTestResult` | Manual `CreateManualResult` |
|---|---|---|
| `EquipmentId` | Equipment for the access key | First active equipment, or null |
| `CreatedBy` written by the manager | `"LIS"` | Current user |
| What is actually stored | `GenericUnitOfWork.SetActivityLog` overwrites `CreatedBy` with `ActivityMember` and `CreatedOn` with `DateTime.Now` on add | Same overwrite |

`LisController` is anonymous, so `ActivityMember` on an analyzer post is whatever the empty principal supplies. **Unverified** against a live request. **Confirmed:** the `"LIS"` assignment is not the final value if `SetActivityLog` runs on that add, and `EquipmentId` is not a manual-vs-analyzer flag because manual create also sets an equipment id.

There is no column for “analyzer calculated” versus “analyzer measured.” The LIS cannot see that distinction in the message handling that exists today. Erba, Metis, and EMA200 copy OBX/R values through. They do not mark a result as calculated.

### 5.4 Situations the current ingest already produces

| Situation | What the code does today |
|---|---|
| Analyzer sends every parameter, including a calculated one, in the first message | All mapped codes are stored as ordinary strings. Nothing is recomputed. |
| Analyzer sends only the measured parameters | Only those rows exist. The calculated parameter is absent from the editor. |
| Analyzer sends the calculated parameter and one input is missing | The calculated string is stored if that code is mapped. The missing input is simply absent. No validation that inputs exist. |
| A later analyzer message corrects a value | The message is skipped because a `TestResults` row already exists. |
| Technician types a missing parameter after ingest | The parameter is not on the screen, and update cannot insert it. |
| Technician edits a stored analyzer value | `ParamValue` is replaced. The note is appended. Technician Approved is demoted to Report Generated. Doctor Approved cannot be edited. |

---

## 6. Result persistence and verification lifecycle

### 6.1 Tables

**Confirmed** from the entity classes and migration `202607081220000_LabResultRestructure`.

`TestResults`: `Id`, `SampleNo`, `HISTestCode`, `LISTestCode`, `SpecimenCode`, `SpecimenName`, `ResultDate`, `SampleCollectionDate`, `SampleReceivedDate`, `AuthorizationDate`, `AuthorizedBy`, `ReviewDate`, `ReviewedBy`, `TechnicianNote`, `DoctorNote`, `CreatedBy`, `CreatedOn`, `PatientId`, `TestRequestId`, `EquipmentId` (nullable after the restructure).

`TestResultDetails`: `Id`, `LISParamCode`, `HISParamCode`, `ParamValue` (string), `ParamUnit` (string), `CreatedBy`, `CreatedOn`, `TestResultId`.

No precision, status, verification flag, source, modified-by, or formula snapshot on the detail row. The older `SQL_Script/TestResultDetails.sql` snapshot uses `LISParamValue varchar(100)`. The restructure renames that column to `ParamValue` and keeps the previous SQL type. **Unverified** what length a database that was created from the old script still has. The EF model uses an unbounded string.

`TestResultHist` and `TestResultDetailsHist` are classes (`TestResultsHist`, `TestResultDetailsHist`). No migration in this repo creates those tables. They are not `DbSet`s. No C# code constructs them. The result editor does not show `TechnicianNote`.

**Unverified:** a deployed database might still contain those history tables from an older script outside the migrations that were read.

### 6.2 Status and audit

Workflow status is `TestRequestDetails.ReportStatus`. The result header stores who reviewed and who authorized, plus free-text notes.

Confirmed audit writes:

- Parameter edit → HTML line on `TestResult.TechnicianNote`, plus `ILogger.LogInfo`.
- Technician approve/reject → `ReviewedBy`, `ReviewDate`, note appended to `TechnicianNote`.
- Doctor approve/reject → `AuthorizedBy`, `AuthorizationDate`, note appended to `DoctorNote`.

There is no per-parameter history row. A correction is visible only inside `TechnicianNote`, which the result screen does not render.

Editing any changed value while Technician Approved demotes the whole test to Report Generated. The demotion is not limited to the parameter that changed. Doctor Approved is immutable through this API, so a released result is not rewritten by the editor.

### 6.3 Persist a calculated value, or compute it when the report is built

This is the architectural fork. It is not decided by the current code, because the current code never calculates a parameter. The facts that constrain the choice are confirmed.

**What already happens**

- The value the technician, the doctor, and the report agree on is `ParamValue`.
- High/Low is the only derived mark, and it is computed on read. The result screen says it is not stored.
- Doctor approval freezes the editor. The report then reads the current stored strings. There is no separate published-report snapshot table in this path. **Inferred** from `GetTestRunDetails` selecting `ParamValue` and from the edit lock. If a value could still change after approval, the next print would show the new string. Today the edit API prevents that.
- Formula configuration, if added later on a master, can change. A report-time formula would change an already approved number when the master changes, unless the report also stored the formula version and the inputs. That storage does not exist.
- Verification is per test request, not per parameter. The doctor approves the set of stored strings.

**If the calculated string is stored like any other parameter**

- Approval, audit, reprint, and H/L keep working.
- An input correction can recalculate and write a new string while the test is still editable, and the existing demotion from Technician Approved still applies.
- An approved report stays stable when an administrator later edits the formula.
- The system must not overwrite an analyzer-supplied or user-overridden string by accident. That requires an origin the tables do not have.
- A stale calculated string is possible if an input changes and recalculation does not run.

**If the report calculates and does not store**

- The editor would still need to show the number before approval, so the calculation would exist twice or the approver would not see the printed value.
- Changing the formula, the decimal setting, or a shared input master would change historical prints.
- Blank, non-numeric, and divide-by-zero handling would move to print time, after the doctor has approved the inputs.
- Analyzer-supplied calculated values and LMS values would be even harder to tell apart, because the printed number might not be the stored number.

**Recommended, not implemented:** persist the display string in `ParamValue` at save time on the existing manual save. Do not calculate in `TestReportManager`. Keep H/L as a read-time flag. Stamp the detail with an origin and, if a later audit needs it, the expression text that produced the number. Recalculate only while `CanEditStatus` is true, and only for rows the precedence rules allow.

The product owner still has to confirm that recommendation. Section 14 lists the decision.

---

## 7. Report-generation dependencies

**Confirmed** from `TestReportManager` and `TestRequestDetailsManager.GetTestRunDetails`.

`GET api/Reports/TestReport` → `OperationalReportsController.GetTestReport` → `TestReportManager.GetDiagnosticTestReport`.

The method resolves the sale invoice, requires it not cancelled and `PaymentStatus == Paid` (**confirmed in that method during this trace**), loads the related test requests, and requires each included request to be Doctor Approved and to have a result with at least one detail.

`GetTestRunDetails` reads `LISParamCode`, `ParamValue`, and `ParamUnit` from `TestResultDetails`. It does not select the stored `HISParamCode` column for the print row. It resolves the display name afterward from analyzer mapping, then parameter master, then the test–parameter mapping, then the equipment JSON catalog.

`MapParameter` copies `ParamValue` onto the report DTO. `ApplyReferenceRange` calls `TestResultRangeEvaluator.Apply` and sets reference text, flag, and `IsAbnormal`. `DeclarativeReportRenderer` prints those fields. It does not recompute them. `ReportTemplate` is layout only.

Print does not run a clinical formula. Editing a stored value does not regenerate a stored report and does not send a notification from `TestResultEditManager`. The next authorized print reads the current `ParamValue` and recomputes H/L.

Parameter order on the report uses `TestParameterMappingMaster.Sequence` when a lookup can be built (`BuildParameterSequenceLookup`). Section headers use `TestMappingMaster.GroupName` when a test has two or more groups (`ApplyParameterSectionNames`).

Secure download (`NotificationSecureDownloadManager`) calls the same `GetDiagnosticTestReport`. It is not a second calculator.

---

## 8. Units, precision, validation, and audit

### 8.1 Units

**Confirmed.** `HISParamUnit` and `TestResultDetails.ParamUnit` are strings. The unit master is a name list. There is no foreign key, no UCUM or other coded unit, and no conversion factor anywhere in the result path.

On manual create, the unit written on the detail is the parameter’s `HISParamUnit` at save time. On later edits, only `ParamValue` changes. The stored unit is not refreshed from the master. Analyzer ingest stores the unit from the message (`ParamUnit`), and the editor shows that stored unit when it is non-blank.

**Inferred.** A formula that mixes mg/dL and g/dL would silently subtract or divide the raw numbers. The application cannot detect that today.

### 8.2 Precision

**Confirmed.** There is no decimal-place field on the parameter, the mapping, or the result. `ParamValue` is text. Range bounds are `decimal` (migration `decimal(18,2)`). `TestResultRangeEvaluator.FormatDecimal` formats a bound as an integer when it has no fraction, otherwise `0.##`. That formatting is for the reference text, not for result values.

`TryParseResult` strips commas and parses with invariant culture, then current culture. The client uses `parseFloat` only for the on-screen flag.

### 8.3 Validation that exists

| Rule | Where | Effect on save |
|---|---|---|
| At least one non-blank value | Client and `CreateManualResult` | Blocks the save |
| Blank update of an existing row | `Save` | Throws |
| Unknown parameter code on create | `CreateManualResult` | Throws |
| Duplicate parameter code or description | `HisParameterMasterManager` | Blocks master save |
| Duplicate active test–parameter pair | `TestParameterMappingCrudManager` | Blocks mapping save |
| Sequence ≥ 1 | Mapping manager | Blocks mapping save |
| Gender / age / min / max | `TestResultRangeEvaluator` | Does not block. Sets H/L when numeric and a bound is > 0 |
| Status lock | `CanEditStatus` | Blocks edit after doctor approval and after rejection |

Out-of-range numbers are saved. There is no critical-range block. There is no per-parameter “verified” state. All parameters of a test share the request status.

### 8.4 Audit

Confirmed and limited to the notes and logger line in section 6.2. `TestResultDetailsHist` is not part of the running model in this repository.

### 8.5 Authorization already in place

No new role is required, and none should be added.

| Action | Existing gate |
|---|---|
| Open and save results | `Reports` or `Samples`: CanAdd, CanEdit, or CanAuthorize on `PUT api/TestResultEdit` |
| Technician approve / reject | `Reports`: CanAuthorize or CanReject on `POST api/Sample` |
| Doctor approve / reject | `DoctorsApprovals`: CanAuthorize or CanReject on `PUT api/Sample` |
| Test, parameter, mapping masters | Existing master module permissions (`MASTER_TESTMASTER`, `MASTER_PARAMETER`, `MASTER_TEST_PARAM_MAPPING`, `MASTER_PARAMETER_RANGE`) |

Menu keys seen for the working board include `WORKING_BOARD_LAB_RESULT_EDIT`, `WORKING_BOARD_TECHNICIAN_APPROVAL`, and `WORKING_BOARD_DOCTOR_APPROVAL`. Seed scripts grant a role named Technician, not “Lab Technician.” **Unverified** what a given production role row contains; that depends on data, not on this source.

A technician who can save can still change Report Generated and Technician Approved results. The latter returns to Report Generated. Nobody can change Doctor Approved results through this API, including Administrator.

---

## 9. Gaps that prevent calculated parameters

Each gap is **confirmed** unless noted.

1. **No formula model.** Nothing on the parameter, the mapping, or the range describes an expression, its inputs, or a calculated-versus-measured flag.
2. **No numeric type.** Every result is text. Qualitative and numeric values share one control and one column. A calculator must decide what “numeric” means at runtime by parsing, and must refuse when parsing fails.
3. **No decimal places and no rounding mode.**
4. **No unit identity or conversion.**
5. **The editor drops parameters that have no stored row** once any details exist (`BuildParameters` iterates details only).
6. **The update save cannot insert a row** (unknown `DetailId` is skipped). Create refuses to run when details already exist.
7. **The client omits blanks**, and the server rejects an empty update. A calculated value that becomes invalid cannot be cleared through the current contract.
8. **No value origin.** `EquipmentId` and `CreatedBy` do not distinguish analyzer, manual, and calculated, and they are header-level or overwritten.
9. **Analyzer ingest does not update.** A second message is discarded. A calculated code that arrives later never lands. A corrected measured value never replaces the first one.
10. **Analyzer routing ignores test–parameter mapping** and uses legacy `HISTestCode` on the parameter. Parameters created from the current Parameter Master screen do not set that legacy link.
11. **Analyzer code lookup is global.** Duplicate `LISTestCode` values across equipment fail the whole save.
12. **Reports and approval trust `ParamValue` only.** Any calculation that exists only at print time would bypass the value the doctor approved.
13. **Audit cannot record a system calculation as a distinct event** except by appending more HTML to `TechnicianNote`. History tables are unused.
14. **Shared parameter identity.** Unit and reference range are global. A formula that differs by test would still print the same range unless ranges are later made test-specific. That range change is out of scope here; it is a constraint on where the formula should live.
15. **Seed data does not close the gap.** `LRE-LDL` is stored with method `Calculated`. There is no expression beside it.

---

## 10. Comparison of configuration approaches

All three options assume the calculated display string is stored on `TestResultDetails` (section 6.3). None of them exist in the code.

### Option A — Formula on Parameter Master

Add measured-versus-calculated, the expression, and the input parameter ids to `HISParameterMaster`.

| Criterion | Assessment |
|---|---|
| Fit to the data model | The parameter is already the clinical definition: name, unit, method, ranges. A formula sits naturally beside the unit. |
| Reuse across tests | One parameter row is reused through `TestParameterMappingMaster`. One formula would apply to every test that maps it. Code and description are globally unique, so a second formula means a second parameter, with a different code and description. |
| Administrator effort | One screen the lab already uses (`/his-parameters`). Easy when the laboratory has one formula for that parameter. |
| Analyzer compatibility | Weak fit for “this test’s analyzer sends the value, that test’s does not” unless a second flag on the mapping still says whether to run the formula. The formula alone cannot express that. |
| Dependencies | Inputs are other global parameters. The result screen only has the parameters mapped to the current test. A formula can name an input that is not on that test. |
| History | Safe if the number is stored. Changing the parameter later must not rewrite approved rows. |
| Migration | New nullable columns on `HISParameterMaster`. Existing rows stay measured. |
| Maintainability | Smallest schema. Awkward as soon as two tests need different expressions for the same code, which the mapping model otherwise allows. |

### Option B — Formula on the test–parameter mapping

Add the expression to `TestParameterMappingMaster`, the row that already holds `Sequence` and `IsActive`.

| Criterion | Assessment |
|---|---|
| Fit to the data model | This is the row result entry already uses to decide which parameters appear and in what order (`ResolveParametersForTest`). |
| Reuse across tests | The same parameter can be measured on one test and calculated on another, or calculated with a different expression. Unit and range stay shared. That split matches the current masters, and it is also the risk: a different formula still uses the same reference range. |
| Administrator effort | The lab already opens `/test-parameters` to attach a parameter to a test. The formula is entered there. A parameter used on ten tests is configured ten times if each mapping carries a copy of the expression. |
| Analyzer compatibility | The mapping can say “on this test, calculate when absent” without changing the parameter’s identity. Analyzer code mapping (`TestMappingMaster`) stays untouched. |
| Dependencies | Inputs can be required to be other parameters mapped to the same test. That matches one `TestResults` header per test request. Cycle checks are per test, which is the real graph. |
| History | Same as A if the value is stored. A formula edit on one test does not affect other tests. |
| Migration | New nullable columns on `TestParameterMappingMaster`, same pattern as the Sequence migration. Existing mappings stay measured. |
| Maintainability | One extra concept on a screen that already exists. Copied expressions can drift until a later phase extracts a shared rule. |

### Option C — Separate calculation-rule master

A rule row holds the expression. The mapping, or the parameter, points at the rule.

| Criterion | Assessment |
|---|---|
| Fit to the data model | New table, new API, new master screen. The codebase has a generic master form, so the screen is possible, but nothing in the result path is a rule engine today. |
| Reuse across tests | Best of the three when many tests must share one expression and change together. |
| Administrator effort | Highest. The user maintains a rule, then selects it on a mapping or parameter. Easy to leave a parameter pointing at a stale rule. |
| Analyzer compatibility | Same as B if the mapping chooses the rule and the precedence. The rule master itself does not know about analyzers. |
| Dependencies | A reusable rule still has to be validated against each test’s parameter set. The extra table does not remove that check. |
| History | Best place to put a rule version number, which can be copied onto the result detail when the value is saved. |
| Migration | New table plus a nullable foreign key. Larger than A or B for a first release. |
| Maintainability | Justified after the same expression is copied often enough to be a problem. Not justified by any current master. |

### Recommendation

**Option B for the first release.** The execution context is the test: one request, one result header, one ordered parameter list. That list is the mapping. Putting the formula on the parameter (A) applies it to every test that reuses the parameter, including a test whose analyzer already sends the value. Putting it on a new rule master (C) adds an object the result workflow does not have, before the laboratory has shown that one expression must be shared and versioned across many tests.

Keep unit, method, and reference range on `HISParameterMaster`. Those are already global. Do not split them in this work.

If the product owner confirms that a given parameter always has one formula in this laboratory, Option A is the smaller screen change. The analyzer “sometimes sent, sometimes not” case can still be handled at runtime by origin and precedence, without a per-test formula. That confirmation is open (section 14). The recommendation stays B until that confirmation, because B is the only option that matches both parameter reuse and per-test analyzer behavior without a second parameter code.

---

## 11. Recommended architecture

**Recommended.** Not implemented.

### 11.1 Where it runs

Inside `TestResultEditManager.CreateManualResult` and `TestResultEditManager.Save`, called by the existing `PUT api/TestResultEdit`. The Angular screen stays `EditTestResultsComponent`.

Do not calculate in `ResultManager.SaveTestResult` in Phase 1. Do not calculate in `TestReportManager`.

`GetBySampleNo` must return every active mapped parameter for the test, not only stored details. Parameters with no row yet come back with `DetailId = 0` and an empty or calculated value. `Save` must insert those rows when a value is produced. That is a change to the existing load and save, not a new screen.

### 11.2 What is configured

On `TestParameterMappingMaster`, for one test:

- This mapping is measured or calculated.
- A constrained expression: parameter references, numeric constants, `+`, `-`, `*`, `/`, and parentheses.
- Display decimal places, entered by the laboratory. No default clinical scale.
- Optional precedence (section 11.4), once the product owner chooses it.

The expression is evaluated with `decimal`, not with a general scripting host. Inputs must be parameter ids that have an active mapping on the **same** `HisTestId`. The server checks that when the mapping is saved.

Dependency order is a topological sort of calculated mappings on that test. `Sequence` remains display order. It is not the calculation order, because a displayed row can depend on a row below it (A/G Ratio can sit above or below Globulin).

Cycles are rejected when the mapping is saved. If a cycle is still present at runtime, calculate nothing for the cycle and do not write a number.

A calculated parameter may depend on another calculated parameter of the same test. It may not depend on a parameter of a different test request. Cross-test inputs do not exist in the current result model.

### 11.3 What is stored

Write the rounded display string to `ParamValue`, using the mapping’s display scale and a rounding mode the product owner still has to name. Calculate the graph from the measured inputs in that save, using full `decimal` intermediates, then round each output for storage. Do not round an intermediate and then feed the rounded string into the next formula. That avoids A/G Ratio being a ratio of an already rounded Globulin.

Also store, on the detail row:

- Origin: analyzer, manual entry, LMS-calculated, or manual override.
- The expression text used, so a later formula edit does not change the meaning of an old row and an auditor can see what ran.

Until those columns exist, the system cannot implement a safe precedence rule. `EquipmentId` must not be reused as a substitute.

H/L continues to be computed by `TestResultRangeEvaluator` from the stored string. No new flag column.

### 11.4 Analyzer versus LMS

**Not decided.** The implementation should make the following policies possible. The product owner picks the default.

| Policy | Behavior | Risk |
|---|---|---|
| Fill blanks only | If a non-empty `ParamValue` already exists, leave it. Calculate only when the calculated parameter has no stored value. | A wrong analyzer number is kept. Changing an input does not refresh an analyzer-calculated parameter. |
| Always calculate | LMS overwrites the calculated parameter whenever inputs are valid. | Overwrites a valid analyzer result and a technician’s correction. |
| Per mapping | Each mapping says Fill blanks, Always calculate, or Never calculate. | More administration. Matches Option B. |
| Origin lock | Recalculate only rows whose origin is LMS-calculated. Never replace Analyzer or Manual override unless the user takes an explicit action. | Requires the new origin column. A first-time analyzer value and a typed override stay stable. Input edits refresh LMS values and pass through the existing approval reset. |

**Suggested default, still a decision:** origin lock, with Fill blanks for any existing row whose origin is unknown (every row saved before the column exists). Phase 1 can ship Fill blanks for unknown and analyzer rows, and recalculation only for rows this feature itself wrote.

How the six situations behave under that suggestion:

1. Analyzer sends every parameter, including Globulin. Globulin is stored by ingest. LMS does not replace it.
2. Analyzer sends Total Protein and Albumin only. The editor shows Globulin because the load includes unstored mappings. Save inserts an LMS value when both inputs parse.
3. Analyzer sends Globulin and an input is missing. Globulin stays as stored. LMS does not clear it under the suggested default. Whether a missing input should flag that analyzer value is a product decision.
4. A later analyzer message “corrects” a result. Today that message is discarded. Correction is a manual edit on the existing screen. Do not change ingest in Phase 1.
5. The technician enters a missing measured parameter and saves. LMS fills calculated parameters that are still empty and whose inputs are now numeric.
6. An authorized user edits the calculated cell. That save sets origin to manual override, writes the usual `TechnicianNote` line, and later input edits do not overwrite it until the user clears the override.

### 11.5 Missing and invalid inputs

**Recommended behavior.** Do not store a fabricated number. Do not treat blank as zero.

| Condition | Behavior |
|---|---|
| One or more inputs missing | Leave the calculated `ParamValue` empty. Show a reason on that row. If this feature previously wrote an LMS value, clear it while the test is editable, and audit the clear. |
| Input does not parse as a decimal | Same as missing. Do not calculate. |
| Input outside its reference range | Still calculate. The current product saves out-of-range measured values and only flags them. The calculated row then receives its own H/L from the existing evaluator. |
| Denominator zero | Leave empty. Show a divide-by-zero reason. Do not store infinity or zero. |
| Input not verified | Not applicable. Verification is per test, not per parameter. Calculation runs at entry time, before technician approval. The doctor approves the stored calculated string with the rest of the test. |
| Input changed later | Recalculate LMS-origin rows in the same save, in dependency order. If the status was Technician Approved, keep `ApplyApprovalReset`. If the status was Doctor Approved, do nothing. |

The current API cannot clear a value (blank updates throw, and the client does not send blanks). The clear behavior above is a proposed exception for LMS-origin rows only.

### 11.6 Units and precision

**Recommended.**

- Do not convert units in Phase 1. Do not invent conversion factors.
- Do not block a measured-result save because two unit strings differ.
- At mapping-save time, the screen may show the unit strings of the inputs next to the calculated parameter’s unit so a person can see they differ. Whether that warning becomes a hard block is a product decision. Default recommendation: warning only.
- Display scale is configuration on the mapping, entered by the laboratory.
- Calculation uses `decimal` intermediates wider than the display scale, then rounds once for `ParamValue`.
- Rounding mode is an unresolved product decision. Do not pick a clinical convention in code.

### 11.7 Authorization and audit

Use the existing save permission. The server adds or updates calculated rows inside the same `Save` call. No new role.

An override is an edit of `ParamValue` by someone who can already save. It is audited with the existing note line, plus the origin change.

Doctor Approved remains immutable. Rejected statuses remain immutable.

---

## 12. Phase 1 and later phases

### Phase 1 — Manual entry, arithmetic, same test

In scope:

- Option B configuration on the existing test–parameter mapping screen.
- Expression: add, subtract, multiply, divide, parentheses, numeric constants, references to parameters on the same test.
- Ratios and percentages are that same expression. A percentage is a multiply or divide by a constant the laboratory enters. No separate percentage engine and no built-in clinical percent formula.
- Calculated parameters that depend on other calculated parameters of the same test.
- Cycle rejection when the mapping is saved.
- Persist the display string on `TestResultDetails`.
- Extend the existing get/save so unstored mapped parameters stay visible and new detail rows can be inserted.
- Fill a calculated parameter only when it has no stored value (safe default until precedence is confirmed).
- Missing, non-numeric, and divide-by-zero leave the calculated value empty and return a reason to the existing screen.
- Audit through the existing `TechnicianNote` line when a calculated value is written or changed.
- Display decimal places, laboratory-entered.
- No analyzer parser changes. After ingest, the technician opens the same screen. Measured analyzer values stay. Empty calculated parameters can be filled on save.

Out of scope for Phase 1:

- Conditional expressions.
- Unit conversion or a hard unit-compatibility block.
- Calculating inside `ResultManager` or the TCP parsers.
- Merging a second analyzer message.
- A new result-entry screen, a new role, or a rule-master screen.
- Rewriting historical results.
- Critical ranges. They do not exist as data.

### Phase 2 — Origin and recalculation

- Origin column enforced for new writes, including analyzer ingest stamping “analyzer” without interpreting the message as measured versus calculated.
- Recalculate LMS-origin rows when an input changes.
- Manual override lock.
- Explicit clear of an LMS value when inputs become invalid.
- Product-owner precedence made configurable per mapping if they reject a single global rule.

Still no parser redesign. A second analyzer transmission remains “ignored,” unless the product owner opens that as its own change. Today it is a separate defect from calculated parameters: corrections never replace the first result.

### Phase 3 — Only if a real requirement appears

- Conditional calculations. Nothing in the current result model branches the value on gender, age, or a coded result. Age and gender already select the reference range. Do not move that into the formula.
- Shared rule master (Option C) if copied expressions become an administration problem. Result storage stays the same.
- Formula version id on the detail, if the expression snapshot from Phase 1 is not enough.
- Unit-compatibility rules, still without invented conversion factors.
- Per-test reference ranges, only if a per-test formula must not share the parameter’s current range. That is a larger master change and should not be folded into Phase 1.

---

## 13. Proposed database, API, and UI changes

**All of this section is proposal.** Nothing here is implemented.

### 13.1 Database

`TestParameterMappingMaster` (new nullable columns so existing rows stay measured):

| Column | Purpose |
|---|---|
| `IsCalculated` | Bit, default 0 |
| `FormulaExpression` | Constrained expression text. Null when not calculated |
| `DisplayDecimalPlaces` | Int, null until the laboratory sets it |
| `CalculationPrecedence` | Optional. Omit until section 14 is decided. Suggested values: FillIfBlank, Always, Never |

`TestResultDetails` (new nullable columns; existing rows remain unknown origin):

| Column | Purpose |
|---|---|
| `ResultOrigin` | Analyzer, Manual, LmsCalculated, ManualOverride. Null = unknown (current rows) |
| `FormulaSnapshot` | Expression text used when an LMS value was written. Null for measured values |

Do not create `TestResultsHist` / `TestResultDetailsHist` as part of this work unless a separate audit project wires them. They are unused.

Do not add a data-type column in Phase 1. Parsing the string is enough for arithmetic. A data type would change every parameter and every control, which this feature does not require.

### 13.2 API

Existing endpoints, extended:

| Endpoint | Proposal |
|---|---|
| `GET/POST api/TestParameterMappingMaster` | Accept and validate the new mapping fields. Reject cycles and inputs that are not mapped to the same test. Reject a calculated mapping with an empty expression. |
| `GET api/TestResultEdit/{sampleNo}` | Include active mapped parameters that have no detail row. Add a read-only calculation state and reason (empty, calculated, blocked) on `TestResultEditParameterDto`. |
| `PUT api/TestResultEdit` | After applying posted measured edits, evaluate the test’s calculated mappings and insert or update allowed detail rows. Return the reasons for anything left blank. Permit clearing an LMS-origin value when the expression cannot run. Do not clear analyzer, manual, or override values. |

No new result-entry route.

Analyzer `POST api/lis` is unchanged in Phase 1. Phase 2 may set `ResultOrigin = Analyzer` on insert. It should not start calculating in the same change as the parser.

### 13.3 UI

| Screen | Proposal |
|---|---|
| `/test-parameters` create and edit | Measured versus calculated, expression, display decimal places, and the unit text of each referenced parameter so the administrator can see mismatches. Validation errors for cycles, missing inputs, and divide-by-constant zero if the constant is written into the expression. |
| `edit-test-results` | Same grid. Calculated rows show the value the server last stored or the reason it is blank. Phase 1 can leave the input editable so an authorized user can override, which is the same permission as editing any other value. Auto-filled rows should be visually distinct so a technician does not think they typed them. |
| Parameter Master, Test Master, report templates, approval screens | No change required for Phase 1 if the value is stored in `ParamValue`. Approval screens already print `ParamValue`. |

Do not add a result-entry page. Do not add a role.

---

## 14. Risks, edge cases, and unresolved decisions

### 14.1 Risks in the current code that this feature will hit

| Risk | Why it matters |
|---|---|
| First analyzer message wins | A calculated parameter sent in a later message never arrives. LMS may then fill it from inputs and disagree with the analyzer the laboratory thought it had trusted. |
| Duplicate analyzer `LISTestCode` throws | Ingest of a whole message fails. Unrelated to formulas, but it blocks the measured inputs the formula needs. |
| Analyzer routing uses legacy `HISTestCode` | A parameter linked only by `TestParameterMappingMaster` may never receive analyzer results, while the manual screen still shows it. |
| Manual create stamps the first active equipment | Any future report or rule that treats `EquipmentId` as “came from the analyzer” is wrong for manual results. |
| `CreatedBy = "LIS"` is overwritten | Cannot be used as the analyzer marker. |
| Soft-deleted mapping versus unique index | Re-adding a test–parameter pair after deactivate may fail at the database. Formula configuration would use that same save. **Inferred.** |
| Client and server H/L differ | A calculated negative number, or a reference text with a hyphen, can flag incorrectly until reload. Existing behavior. A bound of 0 is ignored, so a calculated value is not flagged against a zero limit. |
| Partial save hides empty parameters | Confirmed today. Phase 1 must stop doing that for mapped parameters or calculated rows will vanish. |
| Two detail rows for one analyzer code | Possible inside one message. A formula that looks up “the” input by code is ambiguous. **Recommended:** if more than one stored row matches an input code, do not calculate. |
| Global unit and range | A per-test formula still prints the parameter’s single reference range. |
| No live database check | Column nullability and string lengths on an upgraded database may differ from the EF model. See section 15. |

### 14.2 Edge cases the calculator must define

- Leading or trailing spaces, comma thousands separators. The range parser already strips commas. The calculator should use the same parse helper (`TestResultRangeEvaluator`’s parse is private today).
- A result such as `<0.1` or `Positive`. Non-numeric. Do not calculate. Do not strip the qualifier and use 0.1 unless the product owner says to. **Recommended:** do not strip.
- Negative intermediates. Allowed if the arithmetic produces them. Do not block.
- Very large `decimal` results. Fail the calculation and leave the target blank rather than write an overflow string.
- The calculated parameter is also posted by the client because the user typed in it. That is an override, not an input to itself.
- Recalculation when only an unrelated parameter on the same test changed. Still run the graph; write only when the display string changes, so the approval reset and the audit line follow the existing “no changes” path.
- Doctor Approved. Do not recalculate.
- Formula edited after results exist. Old `ParamValue` and `FormulaSnapshot` stay. New saves use the new expression. Do not backfill.
- Deactivated mapping. Stop calculating it. Do not delete historical details.

### 14.3 Unresolved product-owner decisions

These block a safe implementation. They are not answered by the code.

1. **Where the formula lives.** Recommended: test–parameter mapping (Option B). Confirm, or confirm that each parameter has exactly one formula in this laboratory (Option A).
2. **Persist or print-time.** Recommended: persist in `ParamValue`. Confirm that approved reports must not change when a formula is edited later.
3. **Precedence when both the analyzer and the LMS can supply a value.** Suggested default: do not replace a non-empty unknown or analyzer value; recalculate only LMS-origin values; a typed edit becomes an override. Confirm or replace.
4. **Whether a technician may type over a calculated value,** and whether a later input change may replace that typed value.
5. **Whether an analyzer value should be cleared or flagged** when one of its usual inputs is missing. Suggested default: leave the analyzer value.
6. **Display decimal places and rounding mode** for each calculated mapping. The laboratory must supply these. No clinical default will be coded.
7. **Whether differing unit strings block mapping save** or only warn. Suggested default: warn only. No conversion in Phase 1.
8. **Whether out-of-range inputs still calculate.** Suggested default: yes, consistent with today’s save rules.
9. **Whether `<0.1` style results are numeric.** Suggested default: no.
10. **Phase 1 boundary for analyzer-connected tests.** Recommended: do not calculate during ingest; fill blanks when the technician saves on the existing screen. Confirm that a sample is allowed to sit in Report Generated with measured analyzer values and an empty calculated parameter until someone opens it.
11. **Whether a second analyzer message should ever update the first result.** Out of scope for this framework, but it decides situation 4 (analyzer correction). Today the second message is discarded.

---

## 15. Files, types, endpoints, and database objects inspected

### 15.1 Database objects

| Object | In this repository |
|---|---|
| `HISTestMaster` | Entity `HisTestMaster` |
| `HISParameterMaster` | Entity `HISParameterMaster`. `Comments` added in `202607190610000_ParameterMasterComments` |
| `HISParameterRangMaster` | Entity `HISParameterRangMaster` |
| `TestParameterMappingMaster` | Created in `202607081220000_LabResultRestructure`. `Sequence` in `202607190636000_TestParameterMappingSequence`. Unique index `UX_TestParameterMappingMaster_Test_Param` |
| `UnitMaster`, `MethodMaster` | Lookup names copied onto the parameter as strings |
| `TestMappingMaster` | Analyzer parameter mapping |
| `TestParameters` | Request-level parameter list, not results |
| `TestRequestDetails` | `ReportStatus` |
| `TestResults`, `TestResultDetails` | Shared by analyzer and manual entry. `ParamValue` / `ParamUnit` / `HISParamCode` from the lab-result restructure |
| `TestResultsHist`, `TestResultDetailsHist` | Classes only. Not in `ApplicationDBContext`. No migration found |
| `EquipmentMaster` | `AccessKey` identifies the analyzer on `api/lis` |
| `SaleInvoice` / `SaleInvoiceDetail` | Report gate and link to the test request |

`Scripts/_db_analysis/columns.txt` does not list `HISParameterMaster.Comments` or `TestParameterMappingMaster.Sequence`. **Unverified** against a live database. Treat the later migrations as the source for those columns, not that snapshot. String lengths on databases created from `SQL_Script/TestResultDetails.sql` were not measured.

### 15.2 Domain and API

| Item | Path |
|---|---|
| `HisTestMaster` | `LIS.DtoModel/Models/DTO/HIS/HisTestMaster.cs` |
| `HISParameterMaster` | `LIS.DtoModel/Models/DTO/HIS/HISParameterMaster.cs` |
| `HISParameterRangMaster` | `LIS.DtoModel/Models/DTO/HIS/HISParameterRangMaster.cs` |
| `TestParameterMappingMaster` | `LIS.DtoModel/Models/DTO/Mapping/TestParameterMappingMaster.cs` |
| `TestMappingMaster` | `LIS.DtoModel/Models/DTO/Mapping/TestMappingMaster.cs` |
| `TestResult`, `TestResultDetails` | `LIS.DtoModel/Models/DTO/Outflow/` |
| `TestResultDetailsHist` | `LIS.DtoModel/Models/DTO/Outflow/TestResultDetailsHist.cs` |
| `ReportStatusType` | `LIS.DtoModel/Models/DTOEnums.cs` |
| Result-edit DTOs | `LIS.DtoModel/Models/TestResultEdit/TestResultEditDtos.cs` |
| `HISTestMasterManager` | `LIS.Businesslogic/HISTestMasterManager.cs` |
| `HisParameterMasterManager`, `TestParameterMappingCrudManager` | `LIS.Businesslogic/SetupDomainManagers.cs` |
| `TestResultEditManager` | `LIS.Businesslogic/TestResultEditManager.cs` — `GetBySampleNo`, `Save`, `CreateManualResult`, `ResolveParametersForTest`, `BuildParameters`, `BuildScaffoldParameters`, `CanEditStatus`, `ApplyApprovalReset` |
| `TestResultRangeEvaluator.Apply` | `LIS.Businesslogic/TestResultRangeEvaluator.cs` |
| `ResultManager.SaveTestResult` | `LIS.Businesslogic/ResultManager.cs` |
| `TestRequestDetailsManager` | `GetRequestDetails`, `TechnicianReview`, `DoctorReview`, `ReviewProcess`, `ValidateStatusTransition`, `GetTestRunDetails`, `UpdateTestResulDetails` |
| `TestReportManager` | `GetDiagnosticTestReport`, `MapParameter`, `ApplyReferenceRange` |
| `GenericUnitOfWork.SetActivityLog` | `LIS.DataModel/Repo/GenericUnitOfWork.cs` |
| `HisTestController` | `api/HisTest` |
| `HisParameterMasterController`, `TestParameterMappingMasterController`, `TestMappingMasterController` | `web/Lis.Api/Controllers/Api/SetupDomainControllers.cs` |
| `TestResultEditController` | `web/Lis.Api/Controllers/Api/TestResultEditController.cs` — `GET search`, `GET {sampleNo}`, `PUT` |
| `SampleController` | `POST` technician review, `PUT` doctor review |
| `LisController` | `POST api/lis` anonymous result ingest |
| `ModulePermissionType` | `web/Lis.Api/Providers/QAuthorize.cs` |

### 15.3 Analyzer

| Item | Path |
|---|---|
| TCP host | `LisTCPIPConsole/Home.cs` |
| HL7 / ASTM bases | `LIS.Com.Businesslogic/TCPIPHL7Command.cs`, `TCPIPASTMCommand.cs` |
| Erba, including ×1000 | `LIS.Com.Businesslogic/ErbaH560_TCPIPHL7Command.cs` — `GetParameterResult` |
| Metis | `LIS.Com.Businesslogic/Metis6000_TCPIPHL7Command.cs` |
| EMA200 | `LIS.Com.Businesslogic/EMA200_TCPIPASTMCommand.cs` |
| Display catalog, not a parser | `web/Lis.Api/App_Data/Models/DXI800.json` |

### 15.4 Angular

| Item | Path |
|---|---|
| Routes | `web/Lis.Web/src/app/app.routing.ts` |
| Result screen | `web/Lis.Web/src/app/LIS/samples/edit-test-results/edit-test-results.component.ts` and `.html` — `save`, `onValueChange`, `recalcFlag`, `onParameterEnterKey` |
| Client API | `web/Lis.Web/src/app/_services/test-result-edit.service.ts` |
| Test Master UI | `web/Lis.Web/src/app/LIS/testMaster/` |
| Parameter, mapping, range UI | Generic master list/form; schemas for `hisParameter` and `testParameter` |
| Analyzer mapping UI | `/test-mappings` |

### 15.5 Tests and scripts that document current behavior

| Item | What it locks in |
|---|---|
| `LIS.Masters.Tests/Workflows/TestResultEditManagerTests.cs` | Save, manual create, scaffold when a shell has no details, block when Doctor Approved |
| `LIS.Masters.Tests/Reports/TestResultRangeEvaluatorTests.cs` | H/L rules |
| `web/Lis.Web/src/app/LIS/samples/edit-test-results/edit-test-results.component.spec.ts` | Enter-key focus |
| `Scripts/SeedLabResultEntryData.sql` | Method text `Calculated` on `LRE-LDL`, not a formula |
| `LIS.DataModel/Migrations/202607081220000_LabResultRestructure.cs` | Mapping table, nullable `HisTestId`, `ParamValue` rename |
| `LIS.DataModel/Migrations/202607190636000_TestParameterMappingSequence.cs` | `Sequence` |

### 15.6 Explicitly not found

No class, column, or UI control implements a configurable laboratory formula. Commission calculation (`CommissionReportService`) is unrelated. The Erba ×1000 list is the only result arithmetic in the ingest path.

---

## Status of this review

Source was read from the workspace. The application was not run, and a database was not queried. Where a snapshot script and a later migration disagree, the migration is the newer repository fact, and the live column is **unverified**.
