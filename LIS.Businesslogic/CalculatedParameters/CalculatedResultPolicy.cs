using System;
using System.Collections.Generic;
using System.Linq;

namespace LIS.BusinessLogic.CalculatedParameters
{
    public sealed class CalculatedExistingRow
    {
        public long DetailId { get; set; }
        public int ParameterId { get; set; }
        public string ParameterCode { get; set; }
        public string ParamValue { get; set; }
        public string Origin { get; set; }
        public string CalculatedValue { get; set; }
        public string Status { get; set; }
        public string Message { get; set; }
        public string FormulaSnapshot { get; set; }
        public bool Discrepancy { get; set; }
        public int MatchCount { get; set; }
    }

    public sealed class CalculatedRowPlan
    {
        public bool Insert { get; set; }
        public bool Update { get; set; }
        public long DetailId { get; set; }
        public int ParameterId { get; set; }
        public string ParameterCode { get; set; }
        public string LisParamCode { get; set; }
        public string Unit { get; set; }
        public string ParamValue { get; set; }
        public bool ParamValueChanged { get; set; }
        public bool SetOrigin { get; set; }
        public string Origin { get; set; }
        public string CalculatedValue { get; set; }
        public string Status { get; set; }
        public string Message { get; set; }
        public string FormulaSnapshot { get; set; }
        public bool Discrepancy { get; set; }
        public bool DiscrepancyBecameTrue { get; set; }
    }

    /// <summary>
    /// Decides what may be written. Analyzer and unknown non-empty actual values are never replaced.
    /// </summary>
    public static class CalculatedResultPolicy
    {
        public static IList<CalculatedRowPlan> Plan(
            IList<CalculatedParameterOutcome> outcomes,
            IList<CalculatedExistingRow> rows,
            IList<CalculatedParameterDefinition> definitions)
        {
            var plans = new List<CalculatedRowPlan>();
            foreach (var outcome in outcomes ?? new List<CalculatedParameterOutcome>())
            {
                if (outcome == null)
                {
                    continue;
                }

                var definition = (definitions ?? new List<CalculatedParameterDefinition>())
                    .FirstOrDefault(d => d.ParameterId == outcome.ParameterId);
                var matches = (rows ?? new List<CalculatedExistingRow>())
                    .Where(r => r.ParameterId == outcome.ParameterId
                        || string.Equals(r.ParameterCode, outcome.ParameterCode, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (matches.Count > 1 || matches.Any(r => r.MatchCount > 1))
                {
                    continue;
                }

                var existing = matches.FirstOrDefault();
                var plan = Build(outcome, existing, definition);
                if (plan != null)
                {
                    plans.Add(plan);
                }
            }

            return plans;
        }

        private static CalculatedRowPlan Build(
            CalculatedParameterOutcome outcome,
            CalculatedExistingRow existing,
            CalculatedParameterDefinition definition)
        {
            var origin = existing == null ? null : existing.Origin;
            var current = existing == null ? null : existing.ParamValue;
            var hasValue = !string.IsNullOrWhiteSpace(current);
            var isAnalyzer = string.Equals(origin, ResultValueOrigin.Analyzer, StringComparison.OrdinalIgnoreCase);
            var isLms = string.Equals(origin, ResultValueOrigin.LmsCalculated, StringComparison.OrdinalIgnoreCase);
            var isManual = string.Equals(origin, ResultValueOrigin.Manual, StringComparison.OrdinalIgnoreCase);
            var isUnknown = string.IsNullOrWhiteSpace(origin);
            var success = string.Equals(outcome.Status, CalculationStatusNames.Success, StringComparison.Ordinal);

            string nextValue = current;
            var changed = false;
            var setOrigin = false;
            var nextOrigin = origin;

            if (isAnalyzer || isManual || (isUnknown && hasValue))
            {
                nextValue = current;
            }
            else if (!success)
            {
                if (isLms && hasValue)
                {
                    nextValue = string.Empty;
                    changed = true;
                }
            }
            else if (!hasValue || isLms || isUnknown)
            {
                if (!string.Equals(current ?? string.Empty, outcome.DisplayValue ?? string.Empty, StringComparison.Ordinal))
                {
                    nextValue = outcome.DisplayValue;
                    changed = true;
                }

                if (!isLms)
                {
                    setOrigin = true;
                    nextOrigin = ResultValueOrigin.LmsCalculated;
                }
            }

            var discrepancy = success && isAnalyzer && outcome.Discrepancy;
            var calculatedValue = success ? outcome.DisplayValue : null;
            var status = outcome.Status;
            var message = outcome.Message;
            var snapshot = outcome.FormulaSnapshot;

            var metadataChanged = existing == null
                || !string.Equals(existing.CalculatedValue ?? string.Empty, calculatedValue ?? string.Empty, StringComparison.Ordinal)
                || !string.Equals(existing.Status ?? string.Empty, status ?? string.Empty, StringComparison.Ordinal)
                || !string.Equals(existing.Message ?? string.Empty, message ?? string.Empty, StringComparison.Ordinal)
                || !string.Equals(existing.FormulaSnapshot ?? string.Empty, snapshot ?? string.Empty, StringComparison.Ordinal)
                || existing.Discrepancy != discrepancy
                || changed
                || setOrigin;

            if (existing == null && !success)
            {
                return null;
            }

            if (existing == null && string.IsNullOrWhiteSpace(nextValue))
            {
                return null;
            }

            if (!metadataChanged && !changed)
            {
                return null;
            }

            return new CalculatedRowPlan
            {
                Insert = existing == null,
                Update = existing != null,
                DetailId = existing == null ? 0 : existing.DetailId,
                ParameterId = outcome.ParameterId,
                ParameterCode = outcome.ParameterCode,
                LisParamCode = definition == null ? outcome.ParameterCode : (definition.LisParamCode ?? definition.ParameterCode),
                Unit = definition == null ? null : definition.Unit,
                ParamValue = nextValue,
                ParamValueChanged = changed,
                SetOrigin = setOrigin || (existing == null && success),
                Origin = existing == null ? ResultValueOrigin.LmsCalculated : nextOrigin,
                CalculatedValue = calculatedValue,
                Status = status,
                Message = message,
                FormulaSnapshot = snapshot,
                Discrepancy = discrepancy,
                DiscrepancyBecameTrue = discrepancy && (existing == null || !existing.Discrepancy)
            };
        }
    }
}
