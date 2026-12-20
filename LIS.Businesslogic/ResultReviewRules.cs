using LIS.DtoModel.Models;
using LIS.DtoModel.Models.ResultReview;
using LIS.DtoModel.Models.TestResultEdit;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace LIS.BusinessLogic
{
    /// <summary>
    /// Pure Result Review rules. Eligibility itself stays in PatientDetailManager.
    /// </summary>
    public static class ResultReviewRules
    {
        public const int MaxBulkBarcodes = 100;

        public static string NormalizeStage(string stage)
        {
            if (string.Equals(stage, ResultReviewStages.Doctor, StringComparison.OrdinalIgnoreCase))
            {
                return ResultReviewStages.Doctor;
            }

            if (string.Equals(stage, ResultReviewStages.Technician, StringComparison.OrdinalIgnoreCase))
            {
                return ResultReviewStages.Technician;
            }

            throw new ArgumentException("Approval stage must be Technician or Doctor.");
        }

        public static bool ExactSampleEquals(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
            {
                return false;
            }

            return string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        public static bool MatchesHisRequestOnly(string sampleNo, string hisRequestNo, string requestedBarcode)
        {
            return !ExactSampleEquals(sampleNo, requestedBarcode)
                && ExactSampleEquals(hisRequestNo, requestedBarcode);
        }

        public static IList<ResultReviewBarcodeDto> GroupEligibleBarcodes(
            IEnumerable<TestRequestDetail> eligibleRequests,
            string search)
        {
            var groups = (eligibleRequests ?? Enumerable.Empty<TestRequestDetail>())
                .Where(r => r != null && !string.IsNullOrWhiteSpace(r.SampleNo))
                .GroupBy(r => r.SampleNo.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g =>
                {
                    var first = g.OrderBy(r => r.Id).First();
                    return new ResultReviewBarcodeDto
                    {
                        SampleNo = first.SampleNo.Trim(),
                        PatientName = first.Patient?.Name,
                        PatientId = first.Patient?.HisPatientId,
                        InvoiceNo = first.HISRequestNo,
                        TestCount = g.Select(r => r.Id).Distinct().Count(),
                        CollectionDate = first.SampleCollectionDate
                    };
                })
                .OrderBy(b => b.SampleNo, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (string.IsNullOrWhiteSpace(search))
            {
                return groups;
            }

            var term = search.Trim();
            return groups
                .Where(b => b.SampleNo.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                .ToList();
        }

        public static IList<string> NormalizeBulkBarcodes(IEnumerable<string> sampleNos)
        {
            var normalized = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var sampleNo in sampleNos ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(sampleNo))
                {
                    continue;
                }

                var value = sampleNo.Trim();
                if (seen.Add(value))
                {
                    normalized.Add(value);
                }
            }

            return normalized;
        }

        public static string BuildFingerprint(IEnumerable<TestResultEditTestDto> tests)
        {
            var builder = new StringBuilder();
            foreach (var test in (tests ?? Enumerable.Empty<TestResultEditTestDto>()).OrderBy(t => t.TestRequestId))
            {
                builder.Append(test.TestRequestId).Append('|')
                    .Append(test.TestResultId).Append('|')
                    .Append(test.ReportStatus).Append('|');
                foreach (var parameter in (test.Parameters ?? new List<TestResultEditParameterDto>()).OrderBy(p => p.DetailId))
                {
                    builder.Append(parameter.DetailId).Append('=')
                        .Append(parameter.ResultValue ?? string.Empty).Append(';');
                }
                builder.Append('#');
            }

            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(builder.ToString()));
                return BitConverter.ToString(hash).Replace("-", string.Empty);
            }
        }

        public static void EnsureFingerprint(string expected, string actual)
        {
            if (string.IsNullOrWhiteSpace(expected))
            {
                throw new InvalidOperationException("The reviewed result set is required.");
            }

            if (!string.Equals(expected.Trim(), actual, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(ResultReviewConcurrency.StaleMessage);
            }
        }

        public static ResultReviewBulkResult SummarizeBulk(IList<ResultReviewOperationResult> outcomes)
        {
            var rows = outcomes ?? new List<ResultReviewOperationResult>();
            var success = rows.Count(r => r.Outcome == "Approved");
            var skipped = rows.Count(r => r.Outcome == "Skipped");
            var partial = rows.Count(r => r.Outcome == "Partial");
            var failed = rows.Count - success - skipped - partial;
            return new ResultReviewBulkResult
            {
                RequestedCount = rows.Count,
                SuccessCount = success,
                FailedCount = failed,
                SkippedCount = skipped,
                ApprovedTestCount = rows.Sum(r => r.ApprovedTestCount),
                PartialSuccess = partial > 0 || (success > 0 && (failed > 0 || skipped > 0)) || (rows.Sum(r => r.ApprovedTestCount) > 0 && (failed > 0 || skipped > 0 || partial > 0)),
                Barcodes = rows
            };
        }
    }
}
