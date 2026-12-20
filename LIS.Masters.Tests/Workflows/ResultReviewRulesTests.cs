using LIS.BusinessLogic;
using LIS.DtoModel.Models;
using LIS.DtoModel.Models.ResultReview;
using LIS.DtoModel.Models.TestResultEdit;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LIS.Masters.Tests.Workflows
{
    [TestClass]
    public class ResultReviewRulesTests
    {
        [TestMethod]
        public void BR003_Multiple_Eligible_Tests_Share_One_Barcode()
        {
            var rows = ResultReviewRules.GroupEligibleBarcodes(new[]
            {
                Request(1, "BRD00125", "INV1"),
                Request(2, "BRD00125", "INV1")
            }, null);

            Assert.AreEqual(1, rows.Count);
            Assert.AreEqual("BRD00125", rows[0].SampleNo);
            Assert.AreEqual(2, rows[0].TestCount);
        }

        [TestMethod]
        public void BR004_Exact_SampleNo_Matching()
        {
            Assert.IsTrue(ResultReviewRules.ExactSampleEquals("BRD00125", "brd00125"));
            Assert.IsFalse(ResultReviewRules.ExactSampleEquals("BRD00125", "BRD00126"));
            Assert.IsFalse(ResultReviewRules.ExactSampleEquals(null, "BRD00125"));
            Assert.IsFalse(ResultReviewRules.ExactSampleEquals("BRD00125", " "));
        }

        [TestMethod]
        public void BR005_SampleNo_Matching_Another_HisRequestNo_Is_Excluded()
        {
            Assert.IsTrue(ResultReviewRules.MatchesHisRequestOnly("OTHER", "BRD00125", "BRD00125"));
            Assert.IsFalse(ResultReviewRules.ExactSampleEquals("OTHER", "BRD00125"));
        }

        [TestMethod]
        public void BR007_Empty_Pending_List_Is_Valid()
        {
            var rows = ResultReviewRules.GroupEligibleBarcodes(new TestRequestDetail[0], null);
            Assert.AreEqual(0, rows.Count);
        }

        [TestMethod]
        public void BR010_Barcode_Search_Filters_SampleNo_Only()
        {
            var rows = ResultReviewRules.GroupEligibleBarcodes(new[]
            {
                Request(1, "BRD00125", "INV-AAA"),
                Request(2, "BRD00999", "BRD00125")
            }, "BRD00125");

            Assert.AreEqual(1, rows.Count);
            Assert.AreEqual("BRD00125", rows[0].SampleNo);
        }

        [TestMethod]
        public void BULK003_Empty_Selection_Normalizes_To_Empty()
        {
            Assert.AreEqual(0, ResultReviewRules.NormalizeBulkBarcodes(new string[0]).Count);
            Assert.AreEqual(0, ResultReviewRules.NormalizeBulkBarcodes(new[] { " ", null }).Count);
        }

        [TestMethod]
        public void BULK004_Duplicate_Barcodes_Are_Processed_Once()
        {
            var rows = ResultReviewRules.NormalizeBulkBarcodes(new[] { "BRD1", "brd1", "BRD2" });
            CollectionAssert.AreEqual(new[] { "BRD1", "BRD2" }, rows.ToArray());
        }

        [TestMethod]
        public void BULK007_Partial_Success_Is_Summarized()
        {
            var summary = ResultReviewRules.SummarizeBulk(new List<ResultReviewOperationResult>
            {
                new ResultReviewOperationResult { Outcome = "Approved", ApprovedTestCount = 2 },
                new ResultReviewOperationResult { Outcome = "Failed", ApprovedTestCount = 0 },
                new ResultReviewOperationResult { Outcome = "Skipped", ApprovedTestCount = 0 }
            });

            Assert.AreEqual(3, summary.RequestedCount);
            Assert.AreEqual(1, summary.SuccessCount);
            Assert.AreEqual(1, summary.FailedCount);
            Assert.AreEqual(1, summary.SkippedCount);
            Assert.AreEqual(2, summary.ApprovedTestCount);
            Assert.IsTrue(summary.PartialSuccess);
        }

        [TestMethod]
        public void CON004_Changed_Results_Fail_Fingerprint_Check()
        {
            var original = ResultReviewRules.BuildFingerprint(new[] { Test("5.1") });
            var changed = ResultReviewRules.BuildFingerprint(new[] { Test("5.8") });
            Assert.AreNotEqual(original, changed);
            try
            {
                ResultReviewRules.EnsureFingerprint(original, changed);
                Assert.Fail("Expected stale result rejection.");
            }
            catch (InvalidOperationException ex)
            {
                Assert.AreEqual(ResultReviewConcurrency.StaleMessage, ex.Message);
            }
        }

        [TestMethod]
        public void Stage_Must_Be_Technician_Or_Doctor()
        {
            Assert.AreEqual("Technician", ResultReviewRules.NormalizeStage("technician"));
            Assert.AreEqual("Doctor", ResultReviewRules.NormalizeStage("Doctor"));
            try
            {
                ResultReviewRules.NormalizeStage("Admin");
                Assert.Fail("Expected invalid stage.");
            }
            catch (ArgumentException)
            {
            }
        }

        private static TestRequestDetail Request(long id, string sampleNo, string invoice)
        {
            return new TestRequestDetail
            {
                Id = id,
                SampleNo = sampleNo,
                HISRequestNo = invoice,
                SampleCollectionDate = new DateTime(2026, 12, 1),
                Patient = new PatientDetail { Name = "Synthetic Patient", HisPatientId = "P1" }
            };
        }

        private static TestResultEditTestDto Test(string value)
        {
            return new TestResultEditTestDto
            {
                TestRequestId = 10,
                TestResultId = 20,
                ReportStatus = 2,
                Parameters = new List<TestResultEditParameterDto>
                {
                    new TestResultEditParameterDto { DetailId = 1, ResultValue = value }
                }
            };
        }
    }
}
