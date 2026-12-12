using LIS.BusinessLogic.CalculatedParameters;
using LIS.BusinessLogic.Helper;
using LIS.DtoModel.Models;
using LIS.DtoModel.Models.TestResultEdit;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace LIS.BusinessLogic
{
    public partial class TestResultEditManager
    {
        public TestResultEditPreviewResult Preview(TestResultEditPreviewRequest request)
        {
            if (request == null || request.TestRequestId <= 0)
            {
                throw new ArgumentException("Test request is required.");
            }

            var testRequest = requestRepo.Get(request.TestRequestId);
            if (testRequest == null)
            {
                throw new InvalidOperationException("Test request not found.");
            }

            var patient = patientRepo.Get(testRequest.PatientId);
            var allParams = parameterRepo.Get().ToList();
            var allRanges = rangeRepo.Get().ToList();
            var canEdit = CanEditStatus(testRequest.ReportStatus, false);
            var result = resultRepo.Get(res => res.TestRequestId == testRequest.Id)
                .OrderByDescending(res => res.Id)
                .FirstOrDefault();
            var details = result == null
                ? new List<TestResultDetails>()
                : detailRepo.Get(d => d.TestResultId == result.Id).ToList();
            var rows = ComposeParameterRows(details, testRequest.HISTestCode, patient, allParams, allRanges, canEdit);

            if (!canEdit)
            {
                return new TestResultEditPreviewResult
                {
                    TestRequestId = testRequest.Id,
                    Parameters = rows
                };
            }

            var definitions = BuildDefinitions(testRequest.HISTestCode, allParams);
            var inputs = BuildInputs(details, definitions);
            OverlayPostedMeasuredValues(inputs, definitions, request.Parameters, blankClearsPreview: true);
            ApplyOutcomes(rows, CalculatedParameterEngine.Evaluate(definitions, inputs));

            return new TestResultEditPreviewResult
            {
                TestRequestId = testRequest.Id,
                Parameters = rows
            };
        }

        private bool InsertPostedMeasuredRows(
            TestResultEditSaveRequest request,
            TestRequestDetail testRequest,
            long resultId,
            HashSet<string> calculatedCodes,
            string editor,
            DateTime now,
            StringBuilder auditLog)
        {
            if (request?.Parameters == null)
            {
                return false;
            }

            var allParams = parameterRepo.Get().ToList();
            var existing = detailRepo.Get(d => d.TestResultId == resultId).ToList();
            var changed = false;
            foreach (var change in request.Parameters)
            {
                if (change == null || string.IsNullOrWhiteSpace(change.ResultValue))
                {
                    continue;
                }

                if (IsCalculatedCode(calculatedCodes, change.ParameterCode))
                {
                    continue;
                }

                if (change.DetailId > 0 && existing.Any(d => d.Id == change.DetailId))
                {
                    continue;
                }

                var paramMaster = FindParameterMaster(allParams, testRequest.HISTestCode, change.ParameterCode);
                if (paramMaster == null || IsCalculatedCode(calculatedCodes, paramMaster.HISParamCode))
                {
                    continue;
                }

                if (existing.Any(d => DetailMatchesParameter(d, paramMaster)))
                {
                    continue;
                }

                var code = paramMaster.LISParamCode ?? paramMaster.HISParamCode ?? change.ParameterCode;
                var value = change.ResultValue.Trim();
                detailRepo.Add(new TestResultDetails
                {
                    LISParamCode = code,
                    HISParamCode = paramMaster.HISParamCode ?? change.ParameterCode,
                    ParamValue = value,
                    ParamUnit = paramMaster.HISParamUnit,
                    ResultOrigin = ResultValueOrigin.Manual,
                    TestResultId = resultId,
                    CreatedBy = editor,
                    CreatedOn = now
                });
                auditLog.AppendFormat("[{0:dd/MM/yyyy HH:mm}] {1} edited {2}: '' → '{3}'<br>", now, editor, code, value);
                changed = true;
            }

            return changed;
        }

        private bool ApplyCalculatedResults(
            TestRequestDetail testRequest,
            long resultId,
            string editor,
            DateTime now,
            StringBuilder auditLog)
        {
            if (testRequest == null || resultId <= 0 || !CanEditStatus(testRequest.ReportStatus, false))
            {
                return false;
            }

            var allParams = parameterRepo.Get().ToList();
            var definitions = BuildDefinitions(testRequest.HISTestCode, allParams);
            if (!definitions.Any(d => d.IsCalculated))
            {
                return false;
            }

            var details = detailRepo.Get(d => d.TestResultId == resultId).ToList();
            var inputs = BuildInputs(details, definitions);
            var outcomes = CalculatedParameterEngine.Evaluate(definitions, inputs);
            var plans = CalculatedResultPolicy.Plan(outcomes, ToExistingRows(details, definitions), definitions);
            var valueChanged = false;
            var calculatedOn = OperationalDateTime.GetFacilityNow();

            foreach (var plan in plans)
            {
                if (plan.Insert)
                {
                    detailRepo.Add(new TestResultDetails
                    {
                        TestResultId = resultId,
                        LISParamCode = plan.LisParamCode,
                        HISParamCode = plan.ParameterCode,
                        ParamValue = plan.ParamValue,
                        ParamUnit = plan.Unit,
                        ResultOrigin = plan.Origin,
                        CalculatedValue = plan.CalculatedValue,
                        FormulaSnapshot = plan.FormulaSnapshot,
                        CalculationStatus = plan.Status,
                        CalculationMessage = plan.Message,
                        CalculatedOn = calculatedOn,
                        HasCalculationDiscrepancy = plan.Discrepancy,
                        CreatedBy = editor,
                        CreatedOn = now
                    });
                }
                else
                {
                    var detail = details.FirstOrDefault(d => d.Id == plan.DetailId);
                    if (detail == null)
                    {
                        continue;
                    }

                    if (plan.ParamValueChanged)
                    {
                        detail.ParamValue = plan.ParamValue;
                    }

                    if (plan.SetOrigin)
                    {
                        detail.ResultOrigin = plan.Origin;
                    }

                    detail.CalculatedValue = plan.CalculatedValue;
                    detail.FormulaSnapshot = plan.FormulaSnapshot;
                    detail.CalculationStatus = plan.Status;
                    detail.CalculationMessage = plan.Message;
                    detail.CalculatedOn = calculatedOn;
                    detail.HasCalculationDiscrepancy = plan.Discrepancy;
                    detailRepo.Update(detail);
                }

                if (plan.ParamValueChanged)
                {
                    valueChanged = true;
                    auditLog.AppendFormat(
                        "[{0:dd/MM/yyyy HH:mm}] {1} calculated {2}: '{3}'<br>",
                        now,
                        editor,
                        plan.ParameterCode,
                        plan.ParamValue ?? string.Empty);
                    logger.LogInfo($"TestResultEdit calculated Sample={testRequest.SampleNo} Param={plan.ParameterCode} Value={plan.ParamValue} By={editor}");
                }

                if (plan.DiscrepancyBecameTrue)
                {
                    auditLog.AppendFormat(
                        "[{0:dd/MM/yyyy HH:mm}] {1} noted analyzer value for {2} differs from the calculated value.<br>",
                        now,
                        editor,
                        plan.ParameterCode);
                    logger.LogInfo($"TestResultEdit discrepancy Sample={testRequest.SampleNo} Param={plan.ParameterCode} By={editor}");
                }
            }

            return valueChanged;
        }

        private IList<TestResultEditParameterDto> ComposeParameterRows(
            IList<TestResultDetails> details,
            string testCode,
            PatientDetail patient,
            List<HISParameterMaster> allParams,
            List<HISParameterRangMaster> allRanges,
            bool canEdit)
        {
            var orderedParams = ResolveParametersForTest(testCode, allParams);
            var definitions = BuildDefinitions(testCode, allParams).ToDictionary(d => d.ParameterId);
            var unused = new List<TestResultDetails>(details ?? new List<TestResultDetails>());
            var list = new List<TestResultEditParameterDto>();

            foreach (var paramMaster in orderedParams)
            {
                var matches = unused.Where(d => DetailMatchesParameter(d, paramMaster)).ToList();
                foreach (var match in matches)
                {
                    unused.Remove(match);
                }

                CalculatedParameterDefinition definition;
                definitions.TryGetValue(paramMaster.Id, out definition);
                var isCalculated = definition != null && definition.IsCalculated;
                var detail = matches.OrderBy(d => d.Id).FirstOrDefault();
                var dto = ToParameterDto(detail, paramMaster, patient, allRanges, canEdit && !isCalculated);
                dto.IsCalculated = isCalculated;
                if (isCalculated)
                {
                    dto.IsEditable = false;
                }

                if (matches.Count > 1)
                {
                    dto.CalculationMessage = "More than one result is stored for this parameter, so it was not used in calculation.";
                    dto.CalculationStatus = CalculationStatusNames.Failed;
                }

                list.Add(dto);
            }

            foreach (var orphan in unused.OrderBy(d => d.Id))
            {
                list.Add(ToParameterDto(orphan, null, patient, allRanges, canEdit));
            }

            return list;
        }

        private TestResultEditParameterDto ToParameterDto(
            TestResultDetails detail,
            HISParameterMaster paramMaster,
            PatientDetail patient,
            IEnumerable<HISParameterRangMaster> allRanges,
            bool canEdit)
        {
            var value = detail == null ? string.Empty : detail.ParamValue;
            TestResultRangeEvaluator.Apply(value, paramMaster, patient, allRanges, out var refRange, out var flag, out var isAbnormal);
            return new TestResultEditParameterDto
            {
                DetailId = detail == null ? 0 : detail.Id,
                ParameterCode = paramMaster?.HISParamCode ?? detail?.HISParamCode ?? detail?.LISParamCode,
                ParameterName = paramMaster?.HISParamDescription ?? detail?.LISParamCode,
                ResultValue = value,
                Unit = detail != null && !string.IsNullOrWhiteSpace(detail.ParamUnit) ? detail.ParamUnit : paramMaster?.HISParamUnit,
                ReferenceRange = refRange,
                Flag = flag,
                IsAbnormal = isAbnormal,
                Method = paramMaster?.HISParamMethod,
                IsEditable = canEdit,
                CalculatedValue = detail?.CalculatedValue,
                CalculationStatus = detail?.CalculationStatus,
                CalculationMessage = detail?.CalculationMessage,
                FormulaSnapshot = detail?.FormulaSnapshot,
                ResultOrigin = detail?.ResultOrigin,
                HasDiscrepancy = detail != null && detail.HasCalculationDiscrepancy == true
            };
        }

        private static void ApplyOutcomes(IList<TestResultEditParameterDto> rows, IList<CalculatedParameterOutcome> outcomes)
        {
            foreach (var outcome in outcomes ?? new List<CalculatedParameterOutcome>())
            {
                var row = rows.FirstOrDefault(r =>
                    string.Equals(r.ParameterCode, outcome.ParameterCode, StringComparison.OrdinalIgnoreCase));
                if (row == null || !row.IsCalculated)
                {
                    continue;
                }

                row.CalculatedValue = outcome.DisplayValue;
                row.CalculationStatus = outcome.Status;
                row.CalculationMessage = outcome.Message;
                row.FormulaSnapshot = outcome.FormulaSnapshot;
                row.HasDiscrepancy = outcome.Discrepancy;
                row.IsEditable = false;

                var keepActual = string.Equals(row.ResultOrigin, ResultValueOrigin.Analyzer, StringComparison.OrdinalIgnoreCase)
                    || (string.IsNullOrWhiteSpace(row.ResultOrigin) && !string.IsNullOrWhiteSpace(row.ResultValue));
                if (keepActual)
                {
                    continue;
                }

                if (string.Equals(outcome.Status, CalculationStatusNames.Success, StringComparison.Ordinal))
                {
                    row.ResultValue = outcome.DisplayValue;
                    row.ResultOrigin = ResultValueOrigin.LmsCalculated;
                }
                else if (string.Equals(row.ResultOrigin, ResultValueOrigin.LmsCalculated, StringComparison.OrdinalIgnoreCase))
                {
                    row.ResultValue = string.Empty;
                }
            }
        }

        private List<CalculatedParameterDefinition> BuildDefinitions(string testCode, List<HISParameterMaster> allParams)
        {
            var ordered = ResolveParametersForTest(testCode, allParams);
            var test = FindTest(testCode);
            var mappings = test == null
                ? new List<TestParameterMappingMaster>()
                : testParamMappingRepo.Get(m => m.IsActive && m.HisTestId == test.Id).ToList();
            var byId = mappings.GroupBy(m => m.HisParameterId).ToDictionary(g => g.Key, g => g.First());
            var definitions = new List<CalculatedParameterDefinition>();
            foreach (var param in ordered)
            {
                TestParameterMappingMaster mapping;
                byId.TryGetValue(param.Id, out mapping);
                definitions.Add(new CalculatedParameterDefinition
                {
                    ParameterId = param.Id,
                    ParameterCode = param.HISParamCode,
                    ParameterName = param.HISParamDescription,
                    Unit = param.HISParamUnit,
                    LisParamCode = param.LISParamCode ?? param.HISParamCode,
                    IsActive = true,
                    IsCalculated = mapping != null && mapping.IsCalculated,
                    FormulaExpression = mapping == null ? null : mapping.FormulaExpression,
                    DisplayDecimalPlaces = mapping == null ? null : mapping.DisplayDecimalPlaces,
                    RoundingMode = mapping == null ? null : mapping.RoundingMode
                });
            }

            return definitions;
        }

        private static List<CalculatedInputValue> BuildInputs(
            IList<TestResultDetails> details,
            IList<CalculatedParameterDefinition> definitions)
        {
            var inputs = new List<CalculatedInputValue>();
            foreach (var definition in definitions)
            {
                var matches = (details ?? new List<TestResultDetails>())
                    .Where(d => string.Equals(d.HISParamCode, definition.ParameterCode, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(d.LISParamCode, definition.ParameterCode, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(d.LISParamCode, definition.LisParamCode, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                inputs.Add(new CalculatedInputValue
                {
                    ParameterId = definition.ParameterId,
                    ParameterCode = definition.ParameterCode,
                    Origin = matches.Count == 1 ? matches[0].ResultOrigin : null,
                    Values = matches.Select(d => d.ParamValue).ToList()
                });
            }

            return inputs;
        }

        private static void OverlayPostedMeasuredValues(
            List<CalculatedInputValue> inputs,
            IList<CalculatedParameterDefinition> definitions,
            IList<TestResultEditParameterSaveDto> posted,
            bool blankClearsPreview)
        {
            if (posted == null)
            {
                return;
            }

            foreach (var change in posted)
            {
                if (change == null || string.IsNullOrWhiteSpace(change.ParameterCode))
                {
                    continue;
                }

                var definition = definitions.FirstOrDefault(d =>
                    string.Equals(d.ParameterCode, change.ParameterCode, StringComparison.OrdinalIgnoreCase));
                if (definition == null || definition.IsCalculated)
                {
                    continue;
                }

                var input = inputs.FirstOrDefault(i => i.ParameterId == definition.ParameterId);
                if (input == null)
                {
                    input = new CalculatedInputValue
                    {
                        ParameterId = definition.ParameterId,
                        ParameterCode = definition.ParameterCode,
                        Values = new List<string>()
                    };
                    inputs.Add(input);
                }

                if (string.IsNullOrWhiteSpace(change.ResultValue))
                {
                    if (blankClearsPreview)
                    {
                        input.Values = new List<string>();
                    }

                    continue;
                }

                input.Values = new List<string> { change.ResultValue.Trim() };
                input.Origin = input.Origin ?? ResultValueOrigin.Manual;
            }
        }

        private static List<CalculatedExistingRow> ToExistingRows(
            IList<TestResultDetails> details,
            IList<CalculatedParameterDefinition> definitions)
        {
            var rows = new List<CalculatedExistingRow>();
            foreach (var definition in definitions.Where(d => d.IsCalculated))
            {
                var matches = (details ?? new List<TestResultDetails>())
                    .Where(d => string.Equals(d.HISParamCode, definition.ParameterCode, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(d.LISParamCode, definition.ParameterCode, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (matches.Count == 0)
                {
                    continue;
                }

                var first = matches.OrderBy(d => d.Id).First();
                rows.Add(new CalculatedExistingRow
                {
                    DetailId = first.Id,
                    ParameterId = definition.ParameterId,
                    ParameterCode = definition.ParameterCode,
                    ParamValue = first.ParamValue,
                    Origin = first.ResultOrigin,
                    CalculatedValue = first.CalculatedValue,
                    Status = first.CalculationStatus,
                    Message = first.CalculationMessage,
                    FormulaSnapshot = first.FormulaSnapshot,
                    Discrepancy = first.HasCalculationDiscrepancy == true,
                    MatchCount = matches.Count
                });
            }

            return rows;
        }

        private HashSet<string> CalculatedCodesForTest(string testCode)
        {
            var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var test = FindTest(testCode);
            if (test == null)
            {
                return codes;
            }

            var mappings = testParamMappingRepo.Get(m => m.IsActive && m.IsCalculated && m.HisTestId == test.Id).ToList();
            if (!mappings.Any())
            {
                return codes;
            }

            var ids = mappings.Select(m => m.HisParameterId).ToList();
            foreach (var param in parameterRepo.Get(p => ids.Contains(p.Id)))
            {
                if (!string.IsNullOrWhiteSpace(param.HISParamCode))
                {
                    codes.Add(param.HISParamCode);
                }

                if (!string.IsNullOrWhiteSpace(param.LISParamCode))
                {
                    codes.Add(param.LISParamCode);
                }
            }

            return codes;
        }

        private static bool IsCalculatedCode(HashSet<string> codes, string code)
        {
            return !string.IsNullOrWhiteSpace(code) && codes != null && codes.Contains(code.Trim());
        }

        private HisTestMaster FindTest(string testCode)
        {
            if (string.IsNullOrWhiteSpace(testCode))
            {
                return null;
            }

            var key = testCode.Trim();
            return testRepo.Get().FirstOrDefault(t =>
                t.HISTestCode != null && t.HISTestCode.Equals(key, StringComparison.OrdinalIgnoreCase));
        }

        private static bool DetailMatchesParameter(TestResultDetails detail, HISParameterMaster paramMaster)
        {
            if (detail == null || paramMaster == null)
            {
                return false;
            }

            return (paramMaster.LISParamCode != null && detail.LISParamCode != null
                    && paramMaster.LISParamCode.Equals(detail.LISParamCode, StringComparison.OrdinalIgnoreCase))
                || (paramMaster.HISParamCode != null && detail.LISParamCode != null
                    && paramMaster.HISParamCode.Equals(detail.LISParamCode, StringComparison.OrdinalIgnoreCase))
                || (detail.HISParamCode != null && paramMaster.HISParamCode != null
                    && paramMaster.HISParamCode.Equals(detail.HISParamCode, StringComparison.OrdinalIgnoreCase));
        }
    }
}
