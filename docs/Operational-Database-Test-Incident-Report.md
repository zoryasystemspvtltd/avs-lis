# Operational Database Test Incident Report

**Product:** ZoryaLMS  
**Date of investigation:** 20 December 2026  
**Date of authorized correction:** 20 December 2026  
**Investigation mode:** Read-only  
**Corrective SQL executed:** Yes. Authorized deletion of the two identified test rows.  
**Safety gate:** Implemented in test infrastructure after this investigation.  
**Release status:** NOT RELEASED

This report records an accidental write to operational `ZoryaLMS` by an automated notification test. The investigation itself was read-only. The later correction deleted only the two positively identified test rows.

---

## 1. Incident summary

`NotificationPhase2Tests.Processor_Does_Not_Retry_Successful_Notification` ran against operational `ZoryaLMS` and wrote two rows:

| Table | Primary key | Action |
|---|---:|---|
| `dbo.NotificationConfiguration` | `Id = 1` | Inserted |
| `dbo.NotificationAudit` | `Id = 1` | Inserted, then updated twice by the same test |

No other current row is marked with the test actor `unit-test`. Clinical tables currently contain zero rows. The two reported records are the complete **current** database impact that can be positively identified.

The inserted configuration is now the active notification configuration because it is the only `NotificationConfiguration` row.

---

## 2. Root cause

The database safety gate was procedural. It was not enforced by the test host.

1. `LIS.Masters.Tests\App.config` and the Debug runtime config both point `DefaultConnection` at `Server=.\SQLEXPRESS;Database=ZoryaLMS`.
2. `[AssemblyInitialize]` in `DatabaseSetup` calls `TestServiceFactory.TryCreate`. That opens `ZoryaLMS` and sets `IntegrationTestBase.DatabaseAvailable = true` whenever the operational database is reachable.
3. Write-capable tests treat `DatabaseAvailable` as permission to write. They do not check that the catalog is an isolated QA database.
4. During concurrency regression, an extra filter was executed: `FullyQualifiedName~NotificationFrameworkTests|FullyQualifiedName~NotificationPhase2Tests`.
5. `ZoryaLMS` was reachable, so the processor test did not return Inconclusive. It wrote to the operational database.
6. The test has no cleanup. Inserted rows remained after the run.

`Notification:UseMockProviders` was not the failing control. The processor test injects `MockNotificationHttpTransport` directly.

---

## 3. Test database operations

### 3.1 Assembly initialization

`DatabaseSetup.AssemblyInitialize`:

1. Creates `ApplicationDBContext` using `DefaultConnection`.
2. Opens and closes the `ZoryaLMS` connection.
3. Constructs `TestServiceFactory`, including `NotificationManager`.
4. `NotificationManager` reads `NotificationTemplate` and calls `NotificationTemplateStore.SeedDefaultsIfMissing`. That method updates an in-memory cache only. It does not write templates.
5. Disposes the factory.

This initialization is read-only. It still marks the operational database as available for later write tests.

### 3.2 `Processor_Does_Not_Retry_Successful_Notification`

Confirmed from source and from the resulting rows:

| Step | Code | Database operation |
|---|---|---|
| Guard | `DatabaseAvailable` and `TryCreate` | Read connection. Constructs managers. Template seed remains in-memory |
| Save configuration | `NotificationConfigurationManager.SaveConfiguration` | `SELECT` existing configuration. None existed. `INSERT` one row |
| Enqueue | `NotificationManager.Enqueue` | `INSERT` one `NotificationAudit` row as Pending |
| Process | `NotificationProcessor.ProcessAudit` | `SELECT` audit and configuration. `UPDATE` audit to Pending. Mock send. `UPDATE` audit to Sent |
| Assert | `GetAuditHistory(10)` | `SELECT` templates and audit rows |
| Cleanup | `factory.Dispose()` | Closes the context. No DELETE |

`ModuleRepo.Add` also calls `SetActivityLog`, which sets `CreatedOn` and `CreatedBy`. That explains `CreatedBy = unit-test` and why configuration `CreatedOn` is a few milliseconds after `ModifiedOn`.

Index usage since SQL Server start on 18 December 2026:

| Table | `user_updates` | `last_user_update` | Interpretation |
|---|---:|---|---|
| `NotificationConfiguration` | 1 | 2026-12-20 21:50:11.790 | One insert |
| `NotificationAudit` | 3 | 2026-12-20 21:50:11.940 | One insert and two updates |
| All other user tables with recorded stats | 0 | none | No user writes since SQL start |

