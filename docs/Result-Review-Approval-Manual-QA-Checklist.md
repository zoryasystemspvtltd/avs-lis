# Result Review & Approval — Manual QA Checklist

Manual browser acceptance was not executed as part of implementation. The testing team should complete this checklist on `ZoryaLMS_ResultReview_QA`. Setup is in `docs/Result-Review-Approval-QA-Database-Setup.md`.

Use synthetic patients and samples only. Do not point this pass at operational `ZoryaLMS`. Do not deploy.

| QA role | Account |
|---|---|
| Administrator | `qa.admin` |
| Technician | `qa.tech` |
| Doctor | `qa.doctor` |

Confirm mock notification providers before doctor approval of a paid order. Use two browser sessions for MQ-025 to MQ-031.

| Scenario ID | Requirement | Preconditions | Test data | Steps | Expected result | Actual result | Pass/Fail | Defect |
|---|---|---|---|---|---|---|---|---|
| MQ-001 | FR-001, FR-002 | User granted Result Review menu | None | Open Working Board | Result Review & Approval is visible. Existing menus remain | | | |
| MQ-002 | FR-003, FR-029 | Role without the new permission | None | Open Role Edit and the new route | Menu can be granted. Unauthorized user cannot open the screen | | | |
| MQ-003 | FR-004, FR-006 | Technician with Reports authorize | Pending Report Generated sample with results | Open the new menu | Technician Approval mode lists the same pending work as Technician Approval | | | |
| MQ-004 | FR-007 | Doctor with DoctorsApprovals authorize | Technician Approved sample with ReviewedBy | Open the new menu | Doctor Approval mode lists the same pending work as Doctor Approval | | | |
| MQ-005 | FR-008 to FR-010 | Several pending barcodes | At least three barcodes | Select two checkboxes | Selected count is 2. Active barcode can differ from selection | | | |
| MQ-006 | FR-011 | Pending barcode with two tests | Synthetic barcode | Open the barcode | Patient, sample, tests, units, ranges, and flags display | | | |
| MQ-007 | FR-012, FR-017 | Technician mode | Editable measured parameter | Change a measured value and Save | Value saves through existing edit rules | | | |
| MQ-008 | FR-013 | Doctor mode | Pending doctor barcode | Attempt to edit a result | Fields are read-only. Save is absent | | | |
| MQ-009 | FR-014, FR-015 | Test with a calculated parameter | Configured formula | Change a measured input | Calculated value refreshes and cannot be typed | | | |
| MQ-010 | FR-016 | Analyzer discrepancy present | Sample with mismatch | Open the barcode | Red discrepancy mark and expected calculated value display | | | |
| MQ-011 | FR-018 | Technician mode | One pending barcode | Approve | Eligible tests become Technician Approved | | | |
| MQ-012 | FR-019 | Technician mode | Two pending barcodes | Approve All Selected | Both barcodes approve. Pending list refreshes | | | |
| MQ-013 | FR-020 | Doctor mode | One pending barcode | Approve | Eligible tests become Doctor Approved. Existing release rules apply | | | |
| MQ-014 | FR-021 | Doctor mode | Two pending barcodes | Approve All Selected | Both barcodes approve without requiring each to be opened first | | | |
| MQ-015 | FR-022 | Technician mode | Barcode with two tests | Reject one selected test | Only that test is rejected | | | |
| MQ-016 | FR-023 | Doctor mode | Barcode with two tests | Reject one selected test | Only that test is rejected | | | |
| MQ-017 | FR-024 | Any authorized user | Selected barcodes | Inspect actions | No bulk reject action exists | | | |
| MQ-018 | FR-025, FR-026 | Doctor approval of last invoice test | Paid synthetic invoice | Approve | Existing report release and notification behaviour occurs once | | | |
| MQ-019 | FR-027 | Any user | None | Open existing Technician Approval, Doctor Approval, and Lab Result Entry | Existing screens still work | | | |
| MQ-020 | FR-028 | After approve or reject | Pending barcode | Complete the action | Pending list refreshes | | | |
| MQ-021 | FR-030 | Two sessions | Same barcode | Approve twice | Second approval is rejected. No duplicate notification | | | |
| MQ-022 | Unsaved changes | Technician mode | Edited unsaved value | Switch barcode | Save, Discard, or Cancel is offered. Approval is blocked while unsaved | | | |
| MQ-023 | Partial bulk | One eligible and one already approved barcode | Mixed selection | Approve All Selected | Partial result is shown. Success is not claimed for the whole batch | | | |
| MQ-024 | Exact barcode | SampleNo equals another request HISRequestNo | Synthetic collision | Open the barcode | Only exact SampleNo records are shown | | | |
| MQ-025 | CON-001 | Two technician sessions | Same pending barcode | Open the barcode in both sessions | Both can review. Neither session is locked out | | | |
| MQ-026 | CON-002 | Two technician sessions | Same editable result | Save different values | The second save is rejected with the stale-result message. The first value remains | | | |
| MQ-027 | CON-003 | Technician A and B | Same loaded barcode | A saves a correction. B approves without refresh | Approval is rejected with the stale-result message | | | |
| MQ-028 | CON-004 | Technician A and B | Same loaded barcode | A saves a correction. B rejects without refresh | Rejection is rejected with the stale-result message | | | |
| MQ-029 | CON-005 / CON-008 | Two sessions | Same eligible test | Approve twice | Second approval reports that the test is already processed. No duplicate approval | | | |
| MQ-030 | CON-011 / CON-012 | Bulk or multi-test barcode | One conflicting test and one eligible test | Approve | Eligible test remains approved. Conflicting test is reported. Successful approval is retained | | | |
| MQ-031 | CON-013 / CON-014 | After a concurrency message | Same barcode | Refresh, then retry | Latest persisted result is shown. A valid retry succeeds | | | |
| MQ-032 | CON-015 | Doctor approval | Last invoice test | Approve twice | Report release and notification occur once | | | |
| MQ-033 | CON-018 | Rejected test | Existing re-run | Request re-run from the existing screen | Existing re-run behaviour is unchanged | | | |
| MQ-034 | Existing technician approval | Technician session | Pending Report Generated sample | Open existing Technician Approval and approve | Loaded fingerprint is submitted. Approval succeeds | | | |
| MQ-035 | Existing doctor approval | Doctor session | Technician Approved sample | Open existing Doctor Approval and approve | Loaded fingerprint is submitted. Approval succeeds | | | |
| MQ-036 | Existing rejection | Technician or doctor session | Eligible loaded sample | Reject from the existing screen after another user corrects the result | Stale rejection is refused with the confirmed stale-result message | | | |
| MQ-037 | Existing bulk approval | Approval list | Two selected pending rows | Approve selected rows from the existing list | Workflow is unchanged. A conflicting row does not undo a successful earlier approval | | | |
| MQ-038 | Analyzer workflow | Laboratory | Analyzer sample | Follow the confirmed sequential analyzer then technician then doctor path | Analyzer communication and re-run remain unchanged. Analyzer-side review locking is not required | | | |
