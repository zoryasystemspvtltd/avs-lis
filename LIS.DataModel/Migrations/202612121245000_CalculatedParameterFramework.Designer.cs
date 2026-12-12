namespace LIS.DataAccess.Migrations
{
    using System.Data.Entity.Migrations;
    using System.Data.Entity.Migrations.Infrastructure;
    using System.Resources;

    public sealed partial class CalculatedParameterFramework : IMigrationMetadata
    {
        private readonly ResourceManager Resources = new ResourceManager(typeof(CalculatedParameterFramework));

        string IMigrationMetadata.Id
        {
            get { return "202612121245000_CalculatedParameterFramework"; }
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