### 3.3 Other tests in the same run

The same vstest filter also ran `NotificationFrameworkTests` and the other `NotificationPhase2Tests` methods.

| Test | Database operation |
|---|---|
| In-memory template, provider, and placeholder tests | None |
| `ConfigurationManager_Default_Is_Disabled` | `SELECT` configuration only |
| `SecureDownload_Rejects_Invalid_Token` | `SELECT` `SecureLinkToken` for token `invalid-token-value`. Current token count is 0 |
| `TemplateEngine_Supports_Versioned_Active_Template_Fields` | In-memory template store. Failed because default templates do not set `Version` |

Those tests did not insert, update, or delete rows.

### 3.4 Transaction log

`ZoryaLMS` uses SIMPLE recovery. At investigation time the active log covered only 20 December 2026 22:01. Incident log records from 21:50 were no longer available. Completeness is therefore based on current table contents, `unit-test` searches, and index usage statistics, not on a surviving log dump.

---

## 4. Affected records

Investigation connection, verified read-only:

| Item | Value |
|---|---|
| Server | `DESKTOP-9DK33VA\SQLEXPRESS` |
| Catalog | `ZoryaLMS` |
| Login | `DESKTOP-9DK33VA\sghos` |
| Investigation time | 20 December 2026 22:01 |

Catalogs on the instance: `master`, `model`, `msdb`, `tempdb`, `ZoryaLMS`. No isolated QA database is present.

### 4.1 Inserted `NotificationConfiguration`

| Field | Value |
|---|---|
| Id | 1 |
| IsEnabled | 1 |
| ChannelMode | 1 (`Sms`) |
| RetryCount | 2 |
| RetryIntervalSeconds | 1 |
| DefaultChannel | 1 (`Sms`) |
| SmsEnabled | 1 |
| WhatsAppEnabled | 1 |
| CreatedOn | 2026-12-20 21:50:11.540 |
| CreatedBy | unit-test |
| ModifiedOn | 2026-12-20 21:50:11.523 |
| ModifiedBy | unit-test |

`IDENT_CURRENT` = 1. Row count = 1.

### 4.2 Inserted `NotificationAudit`

| Field | Value |
|---|---|
| Id | 1 |
| PatientId | NULL |
| PatientName | NULL |
| InvoiceId | NULL |
| InvoiceNo | INV-PROC-1 |
| EventCode | ReportReadyPaid |
| Channel | 1 (`Sms`) |
| TemplateId | NULL |
| TemplateVersion | NULL |
| ProviderName | Sms |
| RecipientPhone | 9999999999 |
| MessageBody | Test |
| Status | 1 (`Sent`) |
| RetryCount | 0 |
| Priority | 0 |
| ProviderResponse | `{"status":"MOCK_OK"}` |
| ErrorMessage | NULL |
| SecureLinkToken | NULL |
| CorrelationId | 8d7667b96f9d4627bca83417b1a4005e |
| ElapsedTimeMs | 38 |
| CreatedOn | 2026-12-20 21:50:11.933 |
| SentOn | 2026-12-20 21:50:11.933 |
| NextRetryOn | NULL |
| CreatedBy | unit-test |

`IDENT_CURRENT` = 1. Row count = 1.

### 4.3 Other inserts

| Table | Current rows | Evidence |
|---|---:|---|
| `NotificationTemplate` | 0 | Seed is in-memory only |
| `SecureLinkToken` | 0 | No token created |
| Patient, visit, invoice, request, result tables | 0 | Empty at investigation time |

### 4.4 Updates of existing records

No existing `NotificationConfiguration` row was updated. `SaveConfiguration` inserts when no row exists. `CreatedBy` and `ModifiedBy` are both `unit-test`, and `user_updates` = 1.

The audit row was updated after insert by the same test. Those updates changed the test-generated row only.

A search of every `CreatedBy`, `ModifiedBy`, and `UpdatedBy` column found `unit-test` only on:

- `NotificationConfiguration.CreatedBy` / `ModifiedBy` (1 row)
- `NotificationAudit.CreatedBy` (1 row)

### 4.5 Deletes

No test cleanup deletes rows. Current evidence shows no missing clinical rows to restore: those tables are empty, and index usage shows no user writes on them since SQL Server start.

