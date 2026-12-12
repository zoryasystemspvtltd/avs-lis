using System;
using System.Collections.Generic;
using System.Linq;

namespace LIS.BusinessLogic.CalculatedParameters
{
    public sealed class CalculatedParameterDefinition
    {
        public int ParameterId { get; set; }
        public string ParameterCode { get; set; }
        public string ParameterName { get; set; }
        public string Unit { get; set; }
        public string LisParamCode { get; set; }
        public bool IsActive { get; set; }
        public bool IsCalculated { get; set; }
        public string FormulaExpression { get; set; }
        public int? DisplayDecimalPlaces { get; set; }
        public string RoundingMode { get; set; }
    }

    public sealed class CalculatedInputValue
    {
        public int ParameterId { get; set; }
        public string ParameterCode { get; set; }
        public List<string> Values { get; set; }
        public string Origin { get; set; }
    }

    public sealed class CalculatedParameterOutcome
    {
        public int ParameterId { get; set; }
        public string ParameterCode { get; set; }
        public string Status { get; set; }
        public string Message { get; set; }
        public string DisplayValue { get; set; }
        public decimal? UnroundedValue { get; set; }
        public string FormulaSnapshot { get; set; }
        public bool Discrepancy { get; set; }
    }

    /// <summary>
    /// Pure calculation. Does not read or write the database.
    /// </summary>
    public static class CalculatedParameterEngine
    {
        public static IList<CalculatedParameterOutcome> Evaluate(
            IList<CalculatedParameterDefinition> definitions,
            IList<CalculatedInputValue> inputs)
        {
            var defs = (definitions ?? new List<CalculatedParameterDefinition>())
                .Where(d => d != null && d.IsActive)
                .ToList();
            var inputList = inputs ?? new List<CalculatedInputValue>();
            var calculated = defs.Where(d => d.IsCalculated).ToList();
            var order = Order(calculated);
            var unrounded = new Dictionary<int, decimal>();
            var outcomes = new List<CalculatedParameterOutcome>();

            foreach (var definition in order)
            {
                outcomes.Add(EvaluateOne(definition, defs, inputList, unrounded));
            }

            return outcomes;
        }

        private static CalculatedParameterOutcome EvaluateOne(
            CalculatedParameterDefinition definition,
            IList<CalculatedParameterDefinition> definitions,
            IList<CalculatedInputValue> inputs,
            IDictionary<int, decimal> unrounded)
        {
            var outcome = new CalculatedParameterOutcome
            {
                ParameterId = definition.ParameterId,
                ParameterCode = definition.ParameterCode,
                FormulaSnapshot = definition.FormulaExpression,
                Status = CalculationStatusNames.Failed
            };

            if (!definition.DisplayDecimalPlaces.HasValue || string.IsNullOrWhiteSpace(definition.RoundingMode))
            {
                outcome.Message = "Decimal places and rounding mode must be configured before this parameter can be calculated.";
                return outcome;
            }

            IList<string> references;
            try
            {
                references = FormulaExpression.GetReferences(definition.FormulaExpression);
            }
            catch (FormulaParseException ex)
            {
                outcome.Message = ex.Message;
                return outcome;
            }

            var values = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            foreach (var code in references)
            {
                var source = definitions.FirstOrDefault(d =>
                    string.Equals(d.ParameterCode, code, StringComparison.OrdinalIgnoreCase));
                if (source == null || !source.IsActive)
                {
                    outcome.Message = "Parameter '" + code + "' is not an active parameter on this test.";
                    return outcome;
                }

                if (source.IsCalculated)
                {
                    decimal calculated;
                    if (!unrounded.TryGetValue(source.ParameterId, out calculated))
                    {
                        outcome.Message = "Parameter '" + code + "' could not be calculated.";
                        return outcome;
                    }

                    values[code] = calculated;
                    continue;
                }

                var input = inputs.FirstOrDefault(v =>
                    v.ParameterId == source.ParameterId
                    || string.Equals(v.ParameterCode, code, StringComparison.OrdinalIgnoreCase));
                var rawValues = input == null || input.Values == null
                    ? new List<string>()
                    : input.Values.Where(v => !string.IsNullOrWhiteSpace(v)).ToList();
                if (rawValues.Count == 0)
                {
                    outcome.Message = "Parameter '" + code + "' has no result.";
                    return outcome;
                }

                if (rawValues.Count > 1)
                {
                    outcome.Message = "Parameter '" + code + "' has more than one stored result, so it was not used.";
                    return outcome;
                }

                decimal parsed;
                if (!DecimalRounding.TryParseInvariant(rawValues[0], out parsed))
                {
                    outcome.Message = "Parameter '" + code + "' is not a plain number.";
                    return outcome;
                }

                values[code] = parsed;
            }

            decimal raw;
            try
            {
                raw = FormulaExpression.Evaluate(definition.FormulaExpression, values);
            }
            catch (FormulaEvaluationException ex)
            {
                outcome.Message = ex.Message;
                return outcome;
            }
            catch (OverflowException)
            {
                outcome.Message = "Calculation overflow.";
                return outcome;
            }

            try
            {
                outcome.UnroundedValue = raw;
                outcome.DisplayValue = DecimalRounding.Format(
                    raw,
                    definition.DisplayDecimalPlaces.Value,
                    definition.RoundingMode);
                outcome.Status = CalculationStatusNames.Success;
                outcome.Message = null;
                unrounded[definition.ParameterId] = raw;
                outcome.Discrepancy = IsDiscrepancy(definition, inputs, outcome.DisplayValue);
            }
            catch (OverflowException)
            {
                outcome.Message = "Calculation overflow.";
                outcome.UnroundedValue = null;
                outcome.DisplayValue = null;
            }
            catch (ArgumentException ex)
            {
                outcome.Message = ex.Message;
            }

            return outcome;
        }

