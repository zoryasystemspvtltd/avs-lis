namespace LIS.DataAccess.Migrations
{
    using System.Data.Entity.Migrations;
    using System.Data.Entity.Migrations.Infrastructure;
    using System.Resources;

    public sealed partial class CalculatedFormulaLibrary : IMigrationMetadata
    {
        private readonly ResourceManager Resources = new ResourceManager(typeof(CalculatedFormulaLibrary));

        string IMigrationMetadata.Id
        {
            get { return "202612121400000_CalculatedFormulaLibrary"; }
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
