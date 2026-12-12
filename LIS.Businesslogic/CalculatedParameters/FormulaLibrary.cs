using LIS.DtoModel.Models;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace LIS.BusinessLogic.CalculatedParameters
{
    public static class FormulaLifecycle
    {
        public const string Active = "Active";
        public const string Retired = "Retired";
    }

    public sealed class FormulaTerm
    {
        public string Kind { get; set; }
        public int? ParameterId { get; set; }
        public string Text { get; set; }
    }

    public sealed class FormulaSampleValue
    {
        public int ParameterId { get; set; }
        public string Value { get; set; }
    }

    public sealed class FormulaComposition
    {
        public string Expression { get; set; }
        public string ReadableExpression { get; set; }
        public string TermSnapshot { get; set; }
        public List<int> InputParameterIds { get; set; }
    }

    public sealed class FormulaPreviewResult
    {
        public bool Success { get; set; }
        public string DisplayValue { get; set; }
        public string Message { get; set; }
        public string Expression { get; set; }
        public string ReadableExpression { get; set; }
    }

    /// <summary>
    /// Builds and checks reusable formulas. Does not read or write patient, sample, or result records.
    /// </summary>
    public static class FormulaLibrary
    {
        public static FormulaComposition Compose(IList<FormulaTerm> terms, int outputParameterId, IList<HISParameterMaster> parameters)
        {
            if (terms == null || terms.Count == 0)
            {
                throw new InvalidOperationException("Add at least one parameter to the formula.");
            }

            var byId = (parameters ?? new List<HISParameterMaster>())
                .Where(p => p != null)
                .GroupBy(p => p.Id)
                .ToDictionary(g => g.Key, g => g.First());

            if (outputParameterId <= 0 || !byId.ContainsKey(outputParameterId))
            {
                throw new InvalidOperationException("Choose the output parameter by name.");
            }

            var engine = new StringBuilder();
            var readable = new StringBuilder();
            var inputs = new List<int>();
            var depth = 0;
            string previous = null;
            var sawParameter = false;

            foreach (var term in terms)
            {
                if (term == null || string.IsNullOrWhiteSpace(term.Kind))
                {
                    throw new InvalidOperationException("The formula contains an empty term.");
                }

                string engineText;
                string readableText;
                var kind = term.Kind.Trim();
                if (kind.Equals("Parameter", StringComparison.OrdinalIgnoreCase))
                {
                    if (!term.ParameterId.HasValue || !byId.TryGetValue(term.ParameterId.Value, out var parameter))
                    {
                        throw new InvalidOperationException("Choose each input parameter by name.");
                    }

                    if (parameter.Id == outputParameterId)
                    {
                        throw new InvalidOperationException(Label(parameter) + " cannot be an input to its own formula.");
                    }

                    if (string.IsNullOrWhiteSpace(parameter.HISParamCode))
                    {
                        throw new InvalidOperationException(Label(parameter) + " does not have a parameter code.");
                    }

                    engineText = "{" + parameter.HISParamCode.Trim() + "}";
                    readableText = Label(parameter);
                    if (!inputs.Contains(parameter.Id))
                    {
                        inputs.Add(parameter.Id);
                    }

                    sawParameter = true;
                    RequireValueSlot(previous);
                    previous = "Value";
                }
                else if (kind.Equals("Number", StringComparison.OrdinalIgnoreCase))
                {
                    var number = (term.Text ?? string.Empty).Trim();
                    if (!DecimalRounding.TryParseInvariant(number, out var parsed))
                    {
                        throw new InvalidOperationException("Enter a plain number.");
                    }

                    engineText = parsed.ToString(CultureInfo.InvariantCulture);
                    readableText = engineText;
                    RequireValueSlot(previous);
                    previous = "Value";
                }
                else if (kind.Equals("Operator", StringComparison.OrdinalIgnoreCase))
                {
                    var op = (term.Text ?? string.Empty).Trim();
                    if (op != "+" && op != "-" && op != "*" && op != "/")
                    {
                        throw new InvalidOperationException("Use only addition, subtraction, multiplication, or division.");
                    }

                    if (previous != "Value")
                    {
                        throw new InvalidOperationException("An operator needs a value on each side.");
                    }

                    engineText = op;
                    readableText = ReadableOperator(op);
                    previous = "Operator";
                }
                else if (kind.Equals("OpenParen", StringComparison.OrdinalIgnoreCase))
                {
                    if (previous == "Value")
                    {
                        throw new InvalidOperationException("Add an operator before the opening parenthesis.");
                    }

                    depth++;
                    engineText = "(";
                    readableText = "(";
                    previous = "Open";
                }
                else if (kind.Equals("CloseParen", StringComparison.OrdinalIgnoreCase))
                {
                    if (depth == 0 || previous != "Value")
                    {
                        throw new InvalidOperationException("The parentheses are not complete.");
                    }

                    depth--;
                    engineText = ")";
                    readableText = ")";
                    previous = "Value";
                }
                else
                {
                    throw new InvalidOperationException("The formula contains an unsupported term.");
                }

                AppendTerm(engine, engineText);
                AppendTerm(readable, readableText);
            }

            if (!sawParameter)
            {
                throw new InvalidOperationException("Add at least one parameter to the formula.");
            }

            if (previous != "Value" || depth != 0)
            {
                throw new InvalidOperationException("The formula is incomplete.");
            }

            var expression = engine.ToString();
            FormulaExpression.Parse(expression);
            return new FormulaComposition
            {
                Expression = expression,
                ReadableExpression = readable.ToString(),
                TermSnapshot = JsonConvert.SerializeObject(terms),
                InputParameterIds = inputs
            };
        }

        public static bool RequiresNewVersion(
            string currentExpression,
            int currentPlaces,
            string currentMode,
            string nextExpression,
            int nextPlaces,
            string nextMode)
        {
            return !string.Equals(currentExpression ?? string.Empty, nextExpression ?? string.Empty, StringComparison.Ordinal)
                || currentPlaces != nextPlaces
                || !string.Equals(
                    DecimalRounding.CanonicalMode(currentMode),
                    DecimalRounding.CanonicalMode(nextMode),
                    StringComparison.Ordinal);
        }

        public static bool IsSelectable(string formulaStatus, string versionStatus)
        {
            return string.Equals(formulaStatus, FormulaLifecycle.Active, StringComparison.OrdinalIgnoreCase)
                && string.Equals(versionStatus, FormulaLifecycle.Active, StringComparison.OrdinalIgnoreCase);
        }

        public static void EnsureVersionCanBeDeleted(int mappingReferenceCount)
        {
            if (mappingReferenceCount > 0)
            {
                throw new InvalidOperationException(
                    "This formula version is used by a test parameter mapping and cannot be deleted.");
            }
        }

        public static void ApplyToMapping(
            TestParameterMappingMaster item,
            TestParameterMappingMaster existing,
            CalculatedFormula formula,
            CalculatedFormulaVersion version)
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

            if (version != null)
            {
                if (formula == null)
                {
                    throw new InvalidOperationException("The selected formula was not found.");
                }

                if (formula.OutputParameterId != item.HisParameterId)
                {
                    throw new InvalidOperationException("The selected formula does not calculate this parameter.");
                }

                var alreadySelected = existing != null && existing.FormulaVersionId == version.Id;
                if (!alreadySelected && !IsSelectable(formula.Status, version.Status))
                {
                    throw new InvalidOperationException("This formula is retired and cannot be selected.");
                }

                item.FormulaExpression = version.FormulaExpression;
                item.DisplayDecimalPlaces = version.DisplayDecimalPlaces;
                item.RoundingMode = version.RoundingMode;
                item.FormulaVersionId = version.Id;
                return;
            }

            if (existing != null
                && existing.IsCalculated
                && !string.IsNullOrWhiteSpace(existing.FormulaExpression))
            {
                item.FormulaExpression = existing.FormulaExpression;
                item.DisplayDecimalPlaces = existing.DisplayDecimalPlaces;
                item.RoundingMode = existing.RoundingMode;
                item.FormulaVersionId = existing.FormulaVersionId;
                return;
            }

            throw new InvalidOperationException("Select a calculated parameter formula.");
        }

        public static FormulaPreviewResult Preview(
            IList<FormulaTerm> terms,
            int outputParameterId,
            int decimalPlaces,
            string roundingMode,
            IList<HISParameterMaster> parameters,
            IList<FormulaSampleValue> samples)
        {
            FormulaComposition composition;
            try
            {
                composition = Compose(terms, outputParameterId, parameters);
                if (decimalPlaces < 0
                    || decimalPlaces > RoundingModeNames.MaxDisplayDecimalPlaces
                    || DecimalRounding.CanonicalMode(roundingMode) == null)
                {
                    return Failed(composition, "Decimal places must be a whole number from 0 to "
                        + RoundingModeNames.MaxDisplayDecimalPlaces + " and a supported rounding mode is required.");
                }
            }
            catch (InvalidOperationException ex)
            {
                return new FormulaPreviewResult { Success = false, Message = ex.Message };
            }
            catch (FormulaParseException ex)
            {
                return new FormulaPreviewResult { Success = false, Message = ex.Message };
            }

            var byId = parameters.Where(p => p != null).GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());
            var definitions = new List<CalculatedParameterDefinition>
            {
                new CalculatedParameterDefinition
                {
                    ParameterId = outputParameterId,
                    ParameterCode = byId[outputParameterId].HISParamCode,
                    IsActive = true,
                    IsCalculated = true,
                    FormulaExpression = composition.Expression,
                    DisplayDecimalPlaces = decimalPlaces,
                    RoundingMode = roundingMode
                }
            };
            var inputs = new List<CalculatedInputValue>();
            foreach (var parameterId in composition.InputParameterIds)
            {
                var parameter = byId[parameterId];
                definitions.Add(new CalculatedParameterDefinition
                {
                    ParameterId = parameter.Id,
                    ParameterCode = parameter.HISParamCode,
                    IsActive = true
                });
                var sample = (samples ?? new List<FormulaSampleValue>())
                    .FirstOrDefault(s => s != null && s.ParameterId == parameterId);
                inputs.Add(new CalculatedInputValue
                {
                    ParameterId = parameter.Id,
                    ParameterCode = parameter.HISParamCode,
                    Values = new List<string> { sample == null ? null : sample.Value }
                });
            }

            var outcome = CalculatedParameterEngine.Evaluate(definitions, inputs)
                .FirstOrDefault(o => o.ParameterId == outputParameterId);
            if (outcome == null || outcome.Status != CalculationStatusNames.Success)
            {
                return Failed(composition, outcome == null ? "The formula could not be calculated." : outcome.Message);
            }

            return new FormulaPreviewResult
            {
                Success = true,
                DisplayValue = outcome.DisplayValue,
                Expression = composition.Expression,
                ReadableExpression = composition.ReadableExpression
            };
        }

        public static string ToReadable(string expression, IList<HISParameterMaster> parameters)
        {
            if (string.IsNullOrWhiteSpace(expression))
            {
                return string.Empty;
            }

            var text = expression;
            foreach (var parameter in (parameters ?? new List<HISParameterMaster>()).Where(p => p != null && !string.IsNullOrWhiteSpace(p.HISParamCode)))
            {
                text = ReplaceCode(text, parameter.HISParamCode.Trim(), Label(parameter));
            }

            return text
                .Replace(" / ", " ÷ ")
                .Replace(" * ", " × ")
                .Replace(" - ", " − ");
        }

        public static string Label(HISParameterMaster parameter)
        {
            if (parameter == null)
            {
                return string.Empty;
            }

            var name = (parameter.HISParamDescription ?? string.Empty).Trim();
            return name.Length == 0 ? (parameter.HISParamCode ?? string.Empty).Trim() : name;
        }

        public static string ChoiceLabel(HISParameterMaster parameter, IList<HISParameterMaster> all)
        {
            var name = Label(parameter);
            var duplicates = (all ?? new List<HISParameterMaster>()).Count(p =>
                p != null && string.Equals(Label(p), name, StringComparison.OrdinalIgnoreCase));
            if (duplicates < 2)
            {
                return string.IsNullOrWhiteSpace(parameter?.HISParamUnit)
                    ? name
                    : name + " (" + parameter.HISParamUnit.Trim() + ")";
            }

            var code = parameter == null ? string.Empty : (parameter.HISParamCode ?? string.Empty).Trim();
            var unit = parameter == null ? string.Empty : (parameter.HISParamUnit ?? string.Empty).Trim();
            var suffix = string.Join(", ", new[] { code, unit }.Where(s => s.Length > 0));
            return suffix.Length == 0 ? name : name + " (" + suffix + ")";
        }

        private static FormulaPreviewResult Failed(FormulaComposition composition, string message)
        {
            return new FormulaPreviewResult
            {
                Success = false,
                Message = message,
                Expression = composition == null ? null : composition.Expression,
                ReadableExpression = composition == null ? null : composition.ReadableExpression
            };
        }

        private static void RequireValueSlot(string previous)
        {
            if (previous == "Value")
            {
                throw new InvalidOperationException("Add an operator between values.");
            }
        }

        private static void AppendTerm(StringBuilder builder, string text)
        {
            if (builder.Length > 0 && text != ")" && builder[builder.Length - 1] != '(')
            {
                builder.Append(' ');
            }

            builder.Append(text);
        }

        private static string ReadableOperator(string op)
        {
            switch (op)
            {
                case "-": return "−";
                case "*": return "×";
                case "/": return "÷";
                default: return "+";
            }
        }

        private static string ReplaceCode(string expression, string code, string label)
        {
            var token = "{" + code + "}";
            var result = new StringBuilder();
            var index = 0;
            while (index < expression.Length)
            {
                var found = expression.IndexOf(token, index, StringComparison.OrdinalIgnoreCase);
                if (found < 0)
                {
                    result.Append(expression.Substring(index));
                    break;
                }

                result.Append(expression.Substring(index, found - index));
                result.Append(label);
                index = found + token.Length;
            }

            return result.ToString();
        }
    }
}
