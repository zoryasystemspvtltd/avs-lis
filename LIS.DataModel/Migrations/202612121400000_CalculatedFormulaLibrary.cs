namespace LIS.DataAccess.Migrations
{
    using System.Data.Entity.Migrations;

    /// <summary>
    /// Adds the reusable formula library. Does not repeat columns from
    /// 202612121245000_CalculatedParameterFramework. The model snapshot remains the
    /// previous snapshot, so the next Add-Migration must be reviewed.
    /// </summary>
    public sealed partial class CalculatedFormulaLibrary : DbMigration
    {
        public override void Up()
        {
            Sql(@"
IF OBJECT_ID(N'dbo.CalculatedFormula', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CalculatedFormula (
        Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CalculatedFormula PRIMARY KEY,
        Name NVARCHAR(200) NOT NULL,
        OutputParameterId INT NOT NULL,
        Status NVARCHAR(20) NOT NULL CONSTRAINT DF_CalculatedFormula_Status DEFAULT(N'Active'),
        CreatedBy NVARCHAR(256) NULL,
        CreatedOn DATETIME NOT NULL,
        UpdatedBy NVARCHAR(256) NULL,
        UpdatedOn DATETIME NULL
    );
END

IF OBJECT_ID(N'dbo.HISParameterMaster', N'U') IS NOT NULL
AND OBJECT_ID(N'dbo.CalculatedFormula', N'U') IS NOT NULL
AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_CalculatedFormula_OutputParameter')
    ALTER TABLE dbo.CalculatedFormula ADD CONSTRAINT FK_CalculatedFormula_OutputParameter
        FOREIGN KEY (OutputParameterId) REFERENCES dbo.HISParameterMaster(Id);

IF OBJECT_ID(N'dbo.CalculatedFormulaVersion', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CalculatedFormulaVersion (
        Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CalculatedFormulaVersion PRIMARY KEY,
        FormulaId INT NOT NULL,
        VersionNumber INT NOT NULL,
        FormulaExpression NVARCHAR(MAX) NOT NULL,
        ReadableExpression NVARCHAR(MAX) NOT NULL,
        TermSnapshot NVARCHAR(MAX) NULL,
        DisplayDecimalPlaces INT NOT NULL,
        RoundingMode NVARCHAR(40) NOT NULL,
        Status NVARCHAR(20) NOT NULL CONSTRAINT DF_CalculatedFormulaVersion_Status DEFAULT(N'Active'),
        CreatedBy NVARCHAR(256) NULL,
        CreatedOn DATETIME NOT NULL,
        CONSTRAINT FK_CalculatedFormulaVersion_Formula FOREIGN KEY (FormulaId) REFERENCES dbo.CalculatedFormula(Id),
        CONSTRAINT UQ_CalculatedFormulaVersion_Number UNIQUE (FormulaId, VersionNumber)
    );
END

IF OBJECT_ID(N'dbo.CalculatedFormulaInput', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CalculatedFormulaInput (
        Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CalculatedFormulaInput PRIMARY KEY,
        VersionId INT NOT NULL,
        ParameterId INT NOT NULL,
        SortOrder INT NOT NULL,
        CreatedBy NVARCHAR(256) NULL,
        CreatedOn DATETIME NOT NULL,
        CONSTRAINT FK_CalculatedFormulaInput_Version FOREIGN KEY (VersionId) REFERENCES dbo.CalculatedFormulaVersion(Id)
    );
END

IF OBJECT_ID(N'dbo.TestParameterMappingMaster', N'U') IS NOT NULL
AND NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestParameterMappingMaster') AND name = N'FormulaVersionId')
    ALTER TABLE dbo.TestParameterMappingMaster ADD FormulaVersionId INT NULL;

IF OBJECT_ID(N'dbo.TestParameterMappingMaster', N'U') IS NOT NULL
AND OBJECT_ID(N'dbo.CalculatedFormulaVersion', N'U') IS NOT NULL
AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_TestParameterMappingMaster_FormulaVersion')
    ALTER TABLE dbo.TestParameterMappingMaster ADD CONSTRAINT FK_TestParameterMappingMaster_FormulaVersion
        FOREIGN KEY (FormulaVersionId) REFERENCES dbo.CalculatedFormulaVersion(Id);

IF OBJECT_ID(N'dbo.UserModules', N'U') IS NOT NULL
AND OBJECT_ID(N'dbo.ClientApplication', N'U') IS NOT NULL
BEGIN
    DECLARE @AppId INT = (SELECT TOP 1 Id FROM ClientApplication WHERE AccessKey = N'DXI800');
    IF @AppId IS NULL
        SET @AppId = (SELECT TOP 1 Id FROM ClientApplication ORDER BY Id);

    IF @AppId IS NOT NULL
    AND NOT EXISTS (SELECT 1 FROM dbo.UserModules WHERE Name = N'CalculatedParameterFormulas' AND ApplicationId = @AppId)
        INSERT INTO dbo.UserModules (Name, Url, [Order], ApplicationId, IsSyatem)
        VALUES (N'CalculatedParameterFormulas', N'/calculated-formulas', 131, @AppId, 1);

    DECLARE @AdminRole NVARCHAR(128) = NULL;
    IF OBJECT_ID(N'dbo.AspNetRoles', N'U') IS NOT NULL
        SET @AdminRole = (SELECT TOP 1 Id FROM AspNetRoles WHERE Name = N'Administrator');
    DECLARE @FormulaModule BIGINT = (
        SELECT TOP 1 Id FROM dbo.UserModules WHERE Name = N'CalculatedParameterFormulas' AND ApplicationId = @AppId);

    IF @AdminRole IS NOT NULL AND @FormulaModule IS NOT NULL
    BEGIN
        IF OBJECT_ID(N'dbo.RoleModuleMappings', N'U') IS NOT NULL
        AND NOT EXISTS (
            SELECT 1 FROM dbo.RoleModuleMappings
            WHERE ModuleId = @FormulaModule AND RoleId = @AdminRole AND ApplicationId = @AppId)
            INSERT INTO dbo.RoleModuleMappings
                (CanAdd, CanEdit, CanAuthorize, CanDelete, CanView, CanReject, ModuleId, RoleId, ApplicationId)
            VALUES (1, 1, 1, 1, 1, 1, @FormulaModule, @AdminRole, @AppId);

        IF OBJECT_ID(N'dbo.RoleMenuPermission', N'U') IS NOT NULL
        AND NOT EXISTS (
            SELECT 1 FROM dbo.RoleMenuPermission
            WHERE RoleId = @AdminRole AND ApplicationId = @AppId AND MenuKey = N'MASTER_CALCULATED_FORMULA')
            INSERT INTO dbo.RoleMenuPermission
                (RoleId, ModuleId, MenuKey, CanView, CanAdd, CanEdit, CanDelete, CanAuthorize, CanReject, IsActive, ApplicationId, CreatedBy, CreatedOn)
            VALUES
                (@AdminRole, @FormulaModule, N'MASTER_CALCULATED_FORMULA', 1, 1, 1, 1, 1, 1, 1, @AppId, N'calculated-formula-library', GETDATE());
    END
END
");
        }

        public override void Down()
        {
            Sql(@"
IF OBJECT_ID(N'dbo.RoleMenuPermission', N'U') IS NOT NULL
    DELETE FROM dbo.RoleMenuPermission WHERE MenuKey = N'MASTER_CALCULATED_FORMULA';
IF OBJECT_ID(N'dbo.RoleModuleMappings', N'U') IS NOT NULL
AND OBJECT_ID(N'dbo.UserModules', N'U') IS NOT NULL
    DELETE FROM dbo.RoleModuleMappings
    WHERE ModuleId IN (SELECT Id FROM dbo.UserModules WHERE Name = N'CalculatedParameterFormulas');
IF OBJECT_ID(N'dbo.UserModules', N'U') IS NOT NULL
    DELETE FROM dbo.UserModules WHERE Name = N'CalculatedParameterFormulas';

IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_TestParameterMappingMaster_FormulaVersion')
    ALTER TABLE dbo.TestParameterMappingMaster DROP CONSTRAINT FK_TestParameterMappingMaster_FormulaVersion;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestParameterMappingMaster') AND name = N'FormulaVersionId')
    ALTER TABLE dbo.TestParameterMappingMaster DROP COLUMN FormulaVersionId;
IF OBJECT_ID(N'dbo.CalculatedFormulaInput', N'U') IS NOT NULL
    DROP TABLE dbo.CalculatedFormulaInput;
IF OBJECT_ID(N'dbo.CalculatedFormulaVersion', N'U') IS NOT NULL
    DROP TABLE dbo.CalculatedFormulaVersion;
IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_CalculatedFormula_OutputParameter')
    ALTER TABLE dbo.CalculatedFormula DROP CONSTRAINT FK_CalculatedFormula_OutputParameter;
IF OBJECT_ID(N'dbo.CalculatedFormula', N'U') IS NOT NULL
    DROP TABLE dbo.CalculatedFormula;
");
        }
    }
}
