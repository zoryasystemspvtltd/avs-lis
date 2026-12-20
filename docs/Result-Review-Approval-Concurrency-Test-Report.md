# Result Review & Approval — Concurrency Test Report

**Date:** 20 December 2026  
**Database concurrency:** PASSED on `ZoryaLMS_ResultReview_QA`  
**Release status:** NOT RELEASED

Two independent `TestServiceFactory` instances, each with its own EF6 context and SQL connection, were used for CON-001 through CON-020. Overlapping operations used `Task.Run` and a shared start gate. Committed database state was re-read after each test.

---

## 1. Safety

| Check | Result |
|---|---|
| Operational catalog | `ZoryaLMS` refused by the fail-closed gate |
| QA catalog | `ZoryaLMS_ResultReview_QA` on `DESKTOP-9DK33VA\SQLEXPRESS` |
| Authorization | `ZORYA_ALLOW_TEST_DATABASE=true`, server `.\SQLEXPRESS`, catalog `ZoryaLMS_ResultReview_QA` |
| Safety unit tests without the allow flag | 10 passed |
| Operational notification rows after testing | Configuration 0, audit 0 |

## 2. CON-001 to CON-020

| ID | SQL Server two-connection result |
|---|---|
| CON-001 | Pass. Two connections opened the same barcode and received the same fingerprint |
| CON-002 | Pass. One concurrent save won. The persisted value matched the winner |
| CON-003 | Pass. Stale approval was prevented |
| CON-004 | Pass. Stale rejection was prevented |
| CON-005 | Pass. Second technician approval did not create a second transition |
| CON-006 | Pass. Concurrent technician approval and rejection did not both commit |
| CON-007 | Pass. Individual and bulk approval did not duplicate processing |
| CON-008 | Pass. Second doctor approval did not duplicate approval |
| CON-009 | Pass. Concurrent doctor approval and rejection did not both commit |
| CON-010 | Pass. Existing review and new Result Review used the same protection |
| CON-011 | Pass. One bulk conflict did not stop the other eligible test |
| CON-012 | Pass. A successful approval remained committed when another test failed |
| CON-013 | Pass. Refresh returned the latest persisted result |
| CON-014 | Pass. Retry after refresh succeeded |
| CON-015 | Pass. Duplicate doctor approval did not create a second notification audit row |
| CON-016 | Pass. Concurrent operations on different test requests both succeeded |
| CON-017 | Pass. Concurrent measured correction left one measured value, and the calculated value matched it |
| CON-018 | Pass. Existing re-run set the old row to FinallyRejected and created a new New request |
| CON-019 | Pass. Bulk approval reported already processed tests and kept accurate outcomes |
| CON-020 | Pass. A manipulated fingerprint was rejected and the persisted value was unchanged |

Final rerun of `ResultReviewSqlConcurrencyTests`: 24 passed, 0 failed. That class contains CON-001 through CON-020 plus fingerprint, reload, and lock-failure checks.

Approved messages remain:

- `The test result has been modified by another user. Please refresh and review the latest result.`
- `This test has already been processed or is no longer eligible for this action.`

## 3. Locking checks

| Check | Result |
|---|---|
| SHA-256 fingerprint | Used by save, existing review, and Result Review |
| `UPDLOCK, ROWLOCK` | Present in `ResultReviewConcurrency.Begin` |
| Per-test-request lock | Lock SQL selects `dbo.TestRequestDetails` by id |
| Reload of tracked entities | A second connection's commit became visible after `ReloadTracked` |
| Unrelated requests | CON-016 passed |
| Deadlock or lock timeout | None observed in the passing concurrency run |

## 4. Coverage

Readable Cobertura output was produced by `Microsoft.CodeCoverage.Console collect --output-format cobertura`.

| Scope | Line coverage |
|---|---|
| Full QA assembly | 51.17% (22146 / 43279) |
| New Result Review business logic | 97.20% (626 / 644) |
| `ResultReviewRules` | 100.00% |
| `ResultReviewConcurrency` | 91.58% |
| `ResultReviewManager` | 97.75% |

The 90% target is met for new Result Review business logic. Summary: `TestResults/final-closure-coverage/coverage-summary.txt`.

## 5. Not executed here

Manual browser concurrency scenarios MQ-025 to MQ-031 remain for the testing team. Analyzer hardware was not used.