### 4.6 Completeness

Confirmed current impact: the two rows above.

The two reported records represent the complete current identified impact. Transaction-log confirmation of the 21:50 window is unavailable because SIMPLE recovery truncated those records. Index usage since 18 December 2026 shows user writes only on the two notification tables.

---

## 5. Operational impact

| Question | Finding | Evidence class |
|---|---|---|
| Can the inserted configuration become active? | Yes. It is already active. `GetConfiguration()` returns the first, and only, row | Confirmed |
| Were existing notification configurations modified? | No existing configuration row was present to modify. The table now contains only the test insert | Confirmed current state. Pre-incident absence is inferred from insert identity, `CreatedBy`, and `user_updates = 1` |
| Were actual external notifications sent by this test? | No. The test injected `MockNotificationHttpTransport`. `ProviderResponse` is `{"status":"MOCK_OK"}` | Confirmed for this test |
| Is existing notification processing affected? | Yes. `IsEnabled()` now reads `true`. Before this row existed, missing configuration defaulted to `IsEnabled = false` in memory | Confirmed current code path and current row |
| Were patient, invoice, test result, or approval rows modified? | No current rows exist in those tables. Index usage shows no user writes on them since SQL start | Confirmed current state |
| Was `Notification:UseMockProviders` changed during testing? | No. `web\Lis.Api\Web.config` still has `true`. Git shows no change to that file. The test config has no such key; missing key defaults to mock | Confirmed |

Additional confirmed facts:

- `w3wp.exe` was running, started 20 December 2026 19:46. IIS site identity could not be read without elevation. Whether that worker is serving ZoryaLMS is **not confirmed**.
- If the API is running or later starts, doctor-approval notification can now enqueue because configuration is enabled.
- `Web.config` mock mode reduces the chance of an external HTTP send from the API, but it does not restore the previous disabled state.
- No patient or invoice data currently exists that could generate a real report-release notification.

Assumption, not confirmed: the configuration table was empty immediately before 21:50. The insert path, actor, timestamps, and single update count support that assumption. No pre-incident snapshot was captured.

---

## 6. Final correction script — awaiting authorization

**Do not execute this script until explicit authorization is given.**

Read-only revalidation on 20 December 2026 22:12 and again after the safety-gate tests:

| Check | Result |
|---|---|
| `@@SERVERNAME` | `DESKTOP-9DK33VA\SQLEXPRESS` |
| `DB_NAME()` | `ZoryaLMS` |
| User triggers on `NotificationConfiguration` / `NotificationAudit` | None |
| Foreign keys to or from those tables | None |
| Cascading delete or update | None, because no foreign keys exist |
| `NotificationConfiguration` | Still exactly the identified `Id = 1` row |
| `NotificationAudit` | Still exactly the identified `Id = 1` / `INV-PROC-1` row |
| Index `user_updates` | Unchanged: configuration 1, audit 3, last update still 21:50:11 |

The script deletes only those two rows. It restores the previous application behaviour: with no configuration row, `GetConfiguration()` returns the in-memory default with `IsEnabled = false`. That restore verification must wait until an authorized run has completed. It was not performed now.

Do not reseed identities, truncate tables, restore the database, or modify `Web.config`.

