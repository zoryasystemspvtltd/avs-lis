using LIS.BusinessLogic.CalculatedParameters;
using LIS.DataAccess;
using LIS.DataAccess.Repo;
using LIS.DtoModel;
using LIS.DtoModel.Models;
using LIS.Logger;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LIS.BusinessLogic
{
    public sealed class FormulaSaveRequest
    {
        public string Name { get; set; }
        public int OutputParameterId { get; set; }
        public int DisplayDecimalPlaces { get; set; }
        public string RoundingMode { get; set; }
        public List<FormulaTerm> Terms { get; set; }
        public List<FormulaSampleValue> Samples { get; set; }
    }

    public class CalculatedFormulaManager
    {
        private readonly ModuleRepo<CalculatedFormula> formulaRepo;
        private readonly ModuleRepo<CalculatedFormulaVersion> versionRepo;
        private readonly ModuleRepo<CalculatedFormulaInput> inputRepo;
        private readonly ModuleRepo<HISParameterMaster> parameterRepo;
        private readonly ModuleRepo<TestParameterMappingMaster> mappingRepo;
        private readonly GenericUnitOfWork uow;
        private readonly IModuleIdentity identity;

        public CalculatedFormulaManager(ILogger logger, IModuleIdentity identity, GenericUnitOfWork uow)
        {
            this.identity = identity;
            this.uow = uow;
            formulaRepo = new ModuleRepo<CalculatedFormula>(logger, identity, uow);
            versionRepo = new ModuleRepo<CalculatedFormulaVersion>(logger, identity, uow);
            inputRepo = new ModuleRepo<CalculatedFormulaInput>(logger, identity, uow);
            parameterRepo = new ModuleRepo<HISParameterMaster>(logger, identity, uow);
            mappingRepo = new ModuleRepo<TestParameterMappingMaster>(logger, identity, uow);
        }

        public IList<object> List(string search)
        {
            var parameters = parameterRepo.Get().ToList();
            var formulas = formulaRepo.Get().ToList();
            var versions = versionRepo.Get().ToList();
            var query = (search ?? string.Empty).Trim();
            return formulas
                .Select(formula => ToSummary(formula, versions, parameters))
                .Where(row => query.Length == 0
                    || Contains(row.Name, query)
                    || Contains(row.OutputParameterName, query))
                .OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
                .Cast<object>()
                .ToList();
        }

        public object Get(int id)
        {
            var formula = formulaRepo.Get(id);
            if (formula == null)
            {
                throw new InvalidOperationException("Formula not found.");
            }

            var parameters = parameterRepo.Get().ToList();
            var versions = versionRepo.Get(v => v.FormulaId == id).OrderBy(v => v.VersionNumber).ToList();
            var versionIds = versions.Select(v => v.Id).ToList();
            var inputs = versionIds.Count == 0
                ? new List<CalculatedFormulaInput>()
                : inputRepo.Get(i => versionIds.Contains(i.VersionId)).ToList();
            return ToDetail(formula, versions, inputs, parameters);
        }

        public IList<object> Parameters()
        {
            var parameters = parameterRepo.Get().Where(p => p != null).ToList();
            return parameters
                .OrderBy(p => FormulaLibrary.Label(p), StringComparer.OrdinalIgnoreCase)
                .Select(p => (object)new
                {
                    p.Id,
                    Code = p.HISParamCode,
                    Name = FormulaLibrary.Label(p),
                    Unit = p.HISParamUnit,
                    Label = FormulaLibrary.ChoiceLabel(p, parameters)
                })
                .ToList();
        }

        public IList<object> Options(int outputParameterId, int? includeVersionId)
        {
            var parameters = parameterRepo.Get().ToList();
            var formulas = formulaRepo.Get(f => f.OutputParameterId == outputParameterId).ToList();
            var formulaIds = formulas.Select(f => f.Id).ToList();
            var versions = formulaIds.Count == 0
                ? new List<CalculatedFormulaVersion>()
                : versionRepo.Get(v => formulaIds.Contains(v.FormulaId)).ToList();
            if (includeVersionId.HasValue && versions.All(v => v.Id != includeVersionId.Value))
            {
                var included = versionRepo.Get(includeVersionId.Value);
                if (included != null)
                {
                    versions.Add(included);
                    if (formulas.All(f => f.Id != included.FormulaId))
                    {
                        var extra = formulaRepo.Get(included.FormulaId);
                        if (extra != null)
                        {
                            formulas.Add(extra);
                        }
                    }
                }
            }

            var versionIds = versions.Select(v => v.Id).ToList();
            var inputs = versionIds.Count == 0
                ? new List<CalculatedFormulaInput>()
                : inputRepo.Get(i => versionIds.Contains(i.VersionId)).ToList();
            var rows = new List<object>();
            foreach (var version in versions.OrderBy(v => v.VersionNumber))
            {
                var formula = formulas.FirstOrDefault(f => f.Id == version.FormulaId);
                if (formula == null)
                {
                    continue;
                }

                var selectable = FormulaLibrary.IsSelectable(formula.Status, version.Status)
                    || (includeVersionId.HasValue && version.Id == includeVersionId.Value);
                if (!selectable)
                {
                    continue;
                }

                rows.Add(ToOption(formula, version, inputs, parameters));
            }

            return rows;
        }

        public object Create(FormulaSaveRequest request)
        {
            var parameters = parameterRepo.Get().ToList();
            var composition = ComposeOrThrow(request, parameters);
            var name = RequireName(request);
            var activeNames = formulaRepo.Get().ToList();
            if (activeNames.Any(f =>
                f.OutputParameterId == request.OutputParameterId
                && string.Equals(f.Status, FormulaLifecycle.Active, StringComparison.OrdinalIgnoreCase)
                && string.Equals((f.Name ?? string.Empty).Trim(), name, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("A formula with this name already exists for the selected parameter.");
            }

            var now = DateTime.Now;
            var formula = new CalculatedFormula
            {
                Name = name,
                OutputParameterId = request.OutputParameterId,
                Status = FormulaLifecycle.Active,
                CreatedBy = identity?.ActivityMember,
                CreatedOn = now
            };
            formulaRepo.Add(formula);
            AddVersion(formula.Id, 1, request, composition, now);
            return Get(formula.Id);
        }

        public object Revise(int formulaId, FormulaSaveRequest request)
        {
            var formula = formulaRepo.Get(formulaId);
            if (formula == null)
            {
                throw new InvalidOperationException("Formula not found.");
            }

            if (!string.Equals(formula.Status, FormulaLifecycle.Active, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("A retired formula cannot be revised. Create a new formula instead.");
            }

            var parameters = parameterRepo.Get().ToList();
            request.OutputParameterId = formula.OutputParameterId;
            var composition = ComposeOrThrow(request, parameters);
            var latest = versionRepo.Get(v => v.FormulaId == formulaId)
                .OrderByDescending(v => v.VersionNumber)
                .FirstOrDefault();
            if (latest != null
                && !FormulaLibrary.RequiresNewVersion(
                    latest.FormulaExpression,
                    latest.DisplayDecimalPlaces,
                    latest.RoundingMode,
                    composition.Expression,
                    request.DisplayDecimalPlaces,
                    request.RoundingMode))
            {
                return Get(formula.Id);
            }

            AddVersion(formula.Id, latest == null ? 1 : latest.VersionNumber + 1, request, composition, DateTime.Now);
            Touch(formula);
            return Get(formula.Id);
        }

        public object RetireFormula(int formulaId)
        {
            var formula = formulaRepo.Get(formulaId);
            if (formula == null)
            {
                throw new InvalidOperationException("Formula not found.");
            }

            formula.Status = FormulaLifecycle.Retired;
            Touch(formula);
            return Get(formula.Id);
        }

        public object RetireVersion(int versionId)
        {
            var version = versionRepo.Get(versionId);
            if (version == null)
            {
                throw new InvalidOperationException("Formula version not found.");
            }

            version.Status = FormulaLifecycle.Retired;
            uow.Context.Entry(version).Property(v => v.Status).IsModified = true;
            uow.SaveChanges();
            return Get(version.FormulaId);
        }

        public FormulaPreviewResult Preview(FormulaSaveRequest request)
        {
            return FormulaLibrary.Preview(
                request == null ? null : request.Terms,
                request == null ? 0 : request.OutputParameterId,
                request == null ? -1 : request.DisplayDecimalPlaces,
                request == null ? null : request.RoundingMode,
                parameterRepo.Get().ToList(),
                request == null ? null : request.Samples);
        }

        private void AddVersion(int formulaId, int number, FormulaSaveRequest request, FormulaComposition composition, DateTime now)
        {
            var version = new CalculatedFormulaVersion
            {
                FormulaId = formulaId,
                VersionNumber = number,
                FormulaExpression = composition.Expression,
                ReadableExpression = composition.ReadableExpression,
                TermSnapshot = composition.TermSnapshot,
                DisplayDecimalPlaces = request.DisplayDecimalPlaces,
                RoundingMode = DecimalRounding.CanonicalMode(request.RoundingMode),
                Status = FormulaLifecycle.Active,
                CreatedBy = identity?.ActivityMember,
                CreatedOn = now
            };
            versionRepo.Add(version);
            var order = 0;
            foreach (var parameterId in composition.InputParameterIds)
            {
                inputRepo.Add(new CalculatedFormulaInput
                {
                    VersionId = version.Id,
                    ParameterId = parameterId,
                    SortOrder = order++,
                    CreatedBy = identity?.ActivityMember,
                    CreatedOn = now
                });
            }
        }

        private void Touch(CalculatedFormula formula)
        {
            formula.UpdatedBy = identity?.ActivityMember;
            formula.UpdatedOn = DateTime.Now;
            uow.Context.Entry(formula).Property(f => f.Status).IsModified = true;
            uow.Context.Entry(formula).Property(f => f.UpdatedBy).IsModified = true;
            uow.Context.Entry(formula).Property(f => f.UpdatedOn).IsModified = true;
            uow.SaveChanges();
        }

        private static FormulaComposition ComposeOrThrow(FormulaSaveRequest request, IList<HISParameterMaster> parameters)
        {
            if (request == null)
            {
                throw new InvalidOperationException("Formula details are required.");
            }

            if (request.DisplayDecimalPlaces < 0 || request.DisplayDecimalPlaces > RoundingModeNames.MaxDisplayDecimalPlaces)
            {
                throw new InvalidOperationException(
                    "Decimal places must be a whole number from 0 to " + RoundingModeNames.MaxDisplayDecimalPlaces + ".");
            }

            if (DecimalRounding.CanonicalMode(request.RoundingMode) == null)
            {
                throw new InvalidOperationException(
                    "Rounding mode must be one of: " + string.Join(", ", RoundingModeNames.All) + ".");
            }

            return FormulaLibrary.Compose(request.Terms, request.OutputParameterId, parameters);
        }

        private static string RequireName(FormulaSaveRequest request)
        {
            var name = (request == null ? null : request.Name) ?? string.Empty;
            name = name.Trim();
            if (name.Length == 0)
            {
                throw new InvalidOperationException("Enter a formula name.");
            }

            if (name.Length > 200)
            {
                throw new InvalidOperationException("Formula name must be 200 characters or fewer.");
            }

            return name;
        }

        private FormulaSummary ToSummary(
            CalculatedFormula formula,
            IList<CalculatedFormulaVersion> versions,
            IList<HISParameterMaster> parameters)
        {
            var latest = versions.Where(v => v.FormulaId == formula.Id).OrderByDescending(v => v.VersionNumber).FirstOrDefault();
            var output = parameters.FirstOrDefault(p => p.Id == formula.OutputParameterId);
            return new FormulaSummary
            {
                Id = formula.Id,
                Name = formula.Name,
                OutputParameterId = formula.OutputParameterId,
                OutputParameterName = FormulaLibrary.Label(output),
                OutputUnit = output == null ? null : output.HISParamUnit,
                VersionNumber = latest == null ? 0 : latest.VersionNumber,
                Status = formula.Status,
                ReadableExpression = latest == null ? null : latest.ReadableExpression
            };
        }

        private object ToDetail(
            CalculatedFormula formula,
            IList<CalculatedFormulaVersion> versions,
            IList<CalculatedFormulaInput> inputs,
            IList<HISParameterMaster> parameters)
        {
            var output = parameters.FirstOrDefault(p => p.Id == formula.OutputParameterId);
            return new
            {
                formula.Id,
                formula.Name,
                formula.OutputParameterId,
                OutputParameterName = FormulaLibrary.Label(output),
                OutputUnit = output == null ? null : output.HISParamUnit,
                formula.Status,
                Versions = versions.Select(version =>
                {
                    var versionInputs = inputs.Where(i => i.VersionId == version.Id).OrderBy(i => i.SortOrder).ToList();
                    var referenced = mappingCount(version.Id);
                    return new
                    {
                        version.Id,
                        version.VersionNumber,
                        version.FormulaExpression,
                        version.ReadableExpression,
                        version.DisplayDecimalPlaces,
                        version.RoundingMode,
                        version.Status,
                        version.CreatedOn,
                        Terms = DeserializeTerms(version.TermSnapshot),
                        Inputs = versionInputs.Select(i =>
                        {
                            var parameter = parameters.FirstOrDefault(p => p.Id == i.ParameterId);
                            return new
                            {
                                i.ParameterId,
                                Name = FormulaLibrary.Label(parameter),
                                Unit = parameter == null ? null : parameter.HISParamUnit,
                                Code = parameter == null ? null : parameter.HISParamCode
                            };
                        }),
                        UsedByMappings = referenced
                    };
                })
            };
        }

        private object ToOption(
            CalculatedFormula formula,
            CalculatedFormulaVersion version,
            IList<CalculatedFormulaInput> inputs,
            IList<HISParameterMaster> parameters)
        {
            var versionInputs = inputs.Where(i => i.VersionId == version.Id).OrderBy(i => i.SortOrder).ToList();
            return new
            {
                FormulaId = formula.Id,
                FormulaName = formula.Name,
                FormulaStatus = formula.Status,
                VersionId = version.Id,
                version.VersionNumber,
                VersionStatus = version.Status,
                version.ReadableExpression,
                version.FormulaExpression,
                version.DisplayDecimalPlaces,
                version.RoundingMode,
                Selectable = FormulaLibrary.IsSelectable(formula.Status, version.Status),
                Inputs = versionInputs.Select(i =>
                {
                    var parameter = parameters.FirstOrDefault(p => p.Id == i.ParameterId);
                    return new
                    {
                        i.ParameterId,
                        Name = FormulaLibrary.Label(parameter),
                        Unit = parameter == null ? null : parameter.HISParamUnit
                    };
                })
            };
        }

        private int mappingCount(int versionId)
        {
            return mappingRepo.Get(m => m.FormulaVersionId == versionId).Count();
        }

        private static List<FormulaTerm> DeserializeTerms(string snapshot)
        {
            if (string.IsNullOrWhiteSpace(snapshot))
            {
                return new List<FormulaTerm>();
            }

            try
            {
                return JsonConvert.DeserializeObject<List<FormulaTerm>>(snapshot) ?? new List<FormulaTerm>();
            }
            catch (JsonException)
            {
                return new List<FormulaTerm>();
            }
        }

        private static bool Contains(string value, string search)
        {
            return (value ?? string.Empty).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private sealed class FormulaSummary
        {
            public int Id { get; set; }
            public string Name { get; set; }
            public int OutputParameterId { get; set; }
            public string OutputParameterName { get; set; }
            public string OutputUnit { get; set; }
            public int VersionNumber { get; set; }
            public string Status { get; set; }
            public string ReadableExpression { get; set; }
        }
    }
}
