namespace LIS.DataAccess.Migrations
{
    using System.Data.Entity.Migrations;
    using System.Data.Entity.Migrations.Infrastructure;
    using System.Resources;

    public sealed partial class ResultReviewApprovalRbac : IMigrationMetadata
    {
        private readonly ResourceManager Resources = new ResourceManager(typeof(ResultReviewApprovalRbac));

        string IMigrationMetadata.Id
        {
            get { return "202612201200000_ResultReviewApprovalRbac"; }
        }

        string IMigrationMetadata.Source
        {
            get { return null; }
        }

        string IMigrationMetadata.Target
        {
            get { return Resources.GetString("Target"); }
        }
    }
}
