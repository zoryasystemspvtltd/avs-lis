using LIS.DtoModel.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LIS.BusinessLogic.CalculatedParameters
{
    /// <summary>
    /// Technical validation of a Pathologist-supplied formula. This is not clinical approval.
    /// </summary>
    public static class FormulaConfigurationValidator
    {
        public static void Apply(
            TestParameterMappingMaster item,
            IList<TestParameterMappingMaster> testMappings,
            IList<HISParameterMaster> parameters)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            if (!item.IsCalculated)
            {
                item.FormulaExpression = null;
                item.DisplayDecimalPlaces = null;
                item.RoundingMode = null;
                item.FormulaVersionId = null;
                return;
            }

            item.FormulaExpression = (item.FormulaExpression ?? string.Empty).Trim();
            if (item.FormulaExpression.Length == 0)
            {
                throw new InvalidOperationException("A calculated parameter requires the formula supplied by the Pathologist.");
            }

            if (!item.DisplayDecimalPlaces.HasValue
                || item.DisplayDecimalPlaces.Value < 0
                || item.DisplayDecimalPlaces.Value > RoundingModeNames.MaxDisplayDecimalPlaces)
            {
                throw new InvalidOperationException(
                    "Decimal places must be a whole number from 0 to " + RoundingModeNames.MaxDisplayDecimalPlaces + ".");
            }

            var mode = DecimalRounding.CanonicalMode(item.RoundingMode);
            if (mode == null)
            {
                throw new InvalidOperationException(
                    "Rounding mode must be one of: " + string.Join(", ", RoundingModeNames.All) + ".");
            }

            item.RoundingMode = mode;

            try
            {
                FormulaExpression.Parse(item.FormulaExpression);
            }
            catch (FormulaParseException ex)
            {
                throw new InvalidOperationException(ex.Message);
            }

            var references = FormulaExpression.GetReferences(item.FormulaExpression);
            if (references.Count == 0)
            {
                throw new InvalidOperationException("Formula must reference at least one parameter mapped to this test.");
            }

            var mappings = (testMappings ?? new List<TestParameterMappingMaster>())
                .Where(m => m != null && m.HisTestId == item.HisTestId && m.Id != item.Id)
                .ToList();
            mappings.Add(item);

            var parametersById = (parameters ?? new List<HISParameterMaster>())
                .Where(p => p != null)
                .GroupBy(p => p.Id)
                .ToDictionary(g => g.Key, g => g.First());

            foreach (var code in references)
            {
                var match = FindMapping(mappings, parametersById, code);
                var referenced = FindParameter(parametersById, code);
                var label = referenced == null ? code : FormulaLibrary.Label(referenced);
                if (match == null)
                {
                    throw new InvalidOperationException(label + " is not mapped to this test.");
                }

                if (!match.IsActive)
                {
                    throw new InvalidOperationException(label + " is inactive on this test.");
                }

                if (match.HisParameterId == item.HisParameterId)
                {
                    throw new InvalidOperationException(label + " cannot be an input to its own formula.");
                }
            }

            EnsureNoCycle(mappings, parametersById);
        }

        private static void EnsureNoCycle(
            IList<TestParameterMappingMaster> mappings,
            IDictionary<int, HISParameterMaster> parametersById)
        {
            var calculated = mappings.Where(m => m.IsActive && m.IsCalculated).ToList();
            var visiting = new HashSet<int>();
            var visited = new HashSet<int>();

            foreach (var mapping in calculated)
            {
                if (!Visit(mapping, calculated, parametersById, visiting, visited))
                {
                    throw new InvalidOperationException(
                        "Formula configuration contains a circular dependency and was not saved.");
                }
            }
        }

        private static bool Visit(
            TestParameterMappingMaster mapping,
            IList<TestParameterMappingMaster> calculated,
            IDictionary<int, HISParameterMaster> parametersById,
            HashSet<int> visiting,
            HashSet<int> visited)
        {
            var key = mapping.HisParameterId;
            if (visited.Contains(key))
            {
                return true;
            }

            if (!visiting.Add(key))
            {
                return false;
            }

            IList<string> references;
            try
            {
                references = FormulaExpression.GetReferences(mapping.FormulaExpression);
            }
            catch (FormulaParseException ex)
            {
                throw new InvalidOperationException(ex.Message);
            }

            foreach (var code in references)
            {
                var target = FindMapping(calculated, parametersById, code);
                if (target == null)
                {
                    continue;
                }

                if (!Visit(target, calculated, parametersById, visiting, visited))
                {
                    return false;
                }
            }

            visiting.Remove(key);
            visited.Add(key);
            return true;
        }

        private static TestParameterMappingMaster FindMapping(
            IList<TestParameterMappingMaster> mappings,
            IDictionary<int, HISParameterMaster> parametersById,
            string code)
        {
            foreach (var mapping in mappings)
            {
                HISParameterMaster parameter;
                if (!parametersById.TryGetValue(mapping.HisParameterId, out parameter) || parameter == null)
                {
                    continue;
                }

                if (string.Equals(parameter.HISParamCode, code, StringComparison.OrdinalIgnoreCase))
                {
                    return mapping;
                }
            }

            return null;
        }

        private static HISParameterMaster FindParameter(
            IDictionary<int, HISParameterMaster> parametersById,
            string code)
        {
            foreach (var parameter in parametersById.Values)
            {
                if (parameter != null
                    && string.Equals(parameter.HISParamCode, code, StringComparison.OrdinalIgnoreCase))
                {
                    return parameter;
                }
            }

            return null;
        }
    }
}
