namespace LIS.DataAccess.Migrations
{
    using System.Data.Entity.Migrations;

    /// <summary>
    /// Adds calculated-parameter columns. Existing mappings stay measured (IsCalculated = 0).
    /// Existing result values are not modified and are not recalculated.
    /// The EF model snapshot is the previous snapshot so this migration can be applied without
    /// scaffolding against the operational database. The next Add-Migration must be reviewed:
    /// these columns are created here with IF NOT EXISTS.
    /// </summary>
    public sealed partial class CalculatedParameterFramework : DbMigration
    {
        public override void Up()
        {
            Sql(@"
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestParameterMappingMaster') AND name = N'IsCalculated')
    ALTER TABLE dbo.TestParameterMappingMaster ADD IsCalculated BIT NOT NULL CONSTRAINT DF_TestParameterMappingMaster_IsCalculated DEFAULT(0);
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestParameterMappingMaster') AND name = N'FormulaExpression')
    ALTER TABLE dbo.TestParameterMappingMaster ADD FormulaExpression NVARCHAR(MAX) NULL;
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestParameterMappingMaster') AND name = N'DisplayDecimalPlaces')
    ALTER TABLE dbo.TestParameterMappingMaster ADD DisplayDecimalPlaces INT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestParameterMappingMaster') AND name = N'RoundingMode')
    ALTER TABLE dbo.TestParameterMappingMaster ADD RoundingMode NVARCHAR(40) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestResultDetails') AND name = N'CalculatedValue')
    ALTER TABLE dbo.TestResultDetails ADD CalculatedValue NVARCHAR(200) NULL;
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestResultDetails') AND name = N'FormulaSnapshot')
    ALTER TABLE dbo.TestResultDetails ADD FormulaSnapshot NVARCHAR(MAX) NULL;
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestResultDetails') AND name = N'CalculationStatus')
    ALTER TABLE dbo.TestResultDetails ADD CalculationStatus NVARCHAR(30) NULL;
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestResultDetails') AND name = N'CalculationMessage')
    ALTER TABLE dbo.TestResultDetails ADD CalculationMessage NVARCHAR(400) NULL;
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestResultDetails') AND name = N'CalculatedOn')
    ALTER TABLE dbo.TestResultDetails ADD CalculatedOn DATETIME NULL;
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestResultDetails') AND name = N'ResultOrigin')
    ALTER TABLE dbo.TestResultDetails ADD ResultOrigin NVARCHAR(30) NULL;
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestResultDetails') AND name = N'HasCalculationDiscrepancy')
    ALTER TABLE dbo.TestResultDetails ADD HasCalculationDiscrepancy BIT NULL;
");
        }

        public override void Down()
        {
            Sql(@"
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestResultDetails') AND name = N'HasCalculationDiscrepancy')
    ALTER TABLE dbo.TestResultDetails DROP COLUMN HasCalculationDiscrepancy;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestResultDetails') AND name = N'ResultOrigin')
    ALTER TABLE dbo.TestResultDetails DROP COLUMN ResultOrigin;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestResultDetails') AND name = N'CalculatedOn')
    ALTER TABLE dbo.TestResultDetails DROP COLUMN CalculatedOn;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestResultDetails') AND name = N'CalculationMessage')
    ALTER TABLE dbo.TestResultDetails DROP COLUMN CalculationMessage;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestResultDetails') AND name = N'CalculationStatus')
    ALTER TABLE dbo.TestResultDetails DROP COLUMN CalculationStatus;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestResultDetails') AND name = N'FormulaSnapshot')
    ALTER TABLE dbo.TestResultDetails DROP COLUMN FormulaSnapshot;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestResultDetails') AND name = N'CalculatedValue')
    ALTER TABLE dbo.TestResultDetails DROP COLUMN CalculatedValue;

DECLARE @constraintName NVARCHAR(128);
SELECT @constraintName = dc.name
FROM sys.default_constraints dc
INNER JOIN sys.columns c ON c.object_id = dc.parent_object_id AND c.column_id = dc.parent_column_id
WHERE dc.parent_object_id = OBJECT_ID(N'dbo.TestParameterMappingMaster') AND c.name = N'IsCalculated';
IF @constraintName IS NOT NULL
    EXEC(N'ALTER TABLE dbo.TestParameterMappingMaster DROP CONSTRAINT [' + @constraintName + N']');

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestParameterMappingMaster') AND name = N'RoundingMode')
    ALTER TABLE dbo.TestParameterMappingMaster DROP COLUMN RoundingMode;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestParameterMappingMaster') AND name = N'DisplayDecimalPlaces')
    ALTER TABLE dbo.TestParameterMappingMaster DROP COLUMN DisplayDecimalPlaces;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestParameterMappingMaster') AND name = N'FormulaExpression')
    ALTER TABLE dbo.TestParameterMappingMaster DROP COLUMN FormulaExpression;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.TestParameterMappingMaster') AND name = N'IsCalculated')
    ALTER TABLE dbo.TestParameterMappingMaster DROP COLUMN IsCalculated;
");
        }
    }
}
