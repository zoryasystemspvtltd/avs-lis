# Result Review & Approval — QA Database Setup

**SQL Server:** `DESKTOP-9DK33VA\SQLEXPRESS`  
**QA catalog:** `ZoryaLMS_ResultReview_QA`  
**Operational catalog:** `ZoryaLMS`  
**Release status:** NOT RELEASED

This database is retained for manual QA. Do not drop it. Do not point the operational API `Web.config` at this catalog.

---

## 1. Purpose

`ZoryaLMS_ResultReview_QA` is the isolated catalog for automated integration, concurrency, and regression testing, and for the later manual acceptance pass. It contains synthetic data only. No operational patient or transaction rows were copied.

## 2. Creation and schema

The catalog did not exist before this activity. It was created with `CREATE DATABASE`.

Identity migrations were applied first. A synthetic client application was inserted, then domain migrations were applied with the migrator targeted at this catalog only. Domain migration history contains 24 rows, including `202612201200000_ResultReviewApprovalRbac`.

The domain migrator reported `AutomaticMigrationsDisabledException` after those 24 migrations had been applied. Automatic migrations were not enabled. Required tables, including `PatientDetails`, `TestRequestDetails`, `TestResults`, and `UserModules`, are present.

Operational `ZoryaLMS` was not migrated. Its domain migration history remains 23 rows, and `ResultReviewApproval` is absent from operational `UserModules`.

## 3. Synthetic reference data

| Item | QA value |
|---|---|
| Department | `QA-LAB` |
| Specimen | `QASER`, plus `SERUM` |
| Roles | Administrator, Technician, Doctor |
| Users | `qa.admin`, `qa.tech`, `qa.doctor` |
| Result Review module | `ResultReviewApproval` |
| Notification providers | Mock providers. No SMS, WhatsApp, or email delivery |

The QA-only password set during identity seed is `QaOnly!2026`. It is not an operational credential.

Role menu rows required by existing commission tests were inserted on this catalog only, using the same copy-from-parent-menu rule as the commission migration. That migration had run before the QA roles existed, so its seed inserted no rows.

## 4. Automated test authorization

Database-backed tests run only when all of the following are true:

```text
ZORYA_ALLOW_TEST_DATABASE=true
ZORYA_TEST_SERVER=.\SQLEXPRESS
ZORYA_TEST_CATALOG=ZoryaLMS_ResultReview_QA
```

`LIS.Masters.Tests\App.config` points `DefaultConnection` at `ZoryaLMS_ResultReview_QA`. `web\Lis.Api\Web.config` and `LIS.DataModel\App.config` still point at operational `ZoryaLMS`.

The fail-closed gate refuses catalog `ZoryaLMS` before the connection is opened, even if the allow flag is set. After a permitted connection, the test host reads `@@SERVERNAME` and `DB_NAME()` and refuses a mismatch.

## 5. Manual QA use

1. Keep the API on a non-operational configuration for the acceptance pass. Do not deploy.
2. Sign in as `qa.tech` for technician correction, approval, and rejection.
3. Sign in as `qa.doctor` for doctor approval, rejection, and read-only review.
4. Sign in as `qa.admin` for role and menu checks.
5. Use two browser sessions for the concurrent-review scenarios MQ-025 to MQ-031.
6. Confirm `Notification:UseMockProviders` remains true before any doctor approval that can release a report.

Manual browser acceptance was not executed in this activity.