```sql
/*
  ZoryaLMS operational correction — REVIEW ONLY.
  Do not execute without explicit authorization.
  Target instance: DESKTOP-9DK33VA\SQLEXPRESS
  Target catalog: ZoryaLMS
  Target rows:
    dbo.NotificationConfiguration Id = 1, CreatedBy = unit-test
    dbo.NotificationAudit Id = 1, InvoiceNo = INV-PROC-1, CreatedBy = unit-test
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF @@SERVERNAME <> N'DESKTOP-9DK33VA\SQLEXPRESS'
BEGIN
    RAISERROR('Unexpected SQL Server instance. Stop.', 16, 1);
    RETURN;
END;

IF DB_NAME() <> N'ZoryaLMS'
BEGIN
    RAISERROR('Unexpected catalog. Stop.', 16, 1);
    RETURN;
END;

IF EXISTS (
    SELECT 1
    FROM sys.triggers
    WHERE parent_id IN (OBJECT_ID(N'dbo.NotificationConfiguration'), OBJECT_ID(N'dbo.NotificationAudit'))
)
BEGIN
    RAISERROR('Unexpected trigger on a notification table. Stop.', 16, 1);
    RETURN;
END;

IF EXISTS (
    SELECT 1
    FROM sys.foreign_keys
    WHERE parent_object_id IN (OBJECT_ID(N'dbo.NotificationConfiguration'), OBJECT_ID(N'dbo.NotificationAudit'))
       OR referenced_object_id IN (OBJECT_ID(N'dbo.NotificationConfiguration'), OBJECT_ID(N'dbo.NotificationAudit'))
)
BEGIN
    RAISERROR('Unexpected foreign key on a notification table. Stop.', 16, 1);
    RETURN;
END;

BEGIN TRY
    BEGIN TRANSACTION;

    IF (SELECT COUNT(*) FROM dbo.NotificationConfiguration WITH (UPDLOCK, HOLDLOCK)) <> 1
        OR NOT EXISTS (
            SELECT 1
            FROM dbo.NotificationConfiguration WITH (UPDLOCK, HOLDLOCK)
            WHERE Id = 1
              AND CreatedBy = N'unit-test'
              AND ModifiedBy = N'unit-test'
              AND IsEnabled = 1
              AND ChannelMode = 1
              AND RetryCount = 2
              AND RetryIntervalSeconds = 1
              AND DefaultChannel = 1
              AND SmsEnabled = 1
              AND WhatsAppEnabled = 1
        )
    BEGIN
        ROLLBACK TRANSACTION;
        RAISERROR('NotificationConfiguration does not match the identified test row. Rolled back.', 16, 1);
        RETURN;
    END;

    IF (SELECT COUNT(*) FROM dbo.NotificationAudit WITH (UPDLOCK, HOLDLOCK)) <> 1
        OR NOT EXISTS (
            SELECT 1
            FROM dbo.NotificationAudit WITH (UPDLOCK, HOLDLOCK)
            WHERE Id = 1
              AND InvoiceNo = N'INV-PROC-1'
              AND EventCode = N'ReportReadyPaid'
              AND Channel = 1
              AND RecipientPhone = N'9999999999'
              AND MessageBody = N'Test'
              AND Status = 1
              AND RetryCount = 0
              AND ProviderName = N'Sms'
              AND ProviderResponse = N'{"status":"MOCK_OK"}'
              AND CorrelationId = N'8d7667b96f9d4627bca83417b1a4005e'
              AND CreatedBy = N'unit-test'
        )
    BEGIN
        ROLLBACK TRANSACTION;
        RAISERROR('NotificationAudit does not match the identified test row. Rolled back.', 16, 1);
        RETURN;
    END;

    DECLARE @AuditDeleted int;
    DECLARE @ConfigDeleted int;

    DELETE FROM dbo.NotificationAudit
    WHERE Id = 1
      AND InvoiceNo = N'INV-PROC-1'
      AND CreatedBy = N'unit-test'
      AND CorrelationId = N'8d7667b96f9d4627bca83417b1a4005e'
      AND ProviderResponse = N'{"status":"MOCK_OK"}';
    SET @AuditDeleted = @@ROWCOUNT;

    DELETE FROM dbo.NotificationConfiguration
    WHERE Id = 1
      AND CreatedBy = N'unit-test'
      AND ModifiedBy = N'unit-test'
      AND IsEnabled = 1
      AND ChannelMode = 1;
    SET @ConfigDeleted = @@ROWCOUNT;

    IF @AuditDeleted <> 1 OR @ConfigDeleted <> 1
        OR EXISTS (SELECT 1 FROM dbo.NotificationAudit)
        OR EXISTS (SELECT 1 FROM dbo.NotificationConfiguration)
    BEGIN
        ROLLBACK TRANSACTION;
        RAISERROR('Affected-row count was not exactly one row from each table. Rolled back.', 16, 1);
        RETURN;
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;

-- Post-execution verification. Run only after an authorized commit.
SELECT COUNT(*) AS RemainingConfiguration FROM dbo.NotificationConfiguration;
SELECT COUNT(*) AS RemainingAudit FROM dbo.NotificationAudit;
SELECT COUNT(*) AS RemainingTemplates FROM dbo.NotificationTemplate;
SELECT COUNT(*) AS RemainingTokens FROM dbo.SecureLinkToken;
```

Expected result after an authorized run:

