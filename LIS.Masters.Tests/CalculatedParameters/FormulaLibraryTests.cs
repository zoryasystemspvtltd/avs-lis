using LIS.BusinessLogic.CalculatedParameters;
using LIS.DtoModel.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LIS.Masters.Tests.CalculatedParameters
{
    [TestClass]
    public class FormulaLibraryTests
    {
        [TestMethod]
        public void Compose_Uses_Display_Names_And_Engine_Codes()
        {
            var composition = FormulaLibrary.Compose(AverageTerms(), 30, Parameters());
            Assert.AreEqual("(First Reading + Second Reading) ÷ 2", composition.ReadableExpression);
            Assert.AreEqual("({READING_1} + {READING_2}) / 2", composition.Expression);
            CollectionAssert.AreEqual(new[] { 10, 20 }, composition.InputParameterIds.ToArray());
        }

        [TestMethod]
        public void Preview_Averages_Four_And_Seven_To_Two_Decimal_Places()
        {
            var result = FormulaLibrary.Preview(
                AverageTerms(),
                30,
                2,
                "AwayFromZero",
                Parameters(),
                new List<FormulaSampleValue>
                {
                    new FormulaSampleValue { ParameterId = 10, Value = "4" },
                    new FormulaSampleValue { ParameterId = 20, Value = "7" }
                });

            Assert.IsTrue(result.Success, result.Message);
            Assert.AreEqual("5.50", result.DisplayValue);
        }

        [TestMethod]
        public void Direct_Self_Reference_Is_Rejected_By_Name()
        {
            var terms = new List<FormulaTerm>
            {
                new FormulaTerm { Kind = "Parameter", ParameterId = 30 }
            };
            var error = Assert.ThrowsException<InvalidOperationException>(
                () => FormulaLibrary.Compose(terms, 30, Parameters()));
            StringAssert.Contains(error.Message, "Average cannot be an input to its own formula.");
        }

        [TestMethod]
        public void Missing_Input_Is_Identified_By_Name()
        {
            var item = Calculated(30, "{READING_2}");
            var error = Assert.ThrowsException<InvalidOperationException>(
                () => FormulaConfigurationValidator.Apply(
                    item,
                    new List<TestParameterMappingMaster> { Measured(10) },
                    Parameters()));
            StringAssert.Contains(error.Message, "Second Reading is not mapped to this test.");
        }

        [TestMethod]
        public void Apply_Copies_The_Selected_Version_And_Preserves_A_Legacy_Expression()
        {
            var version = new CalculatedFormulaVersion
            {
                Id = 7,
                FormulaId = 3,
                FormulaExpression = "({READING_1} + {READING_2}) / 2",
                DisplayDecimalPlaces = 2,
                RoundingMode = "AwayFromZero",
                Status = FormulaLifecycle.Active
            };
            var formula = new CalculatedFormula
            {
                Id = 3,
                Name = "Mean of readings",
                OutputParameterId = 30,
                Status = FormulaLifecycle.Active
            };
            var item = Calculated(30, "typed by the client");
            item.FormulaVersionId = 7;
            item.DisplayDecimalPlaces = 0;
            item.RoundingMode = "ToEven";
            FormulaLibrary.ApplyToMapping(item, null, formula, version);
            Assert.AreEqual(version.FormulaExpression, item.FormulaExpression);
            Assert.AreEqual(2, item.DisplayDecimalPlaces);
            Assert.AreEqual("AwayFromZero", item.RoundingMode);
            Assert.AreEqual(7, item.FormulaVersionId);

            var legacy = Calculated(30, "{READING_1}+{READING_2}");
            legacy.DisplayDecimalPlaces = 1;
            legacy.RoundingMode = "TowardZero";
            var posted = Calculated(30, null);
            FormulaLibrary.ApplyToMapping(posted, legacy, null, null);
            Assert.AreEqual("{READING_1}+{READING_2}", posted.FormulaExpression);
            Assert.AreEqual(1, posted.DisplayDecimalPlaces);
            Assert.AreEqual("TowardZero", posted.RoundingMode);
            Assert.IsNull(posted.FormulaVersionId);
        }

        [TestMethod]
        public void Retired_Formula_Stays_Readable_But_Cannot_Be_Newly_Selected()
        {
            Assert.IsFalse(FormulaLibrary.IsSelectable(FormulaLifecycle.Retired, FormulaLifecycle.Active));
            Assert.IsTrue(FormulaLibrary.IsSelectable(FormulaLifecycle.Active, FormulaLifecycle.Active));

            var retired = new CalculatedFormulaVersion
            {
                Id = 9,
                FormulaExpression = "{READING_1}",
                DisplayDecimalPlaces = 0,
                RoundingMode = "ToEven",
                Status = FormulaLifecycle.Retired
            };
            var formula = new CalculatedFormula
            {
                Id = 4,
                OutputParameterId = 30,
                Status = FormulaLifecycle.Retired
            };
            var fresh = Calculated(30, null);
            fresh.FormulaVersionId = 9;
            var error = Assert.ThrowsException<InvalidOperationException>(
                () => FormulaLibrary.ApplyToMapping(fresh, null, formula, retired));
            StringAssert.Contains(error.Message, "retired");

            var existing = Calculated(30, "{READING_1}");
            existing.FormulaVersionId = 9;
            var posted = Calculated(30, null);
            posted.FormulaVersionId = 9;
            FormulaLibrary.ApplyToMapping(posted, existing, formula, retired);
            Assert.AreEqual(9, posted.FormulaVersionId);
            Assert.AreEqual("{READING_1}", posted.FormulaExpression);
        }

        [TestMethod]
        public void Revision_Is_Required_Only_When_Calculation_Or_Rounding_Changes()
        {
            Assert.IsFalse(FormulaLibrary.RequiresNewVersion("{A}", 2, "ToEven", "{A}", 2, "ToEven"));
            Assert.IsTrue(FormulaLibrary.RequiresNewVersion("{A}", 2, "ToEven", "{A}+1", 2, "ToEven"));
            Assert.IsTrue(FormulaLibrary.RequiresNewVersion("{A}", 2, "ToEven", "{A}", 3, "ToEven"));
        }

        [TestMethod]
        public void Referenced_Version_Cannot_Be_Deleted()
        {
            var error = Assert.ThrowsException<InvalidOperationException>(
                () => FormulaLibrary.EnsureVersionCanBeDeleted(1));
            StringAssert.Contains(error.Message, "cannot be deleted");
            FormulaLibrary.EnsureVersionCanBeDeleted(0);
        }

        [TestMethod]
        public void Library_Migration_Does_Not_Repeat_The_Framework_Columns()
        {
            var path = Path.GetFullPath(Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                @"..\..\..\LIS.DataModel\Migrations\202612121400000_CalculatedFormulaLibrary.cs"));
            var text = File.ReadAllText(path);
            StringAssert.Contains(text, "CalculatedFormula");
            StringAssert.Contains(text, "FormulaVersionId");
            Assert.IsFalse(text.Contains("IsCalculated"));
            Assert.IsFalse(text.Contains("CalculatedValue"));
            Assert.IsFalse(text.Contains("FormulaSnapshot"));
            Assert.IsFalse(text.Contains("ResultOrigin"));
        }

        private static List<FormulaTerm> AverageTerms()
        {
            return new List<FormulaTerm>
            {
                new FormulaTerm { Kind = "OpenParen" },
                new FormulaTerm { Kind = "Parameter", ParameterId = 10 },
                new FormulaTerm { Kind = "Operator", Text = "+" },
                new FormulaTerm { Kind = "Parameter", ParameterId = 20 },
                new FormulaTerm { Kind = "CloseParen" },
                new FormulaTerm { Kind = "Operator", Text = "/" },
                new FormulaTerm { Kind = "Number", Text = "2" }
            };
        }

        private static List<HISParameterMaster> Parameters()
        {
            return new List<HISParameterMaster>
            {
                new HISParameterMaster { Id = 10, HISParamCode = "READING_1", HISParamDescription = "First Reading", HISParamUnit = "mg/dL" },
                new HISParameterMaster { Id = 20, HISParamCode = "READING_2", HISParamDescription = "Second Reading", HISParamUnit = "mg/dL" },
                new HISParameterMaster { Id = 30, HISParamCode = "AVERAGE", HISParamDescription = "Average", HISParamUnit = "mg/dL" }
            };
        }

        private static TestParameterMappingMaster Measured(int parameterId)
        {
            return new TestParameterMappingMaster
            {
                Id = parameterId,
                HisTestId = 1,
                HisParameterId = parameterId,
                IsActive = true,
                Sequence = 1
            };
        }

        private static TestParameterMappingMaster Calculated(int parameterId, string expression)
        {
            return new TestParameterMappingMaster
            {
                Id = 99,
                HisTestId = 1,
                HisParameterId = parameterId,
                IsActive = true,
                Sequence = 3,
                IsCalculated = true,
                FormulaExpression = expression,
                DisplayDecimalPlaces = 2,
                RoundingMode = "AwayFromZero"
            };
        }
    }
}