        private static bool IsDiscrepancy(
            CalculatedParameterDefinition definition,
            IList<CalculatedInputValue> inputs,
            string displayValue)
        {
            var own = inputs.FirstOrDefault(v =>
                v.ParameterId == definition.ParameterId
                || string.Equals(v.ParameterCode, definition.ParameterCode, StringComparison.OrdinalIgnoreCase));
            if (own == null || !string.Equals(own.Origin, ResultValueOrigin.Analyzer, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var actuals = own.Values == null
                ? new List<string>()
                : own.Values.Where(v => !string.IsNullOrWhiteSpace(v)).ToList();
            if (actuals.Count != 1)
            {
                return false;
            }

            decimal actual;
            if (!DecimalRounding.TryParseInvariant(actuals[0], out actual))
            {
                return true;
            }

            var actualDisplay = DecimalRounding.Format(
                actual,
                definition.DisplayDecimalPlaces.Value,
                definition.RoundingMode);
            return !string.Equals(actualDisplay, displayValue, StringComparison.Ordinal);
        }

        private static IList<CalculatedParameterDefinition> Order(IList<CalculatedParameterDefinition> calculated)
        {
            var pending = calculated.ToList();
            var ordered = new List<CalculatedParameterDefinition>();
            var ready = new HashSet<int>();

            while (pending.Count > 0)
            {
                CalculatedParameterDefinition next = null;
                foreach (var candidate in pending)
                {
                    if (DependenciesReady(candidate, calculated, ready))
                    {
                        next = candidate;
                        break;
                    }
                }

                if (next == null)
                {
                    foreach (var blocked in pending)
                    {
                        ordered.Add(blocked);
                    }

                    break;
                }

                ordered.Add(next);
                ready.Add(next.ParameterId);
                pending.Remove(next);
            }

            return ordered;
        }

        private static bool DependenciesReady(
            CalculatedParameterDefinition candidate,
            IList<CalculatedParameterDefinition> calculated,
            HashSet<int> ready)
        {
            IList<string> references;
            try
            {
                references = FormulaExpression.GetReferences(candidate.FormulaExpression);
            }
            catch (FormulaParseException)
            {
                return true;
            }

            foreach (var code in references)
            {
                var dependency = calculated.FirstOrDefault(d =>
                    string.Equals(d.ParameterCode, code, StringComparison.OrdinalIgnoreCase));
                if (dependency != null && !ready.Contains(dependency.ParameterId))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
