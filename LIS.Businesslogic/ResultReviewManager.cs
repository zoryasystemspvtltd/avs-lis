using LIS.DataAccess.Repo;
using LIS.DtoModel.Interfaces;
using LIS.DtoModel.Models;
using LIS.DtoModel.Models.ResultReview;
using LIS.DtoModel.Models.TestResultEdit;
using LIS.Logger;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LIS.BusinessLogic
{
    /// <summary>
    /// Thin orchestration over existing eligibility, result edit, approval, and rejection.
    /// </summary>
    public class ResultReviewManager : IResultReviewManager
    {
        private readonly IPatientDetailsManager patientDetailsManager;
        private readonly ITestResultEditManager testResultEditManager;
        private readonly ITestRequestDetailsManager testRequestDetailsManager;
        private readonly GenericUnitOfWork unitOfWork;
        private readonly ILogger logger;

        public ResultReviewManager(
            IPatientDetailsManager patientDetailsManager,
            ITestResultEditManager testResultEditManager,
            ITestRequestDetailsManager testRequestDetailsManager,
            GenericUnitOfWork unitOfWork,
            ILogger logger)
        {
            this.patientDetailsManager = patientDetailsManager;
            this.testResultEditManager = testResultEditManager;
            this.testRequestDetailsManager = testRequestDetailsManager;
            this.unitOfWork = unitOfWork;
            this.logger = logger;
        }

        public ResultReviewContextDto GetContext(ResultReviewActor actor)
        {
            EnsureModuleAccess(actor);
            var canTechnician = CanUseTechnician(actor);
            var canDoctor = CanUseDoctor(actor);
            return new ResultReviewContextDto
            {
                CanTechnician = canTechnician,
                CanDoctor = canDoctor,
                CanEdit = canTechnician && (actor.IsAdministrator || actor.CanEditResults),
                DefaultStage = canTechnician ? ResultReviewStages.Technician : (canDoctor ? ResultReviewStages.Doctor : null),
                RequiresStageSelection = canTechnician && canDoctor
            };
        }

        public ResultReviewPendingDto GetPending(ResultReviewActor actor, string stage, string search)
        {
            var normalized = AuthorizeStage(actor, stage, requireApprove: false, requireReject: false);
            var barcodes = ResultReviewRules.GroupEligibleBarcodes(LoadEligible(normalized), search);
            return new ResultReviewPendingDto
            {
                Stage = normalized,
                PendingCount = barcodes.Count,
                Barcodes = barcodes
            };
        }

        public ResultReviewDetailDto GetBarcode(ResultReviewActor actor, string stage, string sampleNo)
        {
            var normalized = AuthorizeStage(actor, stage, requireApprove: false, requireReject: false);
            return BuildDetail(actor, normalized, sampleNo);
        }

        public TestResultEditSaveResult Save(ResultReviewActor actor, ResultReviewSaveRequest request)
        {
            if (request == null)
            {
                throw new ArgumentException("Save request is required.");
            }

            var stage = AuthorizeStage(actor, request.Stage, requireApprove: false, requireReject: false);
            if (stage != ResultReviewStages.Technician || !(actor.IsAdministrator || actor.CanEditResults))
            {
                throw new UnauthorizedAccessException("Result correction is not permitted.");
            }

            var detail = BuildDetail(actor, stage, request.SampleNo);
            if (request.Tests == null || !request.Tests.Any())
            {
                throw new ArgumentException("At least one test result is required.");
            }

            var barcodeFingerprintAccepted = false;
            if (!string.IsNullOrWhiteSpace(request.Fingerprint))
            {
                ResultReviewRules.EnsureFingerprint(request.Fingerprint, detail.Fingerprint);
                barcodeFingerprintAccepted = true;
            }

            TestResultEditSaveResult last = null;
            foreach (var test in request.Tests)
            {
                var current = detail.Tests.FirstOrDefault(t => t.TestRequestId == test.TestRequestId);
                if (current == null)
                {
                    throw new InvalidOperationException("The test request does not belong to the selected barcode.");
                }

                if (test.TestResultId > 0 && current.TestResultId > 0 && test.TestResultId != current.TestResultId)
                {
                    throw new InvalidOperationException("The test result does not belong to the selected barcode.");
                }

                if (string.IsNullOrWhiteSpace(test.ExpectedFingerprint))
                {
                    if (!barcodeFingerprintAccepted)
                    {
                        throw new InvalidOperationException("The reviewed result set is required.");
                    }

                    test.ExpectedFingerprint = current.Fingerprint;
                }

                last = testResultEditManager.Save(test, false);
            }

            return last ?? new TestResultEditSaveResult { Success = true, Message = "No changes to save." };
        }

        public TestResultEditPreviewResult Preview(
            ResultReviewActor actor,
            string stage,
            string sampleNo,
            TestResultEditPreviewRequest request)
        {
            var normalized = AuthorizeStage(actor, stage, requireApprove: false, requireReject: false);
            if (normalized != ResultReviewStages.Technician || !(actor.IsAdministrator || actor.CanEditResults))
            {
                throw new UnauthorizedAccessException("Calculation preview is not permitted.");
            }

            if (request == null || request.TestRequestId <= 0)
            {
                throw new ArgumentException("Test request is required.");
            }

            var detail = BuildDetail(actor, normalized, sampleNo);
            if (!detail.EligibleTestRequestIds.Contains(request.TestRequestId))
            {
                throw new InvalidOperationException("The test request does not belong to the selected barcode.");
            }

            return testResultEditManager.Preview(request);
        }

        public ResultReviewOperationResult Approve(ResultReviewActor actor, ResultReviewApproveRequest request)
        {
            if (request == null)
            {
                throw new ArgumentException("Approval request is required.");
            }

            var stage = AuthorizeStage(actor, request.Stage, requireApprove: true, requireReject: false);
            var detail = BuildDetail(actor, stage, request.SampleNo);
            IDictionary<long, string> fingerprints = null;
            if (request.TestFingerprints != null && request.TestFingerprints.Any(t => t != null && !string.IsNullOrWhiteSpace(t.Fingerprint)))
            {
                fingerprints = ResolveTestFingerprints(request.TestFingerprints);
            }
            else if (!string.IsNullOrWhiteSpace(request.Fingerprint))
            {
                ResultReviewRules.EnsureFingerprint(request.Fingerprint, detail.Fingerprint);
                fingerprints = (detail.Tests ?? new List<TestResultEditTestDto>())
                    .Where(t => !string.IsNullOrWhiteSpace(t.Fingerprint))
                    .ToDictionary(t => t.TestRequestId, t => t.Fingerprint);
            }

            if (fingerprints == null || fingerprints.Count == 0)
            {
                throw new InvalidOperationException("The reviewed result set is required.");
            }

            return ApproveEligibleBarcode(stage, request.SampleNo, request.Note, fingerprints);
        }

        public ResultReviewOperationResult Reject(ResultReviewActor actor, ResultReviewRejectRequest request)
        {
            if (request == null)
            {
                throw new ArgumentException("Rejection request is required.");
            }

            var stage = AuthorizeStage(actor, request.Stage, requireApprove: false, requireReject: true);
            if (request.TestRequestId <= 0)
            {
                throw new ArgumentException("A test request is required for rejection.");
            }

            var sampleNo = RequireSampleNo(request.SampleNo);
            var eligible = LoadEligible(stage)
                .Where(r => ResultReviewRules.ExactSampleEquals(r.SampleNo, sampleNo))
                .ToList();
            var target = eligible.FirstOrDefault(r => r.Id == request.TestRequestId);
            if (target == null)
            {
                throw new InvalidOperationException("The selected test is no longer eligible for rejection.");
            }

            var status = stage == ResultReviewStages.Doctor
                ? ReportStatusType.DoctorRejected
                : ReportStatusType.TechnicianRejected;

            if (string.IsNullOrWhiteSpace(request.Fingerprint))
            {
                throw new InvalidOperationException("The reviewed result set is required.");
            }

            var fingerprint = request.Fingerprint;

            try
            {
                if (stage == ResultReviewStages.Doctor)
                {
                    testRequestDetailsManager.DoctorReview(target.Id, status, request.Note, target.Id, fingerprint);
                }
                else
                {
                    testRequestDetailsManager.TechnicianReview(target.Id, status, request.Note, target.Id, fingerprint);
                }
            }
            catch (InvalidOperationException ex)
            {
                throw MapReviewException(ex);
            }

            return new ResultReviewOperationResult
            {
                Success = true,
                SampleNo = sampleNo,
                Outcome = "Rejected",
                Message = "Rejection recorded.",
                ApprovedTestCount = 0,
                ResultingStatus = status.ToString()
            };
        }

        public ResultReviewBulkResult ApproveBulk(ResultReviewActor actor, ResultReviewBulkApproveRequest request)
        {
            if (request == null)
            {
                throw new ArgumentException("Bulk approval request is required.");
            }

            var stage = AuthorizeStage(actor, request.Stage, requireApprove: true, requireReject: false);
            var barcodes = ResultReviewRules.NormalizeBulkBarcodes(request.SampleNos);
            if (barcodes.Count == 0)
            {
                throw new ArgumentException("Select at least one barcode.");
            }

            if (barcodes.Count > ResultReviewRules.MaxBulkBarcodes)
            {
                throw new ArgumentException("A maximum of " + ResultReviewRules.MaxBulkBarcodes + " barcodes can be approved together.");
            }

            var outcomes = new List<ResultReviewOperationResult>();
            foreach (var sampleNo in barcodes)
            {
                try
                {
                    var fingerprints = ResolveBulkFingerprints(request, sampleNo);
                    outcomes.Add(ApproveEligibleBarcode(stage, sampleNo, request.Note, fingerprints));
                }
                catch (Exception ex)
                {
                    logger?.LogException(ex);
                    outcomes.Add(new ResultReviewOperationResult
                    {
                        Success = false,
                        SampleNo = sampleNo,
                        Outcome = "Failed",
                        Message = SafeMessage(ex),
                        ApprovedTestCount = 0
                    });
                }
            }

            return ResultReviewRules.SummarizeBulk(outcomes);
        }

        private ResultReviewOperationResult ApproveEligibleBarcode(
            string stage,
            string sampleNo,
            string note,
            IDictionary<long, string> fingerprints)
        {
            var key = RequireSampleNo(sampleNo);
            var eligible = CurrentEligibleForSample(stage, key);
            if (eligible.Count == 0)
            {
                return new ResultReviewOperationResult
                {
                    Success = false,
                    SampleNo = key,
                    Outcome = "Skipped",
                    Message = ResultReviewConcurrency.ProcessedMessage,
                    ApprovedTestCount = 0
                };
            }

            var approved = 0;
            var skipped = 0;
            var failed = 0;
            var messages = new List<string>();

            foreach (var request in eligible)
            {
                var latest = testRequestDetailsManager.GetTestRequestByRequestId(request.Id);
                if (latest == null || !StillEligible(stage, latest))
                {
                    skipped++;
                    messages.Add(ResultReviewConcurrency.ProcessedMessage);
                    continue;
                }

                string fingerprint = null;
                if (fingerprints != null)
                {
                    fingerprints.TryGetValue(latest.Id, out fingerprint);
                }

                try
                {
                    if (stage == ResultReviewStages.Doctor)
                    {
                        testRequestDetailsManager.DoctorReview(latest.Id, ReportStatusType.DoctorApproved, note, latest.Id, fingerprint);
                    }
                    else
                    {
                        testRequestDetailsManager.TechnicianReview(latest.Id, ReportStatusType.TechnicianApproved, note, latest.Id, fingerprint);
                    }

                    approved++;
                }
                catch (Exception ex)
                {
                    logger?.LogException(ex);
                    var mapped = MapReviewException(ex);
                    if (ResultReviewConcurrency.IsConcurrencyMessage(mapped.Message)
                        || mapped.Message.IndexOf("already", StringComparison.OrdinalIgnoreCase) >= 0
                        || mapped.Message.IndexOf("no longer", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        skipped++;
                    }
                    else
                    {
                        failed++;
                    }

                    messages.Add(mapped.Message);
                }
            }

            if (approved > 0 && skipped == 0 && failed == 0)
            {
                return new ResultReviewOperationResult
                {
                    Success = true,
                    SampleNo = key,
                    Outcome = "Approved",
                    Message = "Approval recorded.",
                    ApprovedTestCount = approved,
                    ResultingStatus = stage == ResultReviewStages.Doctor
                        ? ReportStatusType.DoctorApproved.ToString()
                        : ReportStatusType.TechnicianApproved.ToString()
                };
            }

            if (approved > 0)
            {
                return new ResultReviewOperationResult
                {
                    Success = true,
                    SampleNo = key,
                    Outcome = "Partial",
                    Message = "Approved " + approved + " test(s). " + string.Join(" ", messages.Distinct()),
                    ApprovedTestCount = approved,
                    ResultingStatus = stage == ResultReviewStages.Doctor
                        ? ReportStatusType.DoctorApproved.ToString()
                        : ReportStatusType.TechnicianApproved.ToString()
                };
            }

            return new ResultReviewOperationResult
            {
                Success = false,
                SampleNo = key,
                Outcome = skipped > 0 && failed == 0 ? "Skipped" : "Failed",
                Message = messages.Count > 0 ? string.Join(" ", messages.Distinct()) : ResultReviewConcurrency.ProcessedMessage,
                ApprovedTestCount = 0
            };
        }

        private static IDictionary<long, string> ResolveTestFingerprints(IList<ResultReviewTestFingerprint> supplied)
        {
            var map = new Dictionary<long, string>();
            if (supplied == null)
            {
                return map;
            }

            foreach (var item in supplied)
            {
                if (item != null && item.TestRequestId > 0 && !string.IsNullOrWhiteSpace(item.Fingerprint))
                {
                    map[item.TestRequestId] = item.Fingerprint;
                }
            }

            return map;
        }

        private static IDictionary<long, string> ResolveBulkFingerprints(ResultReviewBulkApproveRequest request, string sampleNo)
        {
            var barcode = (request.Fingerprints ?? new List<ResultReviewBarcodeFingerprint>())
                .FirstOrDefault(f => f != null && ResultReviewRules.ExactSampleEquals(f.SampleNo, sampleNo));
            if (barcode == null)
            {
                return null;
            }

            return ResolveTestFingerprints(barcode.TestFingerprints);
        }

        private static Exception MapReviewException(Exception ex)
        {
            if (ex is InvalidOperationException && ResultReviewConcurrency.IsConcurrencyMessage(ex.Message))
            {
                return ex;
            }

            var message = ex.Message ?? string.Empty;
            if (message.IndexOf("already", StringComparison.OrdinalIgnoreCase) >= 0
                || message.IndexOf("requires", StringComparison.OrdinalIgnoreCase) >= 0
                || message.IndexOf("not allowed", StringComparison.OrdinalIgnoreCase) >= 0
                || message.IndexOf("no longer eligible", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new InvalidOperationException(ResultReviewConcurrency.ProcessedMessage);
            }

            return ex;
        }

        private ResultReviewDetailDto BuildDetail(ResultReviewActor actor, string stage, string sampleNo)
        {
            var key = RequireSampleNo(sampleNo);
            var exactRequests = (testRequestDetailsManager.GetTestRequestsBySampleNo(key) ?? Enumerable.Empty<TestRequestDetail>())
                .Where(r => ResultReviewRules.ExactSampleEquals(r.SampleNo, key))
                .ToList();
            if (exactRequests.Count == 0)
            {
                throw new InvalidOperationException("No test booking found for this barcode.");
            }

            var eligible = CurrentEligibleForSample(stage, key);
            if (eligible.Count == 0)
            {
                throw new InvalidOperationException("Barcode is no longer pending for this approval stage.");
            }

            var sample = testResultEditManager.GetByExactSampleNo(key, false);
            var eligibleIds = new HashSet<long>(eligible.Select(r => r.Id));
            var tests = (sample.Tests ?? new List<TestResultEditTestDto>())
                .Where(t => eligibleIds.Contains(t.TestRequestId))
                .ToList();

            var canEdit = stage == ResultReviewStages.Technician && (actor.IsAdministrator || actor.CanEditResults);
            foreach (var test in tests)
            {
                if (string.IsNullOrWhiteSpace(test.Fingerprint))
                {
                    test.Fingerprint = ResultReviewRules.BuildFingerprint(new[] { test });
                }

                test.CanEdit = canEdit && test.CanEdit;
                if (test.Parameters == null)
                {
                    continue;
                }

                foreach (var parameter in test.Parameters)
                {
                    parameter.IsEditable = test.CanEdit && !parameter.IsCalculated && parameter.IsEditable;
                }
            }

            var first = eligible.OrderBy(r => r.Id).First();
            return new ResultReviewDetailDto
            {
                Stage = stage,
                SampleNo = key,
                InvoiceNo = first.HISRequestNo ?? sample.InvoiceNo,
                PatientName = sample.PatientName ?? first.Patient?.Name,
                PatientId = sample.PatientId ?? first.Patient?.HisPatientId,
                Age = sample.Age,
                Gender = sample.Gender,
                SampleCollectionDate = first.SampleCollectionDate,
                SampleReceivedDate = first.SampleReceivedDate,
                SpecimenName = first.SpecimenName,
                SpecimenCode = first.SpecimenCode,
                CanEdit = canEdit && tests.Any(t => t.CanEdit),
                EligibleTestRequestIds = eligible.Select(r => r.Id).ToList(),
                Tests = tests,
                Fingerprint = ResultReviewRules.BuildFingerprint(tests)
            };
        }

        private IList<TestRequestDetail> LoadEligible(string stage)
        {
            var options = new ListOptions
            {
                Status = stage == ResultReviewStages.Doctor
                    ? ReportStatusType.TechnicianApproved
                    : ReportStatusType.ReportGenerated,
                RecordPerPage = 0,
                CurrentPage = 1
            };

            var page = patientDetailsManager.Get(options);
            return page?.Items?.ToList() ?? new List<TestRequestDetail>();
        }

        private List<TestRequestDetail> CurrentEligibleForSample(string stage, string sampleNo)
        {
            return LoadEligible(stage)
                .Where(r => ResultReviewRules.ExactSampleEquals(r.SampleNo, sampleNo))
                .OrderBy(r => r.Id)
                .ToList();
        }

        private static bool StillEligible(string stage, TestRequestDetail request)
        {
            if (stage == ResultReviewStages.Doctor)
            {
                return request.ReportStatus == ReportStatusType.TechnicianApproved;
            }

            return request.ReportStatus == ReportStatusType.ReportGenerated;
        }

        private string AuthorizeStage(ResultReviewActor actor, string stage, bool requireApprove, bool requireReject)
        {
            EnsureModuleAccess(actor);
            var normalized = ResultReviewRules.NormalizeStage(stage);
            if (normalized == ResultReviewStages.Technician)
            {
                if (!CanUseTechnician(actor))
                {
                    throw new UnauthorizedAccessException("Technician approval authority is required.");
                }

                if (requireApprove && !(actor.IsAdministrator || actor.CanTechnicianApprove))
                {
                    throw new UnauthorizedAccessException("Technician approval authority is required.");
                }

                if (requireReject && !(actor.IsAdministrator || actor.CanTechnicianReject))
                {
                    throw new UnauthorizedAccessException("Technician rejection authority is required.");
                }
            }
            else
            {
                if (!CanUseDoctor(actor))
                {
                    throw new UnauthorizedAccessException("Doctor approval authority is required.");
                }

                if (requireApprove && !(actor.IsAdministrator || actor.CanDoctorApprove))
                {
                    throw new UnauthorizedAccessException("Doctor approval authority is required.");
                }

                if (requireReject && !(actor.IsAdministrator || actor.CanDoctorReject))
                {
                    throw new UnauthorizedAccessException("Doctor rejection authority is required.");
                }
            }

            return normalized;
        }

        private static void EnsureModuleAccess(ResultReviewActor actor)
        {
            if (actor == null || (!actor.IsAdministrator && !actor.HasModuleAccess))
            {
                throw new UnauthorizedAccessException("Result Review access is required.");
            }
        }

        private static bool CanUseTechnician(ResultReviewActor actor)
        {
            return actor.IsAdministrator || actor.CanTechnicianApprove || actor.CanTechnicianReject;
        }

        private static bool CanUseDoctor(ResultReviewActor actor)
        {
            return actor.IsAdministrator || actor.CanDoctorApprove || actor.CanDoctorReject;
        }

        private static string RequireSampleNo(string sampleNo)
        {
            if (string.IsNullOrWhiteSpace(sampleNo))
            {
                throw new ArgumentException("Barcode is required.");
            }

            return sampleNo.Trim();
        }

        private static string SafeMessage(Exception ex)
        {
            if (ex is UnauthorizedAccessException || ex is InvalidOperationException || ex is ArgumentException)
            {
                return ex.Message;
            }

            return "The barcode could not be approved.";
        }
    }
}
