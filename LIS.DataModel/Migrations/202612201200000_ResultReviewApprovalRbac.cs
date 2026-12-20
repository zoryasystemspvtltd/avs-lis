namespace LIS.DataAccess.Migrations
{
    using System.Data.Entity.Migrations;

    /// <summary>
    /// Registers the Result Review &amp; Approval module so Role Edit can grant it.
    /// Does not assign the permission to existing non-administrator roles.
    /// The model snapshot remains the previous snapshot.
    /// </summary>
    public sealed partial class ResultReviewApprovalRbac : DbMigration
    {
        public override void Up()
        {
            Sql(@"
IF OBJECT_ID(N'dbo.UserModules', N'U') IS NOT NULL
AND OBJECT_ID(N'dbo.ClientApplication', N'U') IS NOT NULL
BEGIN
    DECLARE @AppId INT = (SELECT TOP 1 Id FROM ClientApplication WHERE AccessKey = N'DXI800');
    IF @AppId IS NULL
        SET @AppId = (SELECT TOP 1 Id FROM ClientApplication ORDER BY Id);

    IF @AppId IS NOT NULL
    AND NOT EXISTS (SELECT 1 FROM dbo.UserModules WHERE Name = N'ResultReviewApproval' AND ApplicationId = @AppId)
        INSERT INTO dbo.UserModules (Name, Url, [Order], ApplicationId, IsSyatem)
        VALUES (N'ResultReviewApproval', N'/result-review-approval', 95, @AppId, 1);
END
");
        }

        public override void Down()
        {
            Sql(@"
IF OBJECT_ID(N'dbo.RoleMenuPermission', N'U') IS NOT NULL
    DELETE FROM dbo.RoleMenuPermission WHERE MenuKey = N'WORKING_BOARD_RESULT_REVIEW';
IF OBJECT_ID(N'dbo.UserModules', N'U') IS NOT NULL
AND OBJECT_ID(N'dbo.RoleModuleMappings', N'U') IS NOT NULL
    DELETE FROM dbo.RoleModuleMappings
    WHERE ModuleId IN (SELECT Id FROM dbo.UserModules WHERE Name = N'ResultReviewApproval');
IF OBJECT_ID(N'dbo.UserModules', N'U') IS NOT NULL
    DELETE FROM dbo.UserModules WHERE Name = N'ResultReviewApproval';
");
        }
    }
}
