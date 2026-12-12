using System.Linq;
using Lis.Api.Providers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LIS.Masters.Tests.Security
{
    [TestClass]
    public class CalculatedFormulaMenuTests
    {
        [TestMethod]
        public void MenuCatalog_Places_Calculated_Formulas_Beside_Test_Parameter_Mapping()
        {
            var item = MenuCatalog.Find("MASTER_CALCULATED_FORMULA");
            var mapping = MenuCatalog.Find("MASTER_TEST_PARAM_MAPPING");
            Assert.IsNotNull(item);
            Assert.AreEqual("CalculatedParameterFormulas", item.ModuleName);
            Assert.AreEqual("Masters", item.Section);
            Assert.AreEqual("Calculated Parameter Formulas", item.Label);
            Assert.AreEqual("/calculated-formulas", item.Route);
            Assert.AreEqual(mapping.Order + 1, item.Order);
            Assert.AreEqual("MASTER_CALCULATED_FORMULA", MenuCatalog.NormalizeKey("masters.calculatedFormula"));
            Assert.AreEqual(1, MenuCatalog.All.Count(menu => menu.MenuKey == "MASTER_CALCULATED_FORMULA"));
        }
    }
}