- `NotificationAudit` row `Id = 1` deleted
- `NotificationConfiguration` row `Id = 1` deleted
- Both tables empty
- `GetConfiguration()` returns the in-memory default with `IsEnabled = false`
- Application notification processing returns to the previous disabled-by-default behaviour

Identity seeds would remain at 1. Reseeding is unnecessary for correctness.

**Correction status: EXECUTED on 20 December 2026 after explicit authorization.**

### 6.1 Backup

| Item | Evidence |
|---|---|
| File | `C:\Program Files\Microsoft SQL Server\MSSQL17.SQLEXPRESS\MSSQL\Backup\ZoryaLMS_PreCorrection_20261220_2224.bak` |
| Type | Full `COPY_ONLY` backup of `ZoryaLMS` |
| Server | `DESKTOP-9DK33VA\SQLEXPRESS` |
| Start and finish | 2026-12-20 22:25:19 |
| `RESTORE VERIFYONLY` | The backup set on file 1 is valid |
| `RESTORE HEADERONLY` | Database `ZoryaLMS`, backup name `ZoryaLMS pre-correction full backup` |

The SQL Server backup folder is not readable from the interactive user account. Backup validity is taken from `RESTORE VERIFYONLY` and `RESTORE HEADERONLY`.

### 6.2 Execution result

The reviewed transaction-protected script was executed against `ZoryaLMS` on `DESKTOP-9DK33VA\SQLEXPRESS`.

| Check | Result |
|---|---|
| `NotificationAudit` rows deleted | 1 |
| `NotificationConfiguration` rows deleted | 1 |
| Transaction | COMMITTED |
| Remaining configuration rows | 0 |
| Remaining audit rows | 0 |
| Identity reseed | Not performed. `IDENT_CURRENT` remained 1 |
| Clinical row counts | Unchanged. Patient, visit, invoice, request, and result tables remained empty |

### 6.3 Post-correction verification

Read-only checks after the commit, and again after QA testing:

| Check | Result |
|---|---|
| `GetConfiguration()` catalog | `ZoryaLMS` on `DESKTOP-9DK33VA\SQLEXPRESS` |
| Configuration id | 0 |
| `IsEnabled` | `false` |
| Manager `IsEnabled` | `false` |
| Channel mode | 3 |
| Retry count | 3 |
| `Notification:UseMockProviders` | `true` |
| `Web.config` | Unchanged |
| Later operational notification counts | Configuration 0, audit 0 |
| Result Review RBAC on operational catalog | Not applied |

No external notification was triggered by the verification. The verification called `GetConfiguration()` only.

---

## 7. Prevention measures

Implemented in test infrastructure after this investigation. Production application business logic was not used as the gate.

1. `TestDatabaseGuard` reads the effective runtime `DefaultConnection` before any database open.
2. Catalog `ZoryaLMS` is prohibited even if the server is reachable and even if an allow flag is set.
3. Database-backed tests require `ZORYA_ALLOW_TEST_DATABASE=true`, `ZORYA_TEST_SERVER`, and `ZORYA_TEST_CATALOG`. Missing, invalid, or unauthorized values block the test.
4. `AssemblyInitialize` refuses the operational catalog before `ApplicationDBContext` is opened.
5. `IntegrationTestBase.TestInitialize` repeats the runtime check. `TestCleanup` does not open a database.
6. Direct `TryCreate` callers, including notification tests, re-evaluate the same gate and cannot bypass it by skipping the base class.
7. After a permitted connection, `TryCreate` reads `@@SERVERNAME` and `DB_NAME()` and refuses a mismatch or an operational catalog.
8. Runtime configuration was not overwritten with source configuration.
9. Pure unit tests continue without a QA database.

An isolated QA catalog, `ZoryaLMS_ResultReview_QA`, was created later under separate authorization. Database-backed tests after that point ran only against that catalog.

---

## 8. Outstanding risks

1. SIMPLE recovery removed the 21:50 transaction-log window. Current-state evidence is strong; log replay is unavailable.
2. The authorized correction removed the two identified rows. `GetConfiguration()` now returns the disabled-by-default configuration.
3. `UseMockProviders = true` remains an independent control and was not changed.
4. The pre-correction backup is retained. The operational database was not restored.

---

## 9. Investigation constraints observed

- The investigation used read-only SQL only
- The later correction deleted exactly the two authorized rows
- No operational migration
- No restore
- No operational configuration change
- No deployment
- Later database-backed tests used `ZoryaLMS_ResultReview_QA` only
