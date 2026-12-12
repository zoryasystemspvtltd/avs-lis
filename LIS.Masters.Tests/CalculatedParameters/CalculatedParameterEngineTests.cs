using LIS.BusinessLogic.CalculatedParameters;
using LIS.DtoModel.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace LIS.Masters.Tests.CalculatedParameters
{
    [TestClass]
    public class CalculatedParameterEngineTests
    {
        [TestMethod]
        public void Arithmetic_Operators_Parentheses_And_Precedence()
        {
            var outcome = Evaluate("{A} + {B} * 2 - ({C} / 4)", 2, "AwayFromZero",
                Value("A", "10"), Value("B", "3"), Value("C", "8"));
            Assert.AreEqual(CalculationStatusNames.Success, outcome.Status);
            Assert.AreEqual("14.00", outcome.DisplayValue);
        }

        [TestMethod]
        public void Subtraction_And_Negative_Result_Are_Allowed()
        {
            var outcome = Evaluate("{A} - {B}", 2, "AwayFromZero", Value("A", "1.5"), Value("B", "4"));
            Assert.AreEqual(CalculationStatusNames.Success, outcome.Status);
            Assert.AreEqual("-2.50", outcome.DisplayValue);
        }

        [TestMethod]
        public void Numeric_Constant_And_Decimal_Scale()
        {
            var outcome = Evaluate("{A} / 3", 3, "TowardZero", Value("A", "1"));
            Assert.AreEqual("0.333", outcome.DisplayValue);
        }

        [TestMethod]
        public void Dependent_Calculated_Parameter_Uses_Unrounded_Intermediate()
        {
            var definitions = new List<CalculatedParameterDefinition>
            {
                Measured(1, "A"),
                Calculated(2, "C", "{A}+{B}", 2, "AwayFromZero"),
                Measured(3, "B"),
                Calculated(4, "D", "{C}*2", 2, "AwayFromZero")
            };
            definitions[1].ParameterCode = "C";
            var outcomes = CalculatedParameterEngine.Evaluate(definitions, new List<CalculatedInputValue>
            {
                Value("A", "1.004"),
                Value("B", "0.001")
            });
            var ratio = Find(outcomes, "D");
            Assert.AreEqual(CalculationStatusNames.Success, ratio.Status);
            Assert.AreEqual("2.01", ratio.DisplayValue);
        }

        [TestMethod]
        public void Missing_Blank_Qualitative_And_Qualified_Inputs_Do_Not_Produce_A_Number()
        {
            AssertFailed(Evaluate("{A}+{B}", 2, "ToEven", Value("A", "1"), Value("B", null)), "no result");
            AssertFailed(Evaluate("{A}+{B}", 2, "ToEven", Value("A", "1"), Value("B", "   ")), "no result");
            AssertFailed(Evaluate("{A}+{B}", 2, "ToEven", Value("A", "1"), Value("B", "Positive")), "not a plain number");
            AssertFailed(Evaluate("{A}+{B}", 2, "ToEven", Value("A", "1"), Value("B", "<0.1")), "not a plain number");
        }

        [TestMethod]
        public void Division_By_Zero_And_Overflow_Do_Not_Produce_A_Number()
        {
            AssertFailed(Evaluate("{A}/{B}", 2, "AwayFromZero", Value("A", "5"), Value("B", "0")), "Division by zero");
            AssertFailed(Evaluate("{A}*{B}", 2, "AwayFromZero",
                Value("A", decimal.MaxValue.ToString(CultureInfo.InvariantCulture)),
                Value("B", "2")), "overflow");
        }

        [TestMethod]
        public void Invalid_Syntax_Is_Rejected_By_The_Parser()
        {
            AssertFailed(Evaluate("{A}+", 2, "ToEven", Value("A", "1")), "Formula");
            try
            {
                FormulaExpression.Parse("{A} + eval(1)");
                Assert.Fail("Expected a parse error.");
            }
            catch (FormulaParseException)
            {
            }
        }

        [TestMethod]
        public void Duplicate_Input_Rows_Are_Not_Used()
        {
            var input = Value("A", "1");
            input.Values.Add("2");
            AssertFailed(Evaluate("{A}+1", 0, "TowardZero", input), "more than one");
        }

        [TestMethod]
        public void Out_Of_Range_Numeric_Input_Still_Calculates()
        {
            var outcome = Evaluate("{A}*2", 0, "TowardZero", Value("A", "1000"));
            Assert.AreEqual("2000", outcome.DisplayValue);
        }

        [TestMethod]
        public void Parsing_Is_Culture_Independent()
        {
            var original = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("fr-FR");
                var outcome = Evaluate("{A}+{B}", 1, "AwayFromZero", Value("A", "1.5"), Value("B", "2.5"));
                Assert.AreEqual("4.0", outcome.DisplayValue);
                AssertFailed(Evaluate("{A}+1", 1, "AwayFromZero", Value("A", "1,5")), "not a plain number");
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }
        }

        [TestMethod]
        public void Analyzer_Mismatch_And_Match_Use_Configured_Rounding()
        {
            var different = EvaluateOwn("{A}+{B}", "10.0", ResultValueOrigin.Analyzer, 1, "AwayFromZero",
                Value("A", "1.26"), Value("B", "1.26"));
            Assert.IsTrue(different.Discrepancy);
            Assert.AreEqual("2.5", different.DisplayValue);

            var same = EvaluateOwn("{A}+{B}", "2.52", ResultValueOrigin.Analyzer, 1, "AwayFromZero",
                Value("A", "1.26"), Value("B", "1.26"));
            Assert.IsFalse(same.Discrepancy);
        }

        [TestMethod]
        public void Non_Numeric_Analyzer_Value_Is_A_Discrepancy_When_Calculation_Succeeds()
        {
            var outcome = EvaluateOwn("{A}+1", "Positive", ResultValueOrigin.Analyzer, 0, "TowardZero", Value("A", "2"));
            Assert.AreEqual(CalculationStatusNames.Success, outcome.Status);
            Assert.IsTrue(outcome.Discrepancy);
            Assert.AreEqual("3", outcome.DisplayValue);
        }

        [TestMethod]
        public void Each_Rounding_Mode_Handles_Midpoints_And_Signs()
        {
            Assert.AreEqual("1.3", Round("1.25", 1, "AwayFromZero"));
            Assert.AreEqual("-1.3", Round("-1.25", 1, "AwayFromZero"));
            Assert.AreEqual("1.2", Round("1.25", 1, "ToEven"));
            Assert.AreEqual("-1.2", Round("-1.25", 1, "ToEven"));
            Assert.AreEqual("1.2", Round("1.29", 1, "TowardZero"));
            Assert.AreEqual("-1.2", Round("-1.29", 1, "TowardZero"));
            Assert.AreEqual("1.3", Round("1.21", 1, "TowardPositive"));
            Assert.AreEqual("-1.2", Round("-1.29", 1, "TowardPositive"));
            Assert.AreEqual("1.2", Round("1.29", 1, "TowardNegative"));
            Assert.AreEqual("-1.3", Round("-1.21", 1, "TowardNegative"));
        }

        private static string Round(string value, int places, string mode)
        {
            var outcome = Evaluate("{A}+0", places, mode, Value("A", value));
            Assert.AreEqual(CalculationStatusNames.Success, outcome.Status, outcome.Message);
            return outcome.DisplayValue;
        }

        private static CalculatedParameterOutcome Evaluate(string formula, int places, string mode, params CalculatedInputValue[] inputs)
        {
            var definitions = new List<CalculatedParameterDefinition>
            {
                Calculated(9, "OUT", formula, places, mode)
            };
            foreach (var input in inputs)
            {
                definitions.Add(Measured(input.ParameterId, input.ParameterCode));
            }

            return Find(CalculatedParameterEngine.Evaluate(definitions, new List<CalculatedInputValue>(inputs)), "OUT");
        }

        private static CalculatedParameterOutcome EvaluateOwn(
            string formula,
            string actual,
            string origin,
            int places,
            string mode,
            params CalculatedInputValue[] inputs)
        {
            var definitions = new List<CalculatedParameterDefinition>
            {
                Calculated(9, "OUT", formula, places, mode)
            };
            var all = new List<CalculatedInputValue>(inputs);
            var own = Value("OUT", actual);
            own.ParameterId = 9;
            own.Origin = origin;
            all.Add(own);
            foreach (var input in inputs)
            {
                definitions.Add(Measured(input.ParameterId, input.ParameterCode));
            }

            return Find(CalculatedParameterEngine.Evaluate(definitions, all), "OUT");
        }

        private static void AssertFailed(CalculatedParameterOutcome outcome, string fragment)
        {
            Assert.AreEqual(CalculationStatusNames.Failed, outcome.Status);
            Assert.IsNull(outcome.DisplayValue);
            StringAssert.Contains(outcome.Message, fragment);
        }

        private static CalculatedParameterOutcome Find(IList<CalculatedParameterOutcome> outcomes, string code)
        {
            foreach (var outcome in outcomes)
            {
                if (string.Equals(outcome.ParameterCode, code, StringComparison.OrdinalIgnoreCase))
                {
                    return outcome;
                }
            }

            Assert.Fail("Missing outcome " + code);
            return null;
        }

        private static CalculatedParameterDefinition Measured(int id, string code)
        {
            return new CalculatedParameterDefinition
            {
                ParameterId = id,
                ParameterCode = code,
                LisParamCode = code,
                IsActive = true
            };
        }

        private static CalculatedParameterDefinition Calculated(int id, string code, string formula, int places, string mode)
        {
            return new CalculatedParameterDefinition
            {
                ParameterId = id,
                ParameterCode = code,
                LisParamCode = code,
                IsActive = true,
                IsCalculated = true,
                FormulaExpression = formula,
                DisplayDecimalPlaces = places,
                RoundingMode = mode
            };
        }

        private static int _nextId = 100;

        private static CalculatedInputValue Value(string code, string value)
        {
            return new CalculatedInputValue
            {
                ParameterId = _nextId++,
                ParameterCode = code,
                Values = new List<string> { value }
            };
        }
    }

    [TestClass]
    public class FormulaConfigurationValidatorTests
    {
        [TestMethod]
        public void Measured_Mapping_Can_Be_Saved_And_Clears_Formula_Fields()
        {
            var item = Mapping(1, 10, false, "{A}+1", 2, "ToEven");
            FormulaConfigurationValidator.Apply(item, new List<TestParameterMappingMaster>(), Parameters());
            Assert.IsNull(item.FormulaExpression);
            Assert.IsNull(item.DisplayDecimalPlaces);
            Assert.IsNull(item.RoundingMode);
        }

        [TestMethod]
        public void Calculated_Mapping_Requires_Formula_Precision_And_Rounding()
        {
            AssertThrows(Mapping(1, 30, true, " ", 2, "ToEven"));
            AssertThrows(Mapping(1, 30, true, "{TP}-{ALB}", null, "ToEven"));
            AssertThrows(Mapping(1, 30, true, "{TP}-{ALB}", -1, "ToEven"));
            AssertThrows(Mapping(1, 30, true, "{TP}-{ALB}", 11, "ToEven"));
            AssertThrows(Mapping(1, 30, true, "{TP}-{ALB}", 2, "Bankers"));
        }

        [TestMethod]
        public void Unknown_Outside_And_Inactive_References_Are_Rejected()
        {
            AssertThrows(Mapping(1, 30, true, "{MISSING}", 2, "ToEven"), "not mapped");
            AssertThrows(Mapping(1, 30, true, "{OTHER}", 2, "ToEven"), "not mapped");
            var inactive = MeasuredMap(2, 11);
            inactive.IsActive = false;
            AssertThrows(Mapping(1, 30, true, "{OFF}", 2, "ToEven"), "inactive", inactive);
        }

        [TestMethod]
        public void Circular_Dependency_Is_Rejected_And_A_Chain_Is_Accepted()
        {
            var globulin = Mapping(2, 30, true, "{TP}-{ALB}", 2, "AwayFromZero");
            var ratio = Mapping(3, 31, true, "{ALB}/{GLOB}", 2, "AwayFromZero");
            FormulaConfigurationValidator.Apply(ratio, new List<TestParameterMappingMaster> { globulin, MeasuredMap(4, 10), MeasuredMap(5, 20) }, Parameters());

            var left = Mapping(2, 30, true, "{RATIO}", 2, "ToEven");
            var right = Mapping(3, 31, true, "{GLOB}", 2, "ToEven");
            try
            {
                FormulaConfigurationValidator.Apply(left, new List<TestParameterMappingMaster> { right }, Parameters());
                Assert.Fail("Expected a circular dependency error.");
            }
            catch (InvalidOperationException ex)
            {
                StringAssert.Contains(ex.Message, "circular");
            }
        }

        [TestMethod]
        public void Validator_Does_Not_Accept_Result_Rows()
        {
            var item = Mapping(1, 30, true, "{TP}-{ALB}", 2, "ToEven");
            FormulaConfigurationValidator.Apply(item, new List<TestParameterMappingMaster> { MeasuredMap(2, 10), MeasuredMap(3, 20) }, Parameters());
            Assert.AreEqual("{TP}-{ALB}", item.FormulaExpression);
        }

        private static void AssertThrows(TestParameterMappingMaster item, string fragment = null, TestParameterMappingMaster extra = null)
        {
            var maps = new List<TestParameterMappingMaster> { MeasuredMap(8, 10), MeasuredMap(9, 20) };
            if (extra != null)
            {
                maps.Add(extra);
            }

            try
            {
                FormulaConfigurationValidator.Apply(item, maps, Parameters());
                Assert.Fail("Expected a validation error.");
            }
            catch (InvalidOperationException ex)
            {
                if (fragment != null)
                {
                    StringAssert.Contains(ex.Message, fragment);
                }
            }
        }

        private static TestParameterMappingMaster Mapping(int id, int parameterId, bool calculated, string formula, int? places, string mode)
        {
            return new TestParameterMappingMaster
            {
                Id = id,
                HisTestId = 1,
                HisParameterId = parameterId,
                IsActive = true,
                Sequence = 1,
                IsCalculated = calculated,
                FormulaExpression = formula,
                DisplayDecimalPlaces = places,
                RoundingMode = mode
            };
        }

        private static TestParameterMappingMaster MeasuredMap(int id, int parameterId)
        {
            return Mapping(id, parameterId, false, null, null, null);
        }

        private static List<HISParameterMaster> Parameters()
        {
            return new List<HISParameterMaster>
            {
                new HISParameterMaster { Id = 10, HISParamCode = "TP", HISParamUnit = "g/dL" },
                new HISParameterMaster { Id = 20, HISParamCode = "ALB", HISParamUnit = "g/dL" },
                new HISParameterMaster { Id = 11, HISParamCode = "OFF", HISParamUnit = "g/dL" },
                new HISParameterMaster { Id = 12, HISParamCode = "OTHER", HISParamUnit = "mg/dL" },
                new HISParameterMaster { Id = 30, HISParamCode = "GLOB", HISParamUnit = "g/dL" },
                new HISParameterMaster { Id = 31, HISParamCode = "RATIO", HISParamUnit = "" }
            };
        }
    }

    [TestClass]
    public class CalculatedResultPolicyTests
    {
        [TestMethod]
        public void Manual_Save_Stores_Calculated_Value_As_The_Actual_Result()
        {
            var plan = Single(Success("4.00"), null);
            Assert.IsTrue(plan.Insert);
            Assert.AreEqual("4.00", plan.ParamValue);
            Assert.AreEqual(ResultValueOrigin.LmsCalculated, plan.Origin);
            Assert.AreEqual("4.00", plan.CalculatedValue);
            Assert.IsFalse(plan.Discrepancy);
        }

        [TestMethod]
        public void Analyzer_Value_Is_Preserved_When_It_Differs()
        {
            var existing = Row("10", ResultValueOrigin.Analyzer);
            var outcome = Success("9.00");
            outcome.Discrepancy = true;
            var plan = Single(outcome, existing);
            Assert.IsFalse(plan.ParamValueChanged);
            Assert.AreEqual("10", plan.ParamValue);
            Assert.AreEqual("9.00", plan.CalculatedValue);
            Assert.IsTrue(plan.Discrepancy);
            Assert.IsTrue(plan.DiscrepancyBecameTrue);
        }

        [TestMethod]
        public void Missing_Analyzer_Parameter_Is_Inserted_From_The_Calculation()
        {
            var plan = Single(Success("3.0"), null);
            Assert.IsTrue(plan.Insert);
            Assert.AreEqual(ResultValueOrigin.LmsCalculated, plan.Origin);
        }

        [TestMethod]
        public void Failure_Clears_Only_An_Lms_Value_And_Does_Not_Clear_Analyzer_Or_Manual()
        {
            var cleared = Single(Failed("Parameter 'ALB' has no result."), Row("4", ResultValueOrigin.LmsCalculated));
            Assert.IsTrue(cleared.ParamValueChanged);
            Assert.AreEqual(string.Empty, cleared.ParamValue);
            Assert.IsNull(cleared.CalculatedValue);

            Assert.IsNull(Single(Failed("Parameter 'ALB' has no result."), null));

            var analyzer = Single(Failed("Parameter 'ALB' has no result."), Row("10", ResultValueOrigin.Analyzer));
            Assert.AreEqual("10", analyzer.ParamValue);
            Assert.IsFalse(analyzer.ParamValueChanged);

            var manual = Single(Failed("Parameter 'ALB' is not a plain number."), Row("7", ResultValueOrigin.Manual));
            Assert.AreEqual("7", manual.ParamValue);
        }

        [TestMethod]
        public void Unknown_Legacy_Value_Is_Not_Overwritten()
        {
            var plan = Single(Success("1.00"), Row("8", null));
            Assert.AreEqual("8", plan.ParamValue);
            Assert.IsFalse(plan.ParamValueChanged);
            Assert.IsFalse(plan.SetOrigin);
        }

        [TestMethod]
        public void Unchanged_Display_Value_Produces_No_Plan()
        {
            var existing = Row("4.00", ResultValueOrigin.LmsCalculated);
            existing.CalculatedValue = "4.00";
            existing.Status = CalculationStatusNames.Success;
            existing.FormulaSnapshot = "{A}+{B}";
            Assert.IsNull(Single(Success("4.00"), existing));
        }

        [TestMethod]
        public void Ambiguous_Rows_Are_Not_Updated()
        {
            var existing = Row("1", ResultValueOrigin.Analyzer);
            existing.MatchCount = 2;
            Assert.IsNull(Single(Success("2"), existing));
        }

        private static CalculatedRowPlan Single(CalculatedParameterOutcome outcome, CalculatedExistingRow existing)
        {
            var rows = existing == null ? new List<CalculatedExistingRow>() : new List<CalculatedExistingRow> { existing };
            var plans = CalculatedResultPolicy.Plan(
                new List<CalculatedParameterOutcome> { outcome },
                rows,
                new List<CalculatedParameterDefinition>
                {
                    new CalculatedParameterDefinition
                    {
                        ParameterId = 9,
                        ParameterCode = "OUT",
                        LisParamCode = "OUT",
                        Unit = "g/dL",
                        IsCalculated = true,
                        IsActive = true
                    }
                });
            return plans.Count == 0 ? null : plans[0];
        }

        private static CalculatedParameterOutcome Success(string display)
        {
            return new CalculatedParameterOutcome
            {
                ParameterId = 9,
                ParameterCode = "OUT",
                Status = CalculationStatusNames.Success,
                DisplayValue = display,
                FormulaSnapshot = "{A}+{B}"
            };
        }

        private static CalculatedParameterOutcome Failed(string message)
        {
            return new CalculatedParameterOutcome
            {
                ParameterId = 9,
                ParameterCode = "OUT",
                Status = CalculationStatusNames.Failed,
                Message = message,
                FormulaSnapshot = "{A}+{B}"
            };
        }

        private static CalculatedExistingRow Row(string value, string origin)
        {
            return new CalculatedExistingRow
            {
                DetailId = 50,
                ParameterId = 9,
                ParameterCode = "OUT",
                ParamValue = value,
                Origin = origin,
                MatchCount = 1
            };
        }
    }
}
