using LIS.BusinessLogic;
using LIS.DtoModel.Interfaces;
using LIS.DtoModel.Models;
using LIS.DtoModel.Models.ResultReview;
using LIS.DtoModel.Models.TestResultEdit;
using LIS.Logger;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LIS.Masters.Tests.Workflows
{
    [TestClass]
    public class ResultReviewManagerTests
    {
        [TestMethod]
        public void BR001_Technician_Pending_List_Uses_ReportGenerated_Queue()
        {
            var fixture = Fixture.Create();
            fixture.Patients.Items = new[] { Request(11, "BRD1", ReportStatusType.ReportGenerated) };

            var pending = fixture.Manager.GetPending(Technician(), "Technician", null);

            Assert.AreEqual(1, pending.PendingCount);
            Assert.AreEqual("BRD1", pending.Barcodes[0].SampleNo);
            Assert.AreEqual(ReportStatusType.ReportGenerated, fixture.Patients.LastStatus);
        }

        [TestMethod]
        public void BR002_Doctor_Pending_List_Uses_TechnicianApproved_Queue()
        {
            var fixture = Fixture.Create();
            fixture.Patients.Items = new[] { Request(21, "BRD2", ReportStatusType.TechnicianApproved) };

            var pending = fixture.Manager.GetPending(Doctor(), "Doctor", null);

            Assert.AreEqual(1, pending.PendingCount);
            Assert.AreEqual("BRD2", pending.Barcodes[0].SampleNo);
            Assert.AreEqual(ReportStatusType.TechnicianApproved, fixture.Patients.LastStatus);
        }

        [TestMethod]
        public void AUTH005_Technician_Cannot_Approve_As_Doctor()
        {
            var fixture = Fixture.Create();
            try
            {
                fixture.Manager.Approve(Technician(), new ResultReviewApproveRequest
                {
                    Stage = "Doctor",
                    SampleNo = "BRD1",
                    Fingerprint = "ABC"
                });
                Assert.Fail("Expected doctor approval to be rejected.");
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        [TestMethod]
        public void AUTH007_Doctor_Cannot_Save_Results()
        {
            var fixture = Fixture.Create();
            try
            {
                fixture.Manager.Save(Doctor(), new ResultReviewSaveRequest
                {
                    Stage = "Doctor",
                    SampleNo = "BRD1",
                    Fingerprint = "ABC",
                    Tests = new List<TestResultEditSaveRequest>()
                });
                Assert.Fail("Expected doctor save to be rejected.");
            }
            catch (UnauthorizedAccessException)
            {
            }

            Assert.AreEqual(0, fixture.Editor.SaveCalls);
        }

        [TestMethod]
        public void BR006_Unknown_Barcode_Is_Rejected()
        {
            var fixture = Fixture.Create();
            try
            {
                fixture.Manager.GetBarcode(Technician(), "Technician", "MISSING");
                Assert.Fail("Expected not found.");
            }
            catch (InvalidOperationException ex)
            {
                StringAssert.Contains(ex.Message, "No test booking");
            }
        }

        [TestMethod]
        public void AP001_Technician_Approval_Calls_Existing_Review()
        {
            var fixture = ReadyTechnicianBarcode();
            var detail = fixture.Manager.GetBarcode(Technician(), "Technician", "BRD1");

            var result = fixture.Manager.Approve(Technician(), new ResultReviewApproveRequest
            {
                Stage = "Technician",
                SampleNo = "BRD1",
                Fingerprint = detail.Fingerprint
            });

            Assert.AreEqual("Approved", result.Outcome);
            Assert.AreEqual(1, fixture.Requests.TechnicianReviews.Count);
            Assert.AreEqual(ReportStatusType.TechnicianApproved, fixture.Requests.TechnicianReviews[0].Status);
            Assert.AreEqual(0, fixture.Requests.DoctorReviews.Count);
        }

        [TestMethod]
        public void AP002_Doctor_Approval_Calls_Existing_Doctor_Review()
        {
            var fixture = ReadyDoctorBarcode();
            var detail = fixture.Manager.GetBarcode(Doctor(), "Doctor", "BRD2");

            var result = fixture.Manager.Approve(Doctor(), new ResultReviewApproveRequest
            {
                Stage = "Doctor",
                SampleNo = "BRD2",
                Fingerprint = detail.Fingerprint
            });

            Assert.AreEqual("Approved", result.Outcome);
            Assert.AreEqual(1, fixture.Requests.DoctorReviews.Count);
            Assert.AreEqual(ReportStatusType.DoctorApproved, fixture.Requests.DoctorReviews[0].Status);
        }

        [TestMethod]
        public void AP004_Already_Ineligible_Barcode_Is_Skipped_On_Bulk()
        {
            var fixture = Fixture.Create();
            var result = fixture.Manager.ApproveBulk(Technician(), new ResultReviewBulkApproveRequest
            {
                Stage = "Technician",
                SampleNos = new[] { "BRD1" }
            });

            Assert.AreEqual(1, result.SkippedCount);
            Assert.AreEqual(0, fixture.Requests.TechnicianReviews.Count);
        }

        [TestMethod]
        public void REJ001_Technician_Rejection_Uses_Selected_Test_Only()
        {
            var fixture = ReadyTechnicianBarcode();
            fixture.Patients.Items = new[]
            {
                Request(11, "BRD1", ReportStatusType.ReportGenerated),
                Request(12, "BRD1", ReportStatusType.ReportGenerated)
            };
            fixture.Editor.Samples["BRD1"].Tests.Add(Sample("BRD1", 12, 32, 2, true).Tests[0]);

            var detail = fixture.Manager.GetBarcode(Technician(), "Technician", "BRD1");
            fixture.Manager.Reject(Technician(), new ResultReviewRejectRequest
            {
                Stage = "Technician",
                SampleNo = "BRD1",
                TestRequestId = 12,
                Fingerprint = detail.Tests.First(t => t.TestRequestId == 12).Fingerprint
            });

            Assert.AreEqual(1, fixture.Requests.TechnicianReviews.Count);
            Assert.AreEqual(12, fixture.Requests.TechnicianReviews[0].Id);
            Assert.AreEqual(ReportStatusType.TechnicianRejected, fixture.Requests.TechnicianReviews[0].Status);
        }

        [TestMethod]
        public void REJ006_Selected_Barcodes_Do_Not_Change_Rejection_Target()
        {
            var fixture = ReadyTechnicianBarcode();
            var detail = fixture.Manager.GetBarcode(Technician(), "Technician", "BRD1");
            fixture.Manager.Reject(Technician(), new ResultReviewRejectRequest
            {
                Stage = "Technician",
                SampleNo = "BRD1",
                TestRequestId = 11,
                Fingerprint = detail.Tests[0].Fingerprint
            });

            Assert.AreEqual(11, fixture.Requests.TechnicianReviews[0].Id);
        }

        [TestMethod]
        public void EDIT001_Technician_Save_Uses_Existing_Editor()
        {
            var fixture = ReadyTechnicianBarcode();
            var detail = fixture.Manager.GetBarcode(Technician(), "Technician", "BRD1");

            var saved = fixture.Manager.Save(TechnicianEdit(), new ResultReviewSaveRequest
            {
                Stage = "Technician",
                SampleNo = "BRD1",
                Fingerprint = detail.Fingerprint,
                Tests = new List<TestResultEditSaveRequest>
                {
                    new TestResultEditSaveRequest { TestRequestId = 11, TestResultId = 31, Parameters = new List<TestResultEditParameterSaveDto>() }
                }
            });

            Assert.IsTrue(saved.Success);
            Assert.AreEqual(1, fixture.Editor.SaveCalls);
            Assert.AreEqual(11, fixture.Editor.LastSave.TestRequestId);
        }

        [TestMethod]
        public void EDIT008_Save_Rejects_Unrelated_Test_Request()
        {
            var fixture = ReadyTechnicianBarcode();
            var detail = fixture.Manager.GetBarcode(Technician(), "Technician", "BRD1");
            try
            {
                fixture.Manager.Save(TechnicianEdit(), new ResultReviewSaveRequest
                {
                    Stage = "Technician",
                    SampleNo = "BRD1",
                    Fingerprint = detail.Fingerprint,
                    Tests = new List<TestResultEditSaveRequest>
                    {
                        new TestResultEditSaveRequest { TestRequestId = 99, TestResultId = 31 }
                    }
                });
                Assert.Fail("Expected unrelated test rejection.");
            }
            catch (InvalidOperationException)
            {
            }
        }

        [TestMethod]
        public void BULK001_Multiple_Technician_Barcodes_Are_Approved_Independently()
        {
            var fixture = Fixture.Create();
            fixture.Patients.Items = new[]
            {
                Request(11, "BRD1", ReportStatusType.ReportGenerated),
                Request(12, "BRD2", ReportStatusType.ReportGenerated)
            };
            fixture.Requests.ById[11] = fixture.Patients.Items[0];
            fixture.Requests.ById[12] = fixture.Patients.Items[1];

            var result = fixture.Manager.ApproveBulk(Technician(), new ResultReviewBulkApproveRequest
            {
                Stage = "Technician",
                SampleNos = new[] { "BRD1", "BRD2" }
            });

            Assert.AreEqual(2, result.SuccessCount);
            Assert.AreEqual(2, result.ApprovedTestCount);
            Assert.IsFalse(result.PartialSuccess);
        }

        [TestMethod]
        public void BULK010_Unauthorized_Stage_Is_Rejected()
        {
            var fixture = Fixture.Create();
            try
            {
                fixture.Manager.ApproveBulk(Technician(), new ResultReviewBulkApproveRequest
                {
                    Stage = "Doctor",
                    SampleNos = new[] { "BRD1" }
                });
                Assert.Fail("Expected unauthorized bulk approval.");
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        [TestMethod]
        public void CON001_Two_Reviewers_Can_Open_The_Same_Barcode()
        {
            var fixture = ReadyTechnicianBarcode();
            var first = fixture.Manager.GetBarcode(Technician(), "Technician", "BRD1");
            var second = fixture.Manager.GetBarcode(TechnicianEdit(), "Technician", "BRD1");
            Assert.AreEqual(first.Fingerprint, second.Fingerprint);
            Assert.AreEqual(1, first.Tests.Count);
        }

        [TestMethod]
        public void CON002_Second_Save_With_Stale_Fingerprint_Is_Rejected()
        {
            var fixture = ReadyTechnicianBarcode();
            var detail = fixture.Manager.GetBarcode(TechnicianEdit(), "Technician", "BRD1");
            var original = detail.Tests[0].Fingerprint;

            fixture.Manager.Save(TechnicianEdit(), SaveRequest(detail, "14.0"));

            try
            {
                fixture.Manager.Save(TechnicianEdit(), new ResultReviewSaveRequest
                {
                    Stage = "Technician",
                    SampleNo = "BRD1",
                    Tests = new List<TestResultEditSaveRequest>
                    {
                        new TestResultEditSaveRequest
                        {
                            TestRequestId = 11,
                            TestResultId = 31,
                            ExpectedFingerprint = original,
                            Parameters = new List<TestResultEditParameterSaveDto>
                            {
                                new TestResultEditParameterSaveDto { DetailId = 1, ResultValue = "15.0" }
                            }
                        }
                    }
                });
                Assert.Fail("Expected stale save rejection.");
            }
            catch (InvalidOperationException ex)
            {
                Assert.AreEqual(ResultReviewConcurrency.StaleMessage, ex.Message);
            }

            Assert.AreEqual(1, fixture.Editor.SaveCalls);
            Assert.AreEqual("14.0", fixture.Editor.Samples["BRD1"].Tests[0].Parameters[0].ResultValue);
        }

        [TestMethod]
        public void CON003_Stale_Approval_After_Save_Is_Prevented()
        {
            var fixture = ReadyTechnicianBarcode();
            var detail = fixture.Manager.GetBarcode(Technician(), "Technician", "BRD1");
            fixture.Requests.CurrentFingerprints[11] = "NEWER";

            var result = fixture.Manager.Approve(Technician(), ApproveRequest(detail));

            Assert.AreEqual(0, result.ApprovedTestCount);
            Assert.AreEqual(0, fixture.Requests.TechnicianReviews.Count);
            StringAssert.Contains(result.Message, ResultReviewConcurrency.StaleMessage);
        }

        [TestMethod]
        public void CON004_Stale_Rejection_Is_Prevented()
        {
            var fixture = ReadyTechnicianBarcode();
            var detail = fixture.Manager.GetBarcode(Technician(), "Technician", "BRD1");
            fixture.Requests.CurrentFingerprints[11] = "NEWER";
            try
            {
                fixture.Manager.Reject(Technician(), new ResultReviewRejectRequest
                {
                    Stage = "Technician",
                    SampleNo = "BRD1",
                    TestRequestId = 11,
                    Fingerprint = detail.Tests[0].Fingerprint
                });
                Assert.Fail("Expected stale rejection.");
            }
            catch (InvalidOperationException ex)
            {
                Assert.AreEqual(ResultReviewConcurrency.StaleMessage, ex.Message);
            }

            Assert.AreEqual(0, fixture.Requests.TechnicianReviews.Count);
        }

        [TestMethod]
        public void CON005_Second_Technician_Approval_Is_Not_Duplicated()
        {
            var fixture = ReadyTechnicianBarcode();
            var detail = fixture.Manager.GetBarcode(Technician(), "Technician", "BRD1");
            fixture.Manager.Approve(Technician(), ApproveRequest(detail));
            fixture.Patients.Items[0].ReportStatus = ReportStatusType.TechnicianApproved;

            var second = fixture.Manager.ApproveBulk(Technician(), new ResultReviewBulkApproveRequest
            {
                Stage = "Technician",
                SampleNos = new[] { "BRD1" }
            });

            Assert.AreEqual(1, fixture.Requests.TechnicianReviews.Count);
            Assert.AreEqual(1, second.SkippedCount);
        }

        [TestMethod]
        public void CON006_Approval_Then_Rejection_Does_Not_Conflict()
        {
            var fixture = ReadyTechnicianBarcode();
            var detail = fixture.Manager.GetBarcode(Technician(), "Technician", "BRD1");
            fixture.Manager.Approve(Technician(), ApproveRequest(detail));
            fixture.Patients.Items = new TestRequestDetail[0];

            try
            {
                fixture.Manager.Reject(Technician(), new ResultReviewRejectRequest
                {
                    Stage = "Technician",
                    SampleNo = "BRD1",
                    TestRequestId = 11,
                    Fingerprint = detail.Tests[0].Fingerprint
                });
                Assert.Fail("Expected processed rejection.");
            }
            catch (InvalidOperationException)
            {
            }

            Assert.AreEqual(1, fixture.Requests.TechnicianReviews.Count);
            Assert.AreEqual(ReportStatusType.TechnicianApproved, fixture.Requests.TechnicianReviews[0].Status);
        }

        [TestMethod]
        public void CON007_Individual_And_Bulk_Approval_Do_Not_Duplicate()
        {
            var fixture = ReadyTechnicianBarcode();
            var detail = fixture.Manager.GetBarcode(Technician(), "Technician", "BRD1");
            fixture.Manager.Approve(Technician(), ApproveRequest(detail));
            fixture.Patients.Items[0].ReportStatus = ReportStatusType.TechnicianApproved;

            var bulk = fixture.Manager.ApproveBulk(Technician(), new ResultReviewBulkApproveRequest
            {
                Stage = "Technician",
                SampleNos = new[] { "BRD1" }
            });

            Assert.AreEqual(1, fixture.Requests.TechnicianReviews.Count);
            Assert.AreEqual(0, bulk.SuccessCount);
        }

        [TestMethod]
        public void CON008_Second_Doctor_Approval_Is_Not_Duplicated()
        {
            var fixture = ReadyDoctorBarcode();
            var detail = fixture.Manager.GetBarcode(Doctor(), "Doctor", "BRD2");
            fixture.Manager.Approve(Doctor(), new ResultReviewApproveRequest
            {
                Stage = "Doctor",
                SampleNo = "BRD2",
                Fingerprint = detail.Fingerprint
            });
            fixture.Patients.Items[0].ReportStatus = ReportStatusType.DoctorApproved;

            var second = fixture.Manager.ApproveBulk(Doctor(), new ResultReviewBulkApproveRequest
            {
                Stage = "Doctor",
                SampleNos = new[] { "BRD2" }
            });

            Assert.AreEqual(1, fixture.Requests.DoctorReviews.Count);
            Assert.AreEqual(1, second.SkippedCount);
        }

        [TestMethod]
        public void CON009_Doctor_Approval_Then_Rejection_Does_Not_Conflict()
        {
            var fixture = ReadyDoctorBarcode();
            var detail = fixture.Manager.GetBarcode(Doctor(), "Doctor", "BRD2");
            fixture.Manager.Approve(Doctor(), new ResultReviewApproveRequest
            {
                Stage = "Doctor",
                SampleNo = "BRD2",
                Fingerprint = detail.Fingerprint
            });
            fixture.Patients.Items = new TestRequestDetail[0];
            try
            {
                fixture.Manager.Reject(Doctor(), new ResultReviewRejectRequest
                {
                    Stage = "Doctor",
                    SampleNo = "BRD2",
                    TestRequestId = 21,
                    Fingerprint = detail.Tests[0].Fingerprint
                });
                Assert.Fail("Expected processed rejection.");
            }
            catch (InvalidOperationException)
            {
            }

            Assert.AreEqual(1, fixture.Requests.DoctorReviews.Count);
        }

        [TestMethod]
        public void CON010_Existing_And_New_Review_Paths_Share_Status_Guard()
        {
            Assert.IsTrue(ResultReviewConcurrency.IsEligibleForAction("Technician", ReportStatusType.ReportGenerated, ReportStatusType.TechnicianApproved));
            Assert.IsFalse(ResultReviewConcurrency.IsEligibleForAction("Technician", ReportStatusType.TechnicianApproved, ReportStatusType.TechnicianApproved));
            Assert.IsFalse(ResultReviewConcurrency.IsEligibleForAction("Doctor", ReportStatusType.DoctorApproved, ReportStatusType.DoctorApproved));
        }

        [TestMethod]
        public void CON011_Bulk_Continues_After_One_Fingerprint_Conflict()
        {
            var fixture = Fixture.Create();
            fixture.Patients.Items = new[]
            {
                Request(11, "BRD1", ReportStatusType.ReportGenerated),
                Request(12, "BRD2", ReportStatusType.ReportGenerated)
            };
            fixture.Requests.ById[11] = fixture.Patients.Items[0];
            fixture.Requests.ById[12] = fixture.Patients.Items[1];
            fixture.Requests.CurrentFingerprints[11] = "STALE";

            var result = fixture.Manager.ApproveBulk(Technician(), new ResultReviewBulkApproveRequest
            {
                Stage = "Technician",
                SampleNos = new[] { "BRD1", "BRD2" },
                Fingerprints = new List<ResultReviewBarcodeFingerprint>
                {
                    new ResultReviewBarcodeFingerprint
                    {
                        SampleNo = "BRD1",
                        TestFingerprints = new List<ResultReviewTestFingerprint>
                        {
                            new ResultReviewTestFingerprint { TestRequestId = 11, Fingerprint = "OLD" }
                        }
                    }
                }
            });

            Assert.AreEqual(1, result.ApprovedTestCount);
            Assert.AreEqual(1, fixture.Requests.TechnicianReviews.Count);
            Assert.AreEqual(12, fixture.Requests.TechnicianReviews[0].Id);
            Assert.IsTrue(result.PartialSuccess || result.SkippedCount + result.FailedCount > 0);
        }

        [TestMethod]
        public void CON012_Successful_Test_Approval_Is_Retained_When_Sibling_Fails()
        {
            var fixture = ReadyTechnicianBarcode();
            fixture.Patients.Items = new[]
            {
                Request(11, "BRD1", ReportStatusType.ReportGenerated),
                Request(12, "BRD1", ReportStatusType.ReportGenerated)
            };
            fixture.Requests.ById[11] = fixture.Patients.Items[0];
            fixture.Requests.ById[12] = fixture.Patients.Items[1];
            fixture.Editor.Samples["BRD1"].Tests.Add(Sample("BRD1", 12, 32, 2, true).Tests[0]);
            var detail = fixture.Manager.GetBarcode(Technician(), "Technician", "BRD1");
            fixture.Requests.CurrentFingerprints[12] = "NEWER";

            var result = fixture.Manager.Approve(Technician(), ApproveRequest(detail));

            Assert.AreEqual(1, result.ApprovedTestCount);
            Assert.AreEqual("Partial", result.Outcome);
            Assert.AreEqual(1, fixture.Requests.TechnicianReviews.Count);
            Assert.AreEqual(11, fixture.Requests.TechnicianReviews[0].Id);
            Assert.AreEqual(ReportStatusType.TechnicianApproved, fixture.Requests.ById[11].ReportStatus);
        }

        [TestMethod]
        public void CON013_Refresh_After_Conflict_Shows_Latest_Result()
        {
            var fixture = ReadyTechnicianBarcode();
            var detail = fixture.Manager.GetBarcode(TechnicianEdit(), "Technician", "BRD1");
            fixture.Manager.Save(TechnicianEdit(), SaveRequest(detail, "14.4"));
            var refreshed = fixture.Manager.GetBarcode(TechnicianEdit(), "Technician", "BRD1");
            Assert.AreEqual("14.4", refreshed.Tests[0].Parameters[0].ResultValue);
            Assert.AreNotEqual(detail.Fingerprint, refreshed.Fingerprint);
        }

        [TestMethod]
        public void CON014_Retry_After_Refresh_Succeeds()
        {
            var fixture = ReadyTechnicianBarcode();
            var detail = fixture.Manager.GetBarcode(TechnicianEdit(), "Technician", "BRD1");
            fixture.Manager.Save(TechnicianEdit(), SaveRequest(detail, "14.4"));
            var refreshed = fixture.Manager.GetBarcode(TechnicianEdit(), "Technician", "BRD1");
            var saved = fixture.Manager.Save(TechnicianEdit(), SaveRequest(refreshed, "14.8"));
            Assert.IsTrue(saved.Success);
            Assert.AreEqual("14.8", fixture.Editor.Samples["BRD1"].Tests[0].Parameters[0].ResultValue);
        }

        [TestMethod]
        public void CON015_Duplicate_Doctor_Approval_Does_Not_Call_Review_Twice()
        {
            var fixture = ReadyDoctorBarcode();
            var detail = fixture.Manager.GetBarcode(Doctor(), "Doctor", "BRD2");
            fixture.Manager.Approve(Doctor(), new ResultReviewApproveRequest
            {
                Stage = "Doctor",
                SampleNo = "BRD2",
                Fingerprint = detail.Fingerprint
            });
            fixture.Patients.Items[0].ReportStatus = ReportStatusType.DoctorApproved;
            fixture.Manager.ApproveBulk(Doctor(), new ResultReviewBulkApproveRequest
            {
                Stage = "Doctor",
                SampleNos = new[] { "BRD2" }
            });
            Assert.AreEqual(1, fixture.Requests.DoctorReviews.Count);
        }

        [TestMethod]
        public void CON016_Different_Test_Requests_Are_Independent()
        {
            var fixture = Fixture.Create();
            fixture.Patients.Items = new[]
            {
                Request(11, "BRD1", ReportStatusType.ReportGenerated),
                Request(12, "BRD2", ReportStatusType.ReportGenerated)
            };
            fixture.Requests.ById[11] = fixture.Patients.Items[0];
            fixture.Requests.ById[12] = fixture.Patients.Items[1];
            fixture.Requests.CurrentFingerprints[11] = "NEWER";

            var result = fixture.Manager.ApproveBulk(Technician(), new ResultReviewBulkApproveRequest
            {
                Stage = "Technician",
                SampleNos = new[] { "BRD1", "BRD2" },
                Fingerprints = new List<ResultReviewBarcodeFingerprint>
                {
                    new ResultReviewBarcodeFingerprint
                    {
                        SampleNo = "BRD1",
                        TestFingerprints = new List<ResultReviewTestFingerprint>
                        {
                            new ResultReviewTestFingerprint { TestRequestId = 11, Fingerprint = "OLD" }
                        }
                    }
                }
            });

            Assert.AreEqual(1, fixture.Requests.TechnicianReviews.Count);
            Assert.AreEqual(12, fixture.Requests.TechnicianReviews[0].Id);
            Assert.AreEqual(1, result.ApprovedTestCount);
        }

        [TestMethod]
        public void CON017_Calculated_Value_Change_Updates_Fingerprint()
        {
            var original = Sample("BRD1", 11, 31, 2, true).Tests[0];
            original.Fingerprint = ResultReviewRules.BuildFingerprint(new[] { original });
            original.Parameters[1].ResultValue = "41";
            var changed = ResultReviewRules.BuildFingerprint(new[] { original });
            Assert.AreNotEqual(original.Fingerprint, changed);
        }

        [TestMethod]
        public void CON018_Rerun_Status_New_Remains_Outside_Fingerprint_Guard()
        {
            Assert.IsFalse(ResultReviewConcurrency.IsEligibleForAction("Technician", ReportStatusType.New, ReportStatusType.TechnicianApproved));
            var source = System.IO.File.ReadAllText(@"d:\Project\LMS\avs-lis\LIS.Businesslogic\TestRequestDetailsManager.cs");
            StringAssert.Contains(source, "if (reportStatusType == ReportStatusType.New)");
            StringAssert.Contains(source, "CreateNewTestRequest(Id)");
        }

        [TestMethod]
        public void CON019_Bulk_Reports_Already_Processed_Tests()
        {
            var fixture = Fixture.Create();
            var result = fixture.Manager.ApproveBulk(Technician(), new ResultReviewBulkApproveRequest
            {
                Stage = "Technician",
                SampleNos = new[] { "BRD1" }
            });
            Assert.AreEqual(1, result.SkippedCount);
            Assert.AreEqual(ResultReviewConcurrency.ProcessedMessage, result.Barcodes[0].Message);
        }

        [TestMethod]
        public void CON020_Manipulated_Fingerprint_Is_Rejected()
        {
            var fixture = ReadyTechnicianBarcode();
            var detail = fixture.Manager.GetBarcode(Technician(), "Technician", "BRD1");
            try
            {
                fixture.Manager.Approve(Technician(), new ResultReviewApproveRequest
                {
                    Stage = "Technician",
                    SampleNo = "BRD1",
                    Fingerprint = "MANIPULATED"
                });
                Assert.Fail("Expected manipulated fingerprint rejection.");
            }
            catch (InvalidOperationException ex)
            {
                Assert.AreEqual(ResultReviewConcurrency.StaleMessage, ex.Message);
            }

            Assert.AreEqual(0, fixture.Requests.TechnicianReviews.Count);
            Assert.IsFalse(string.IsNullOrWhiteSpace(detail.Fingerprint));
        }

        [TestMethod]
        public void AUTH_Doctor_Cannot_Approve_Without_Authority()
        {
            var fixture = ReadyDoctorBarcode();
            try
            {
                fixture.Manager.Approve(Technician(), new ResultReviewApproveRequest
                {
                    Stage = "Doctor",
                    SampleNo = "BRD2",
                    Fingerprint = "ABC"
                });
                Assert.Fail("Expected unauthorized.");
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        [TestMethod]
        public void CALC012_Doctor_Detail_Is_Read_Only()
        {
            var fixture = ReadyDoctorBarcode();
            var detail = fixture.Manager.GetBarcode(Doctor(), "Doctor", "BRD2");
            Assert.IsFalse(detail.CanEdit);
            Assert.IsTrue(detail.Tests.All(t => t.CanEdit == false));
            Assert.IsTrue(detail.Tests.SelectMany(t => t.Parameters).All(p => p.IsEditable == false));
            Assert.AreEqual(0, fixture.Editor.SaveCalls);
        }

        [TestMethod]
        public void CTX001_Context_Reports_Technician_Doctor_And_Combined_Authority()
        {
            var fixture = Fixture.Create();
            var technician = fixture.Manager.GetContext(TechnicianEdit());
            Assert.IsTrue(technician.CanTechnician);
            Assert.IsFalse(technician.CanDoctor);
            Assert.IsTrue(technician.CanEdit);
            Assert.AreEqual("Technician", technician.DefaultStage);
            Assert.IsFalse(technician.RequiresStageSelection);

            var doctor = fixture.Manager.GetContext(Doctor());
            Assert.IsFalse(doctor.CanTechnician);
            Assert.IsTrue(doctor.CanDoctor);
            Assert.IsFalse(doctor.CanEdit);
            Assert.AreEqual("Doctor", doctor.DefaultStage);

            var both = TechnicianEdit();
            both.CanDoctorApprove = true;
            var combined = fixture.Manager.GetContext(both);
            Assert.IsTrue(combined.RequiresStageSelection);
            Assert.AreEqual("Technician", combined.DefaultStage);

            try
            {
                fixture.Manager.GetContext(new ResultReviewActor());
                Assert.Fail("Expected missing module access to be rejected.");
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        [TestMethod]
        public void EDIT_Save_Requires_A_Request_And_At_Least_One_Test()
        {
            var fixture = ReadyTechnicianBarcode();
            try
            {
                fixture.Manager.Save(TechnicianEdit(), null);
                Assert.Fail("Expected missing save request.");
            }
            catch (ArgumentException)
            {
            }

            var detail = fixture.Manager.GetBarcode(TechnicianEdit(), "Technician", "BRD1");
            try
            {
                fixture.Manager.Save(TechnicianEdit(), new ResultReviewSaveRequest
                {
                    Stage = "Technician",
                    SampleNo = "BRD1",
                    Fingerprint = detail.Fingerprint,
                    Tests = new List<TestResultEditSaveRequest>()
                });
                Assert.Fail("Expected empty save to be rejected.");
            }
            catch (ArgumentException)
            {
            }
        }

        [TestMethod]
        public void EDIT_Save_Rejects_A_Result_That_Does_Not_Belong_To_The_Barcode()
        {
            var fixture = ReadyTechnicianBarcode();
            var detail = fixture.Manager.GetBarcode(TechnicianEdit(), "Technician", "BRD1");
            try
            {
                fixture.Manager.Save(TechnicianEdit(), new ResultReviewSaveRequest
                {
                    Stage = "Technician",
                    SampleNo = "BRD1",
                    Fingerprint = detail.Fingerprint,
                    Tests = new List<TestResultEditSaveRequest>
                    {
                        new TestResultEditSaveRequest { TestRequestId = 11, TestResultId = 99 }
                    }
                });
                Assert.Fail("Expected mismatched result rejection.");
            }
            catch (InvalidOperationException ex)
            {
                StringAssert.Contains(ex.Message, "does not belong");
            }
        }

        [TestMethod]
        public void EDIT_Save_Without_Any_Fingerprint_Is_Rejected()
        {
            var fixture = ReadyTechnicianBarcode();
            try
            {
                fixture.Manager.Save(TechnicianEdit(), new ResultReviewSaveRequest
                {
                    Stage = "Technician",
                    SampleNo = "BRD1",
                    Tests = new List<TestResultEditSaveRequest>
                    {
                        new TestResultEditSaveRequest { TestRequestId = 11, TestResultId = 31 }
                    }
                });
                Assert.Fail("Expected missing fingerprint rejection.");
            }
            catch (InvalidOperationException ex)
            {
                StringAssert.Contains(ex.Message, "reviewed result set");
            }

            Assert.AreEqual(0, fixture.Editor.SaveCalls);
        }

        [TestMethod]
        public void PREV001_Technician_Preview_Uses_The_Existing_Editor()
        {
            var fixture = ReadyTechnicianBarcode();
            var preview = fixture.Manager.Preview(TechnicianEdit(), "Technician", "BRD1", new TestResultEditPreviewRequest
            {
                TestRequestId = 11,
                TestResultId = 31
            });

            Assert.AreEqual(11, preview.TestRequestId);
            Assert.AreEqual(1, fixture.Editor.PreviewCalls);

            try
            {
                fixture.Manager.Preview(Doctor(), "Doctor", "BRD1", new TestResultEditPreviewRequest { TestRequestId = 11 });
                Assert.Fail("Expected doctor preview to be rejected.");
            }
            catch (UnauthorizedAccessException)
            {
            }

            try
            {
                fixture.Manager.Preview(TechnicianEdit(), "Technician", "BRD1", null);
                Assert.Fail("Expected missing preview request.");
            }
            catch (ArgumentException)
            {
            }

            try
            {
                fixture.Manager.Preview(TechnicianEdit(), "Technician", "BRD1", new TestResultEditPreviewRequest { TestRequestId = 99 });
                Assert.Fail("Expected unrelated preview request.");
            }
            catch (InvalidOperationException)
            {
            }
        }

        [TestMethod]
        public void AP_Approval_Requires_A_Reviewed_Fingerprint()
        {
            var fixture = ReadyTechnicianBarcode();
            try
            {
                fixture.Manager.Approve(Technician(), null);
                Assert.Fail("Expected missing approval request.");
            }
            catch (ArgumentException)
            {
            }

            try
            {
                fixture.Manager.Approve(Technician(), new ResultReviewApproveRequest
                {
                    Stage = "Technician",
                    SampleNo = "BRD1"
                });
                Assert.Fail("Expected missing fingerprint.");
            }
            catch (InvalidOperationException ex)
            {
                StringAssert.Contains(ex.Message, "reviewed result set");
            }

            Assert.AreEqual(0, fixture.Requests.TechnicianReviews.Count);
        }

        [TestMethod]
        public void AP_Per_Test_Fingerprints_Are_Accepted_Without_A_Barcode_Fingerprint()
        {
            var fixture = ReadyTechnicianBarcode();
            var detail = fixture.Manager.GetBarcode(Technician(), "Technician", "BRD1");
            var result = fixture.Manager.Approve(Technician(), new ResultReviewApproveRequest
            {
                Stage = "Technician",
                SampleNo = "BRD1",
                TestFingerprints = new List<ResultReviewTestFingerprint>
                {
                    null,
                    new ResultReviewTestFingerprint { TestRequestId = 11, Fingerprint = detail.Tests[0].Fingerprint }
                }
            });

            Assert.AreEqual("Approved", result.Outcome);
            Assert.AreEqual(detail.Tests[0].Fingerprint, fixture.Requests.TechnicianReviews[0].Fingerprint);
        }

        [TestMethod]
        public void REJ_Rejection_Validates_Request_Test_And_Fingerprint()
        {
            var fixture = ReadyTechnicianBarcode();
            try
            {
                fixture.Manager.Reject(Technician(), null);
                Assert.Fail("Expected missing rejection request.");
            }
            catch (ArgumentException)
            {
            }

            try
            {
                fixture.Manager.Reject(Technician(), new ResultReviewRejectRequest
                {
                    Stage = "Technician",
                    SampleNo = "BRD1",
                    Fingerprint = "ABC"
                });
                Assert.Fail("Expected missing test request.");
            }
            catch (ArgumentException)
            {
            }

            var detail = fixture.Manager.GetBarcode(Technician(), "Technician", "BRD1");
            try
            {
                fixture.Manager.Reject(Technician(), new ResultReviewRejectRequest
                {
                    Stage = "Technician",
                    SampleNo = "BRD1",
                    TestRequestId = 11
                });
                Assert.Fail("Expected missing rejection fingerprint.");
            }
            catch (InvalidOperationException ex)
            {
                StringAssert.Contains(ex.Message, "reviewed result set");
            }

            var doctor = ReadyDoctorBarcode();
            var doctorDetail = doctor.Manager.GetBarcode(Doctor(), "Doctor", "BRD2");
            var rejected = doctor.Manager.Reject(Doctor(), new ResultReviewRejectRequest
            {
                Stage = "Doctor",
                SampleNo = "BRD2",
                TestRequestId = 21,
                Fingerprint = doctorDetail.Tests[0].Fingerprint
            });
            Assert.IsTrue(rejected.Success);
            Assert.AreEqual(ReportStatusType.DoctorRejected, doctor.Requests.DoctorReviews[0].Status);

            var approveOnly = Technician();
            approveOnly.CanTechnicianReject = false;
            try
            {
                fixture.Manager.Reject(approveOnly, new ResultReviewRejectRequest
                {
                    Stage = "Technician",
                    SampleNo = "BRD1",
                    TestRequestId = 11,
                    Fingerprint = detail.Tests[0].Fingerprint
                });
                Assert.Fail("Expected rejection authority check.");
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        [TestMethod]
        public void BULK_Rejects_Missing_Empty_And_Oversized_Selections()
        {
            var fixture = Fixture.Create();
            try
            {
                fixture.Manager.ApproveBulk(Technician(), null);
                Assert.Fail("Expected missing bulk request.");
            }
            catch (ArgumentException)
            {
            }

            try
            {
                fixture.Manager.ApproveBulk(Technician(), new ResultReviewBulkApproveRequest
                {
                    Stage = "Technician",
                    SampleNos = new string[0]
                });
                Assert.Fail("Expected empty bulk selection.");
            }
            catch (ArgumentException)
            {
            }

            var tooMany = Enumerable.Range(1, ResultReviewRules.MaxBulkBarcodes + 1).Select(i => "BRD" + i).ToArray();
            try
            {
                fixture.Manager.ApproveBulk(Technician(), new ResultReviewBulkApproveRequest
                {
                    Stage = "Technician",
                    SampleNos = tooMany
                });
                Assert.Fail("Expected bulk size limit.");
            }
            catch (ArgumentException ex)
            {
                StringAssert.Contains(ex.Message, "maximum");
            }
        }

        [TestMethod]
        public void BULK_Partial_And_Failed_Outcomes_Keep_Successful_Approvals()
        {
            var fixture = Fixture.Create();
            var first = Request(11, "BRD1", ReportStatusType.ReportGenerated);
            var second = Request(12, "BRD1", ReportStatusType.ReportGenerated);
            fixture.Patients.Items = new[] { first, second };
            fixture.Requests.BySample["BRD1"] = new[] { first, second };
            fixture.Requests.ById[11] = first;
            fixture.Requests.ById[12] = second;
            fixture.Requests.FailIds[12] = new InvalidOperationException("already processed");

            var partial = fixture.Manager.ApproveBulk(Technician(), new ResultReviewBulkApproveRequest
            {
                Stage = "Technician",
                SampleNos = new[] { "BRD1" }
            });
            Assert.IsTrue(partial.PartialSuccess);
            Assert.AreEqual(1, partial.ApprovedTestCount);
            Assert.AreEqual("Partial", partial.Barcodes[0].Outcome);
            Assert.AreEqual(ReportStatusType.TechnicianApproved, first.ReportStatus);
            Assert.AreEqual(ReportStatusType.ReportGenerated, second.ReportStatus);

            var failedFixture = ReadyTechnicianBarcode();
            failedFixture.Requests.FailIds[11] = new Exception("disk");
            var failed = failedFixture.Manager.ApproveBulk(Technician(), new ResultReviewBulkApproveRequest
            {
                Stage = "Technician",
                SampleNos = new[] { "BRD1" }
            });
            Assert.AreEqual(1, failed.FailedCount);
            Assert.AreEqual("Failed", failed.Barcodes[0].Outcome);
            Assert.AreEqual("disk", failed.Barcodes[0].Message);
            Assert.AreEqual(ReportStatusType.ReportGenerated, failedFixture.Patients.Items[0].ReportStatus);

            var broken = ReadyTechnicianBarcode();
            broken.Patients.ThrowOnGet = new Exception("list failed");
            var unexpected = broken.Manager.ApproveBulk(Technician(), new ResultReviewBulkApproveRequest
            {
                Stage = "Technician",
                SampleNos = new[] { "BRD1" }
            });
            Assert.AreEqual(1, unexpected.FailedCount);
            Assert.AreEqual("The barcode could not be approved.", unexpected.Barcodes[0].Message);
        }

        [TestMethod]
        public void DET001_Detail_Requires_A_Barcode_And_A_Pending_Queue()
        {
            var fixture = ReadyTechnicianBarcode();
            try
            {
                fixture.Manager.GetBarcode(Technician(), "Technician", " ");
                Assert.Fail("Expected blank barcode rejection.");
            }
            catch (ArgumentException)
            {
            }

            fixture.Patients.Items[0].ReportStatus = ReportStatusType.TechnicianApproved;
            try
            {
                fixture.Manager.GetBarcode(Technician(), "Technician", "BRD1");
                Assert.Fail("Expected processed barcode rejection.");
            }
            catch (InvalidOperationException ex)
            {
                StringAssert.Contains(ex.Message, "no longer pending");
            }
        }

        [TestMethod]
        public void AUTH_Missing_Stage_Authority_Is_Rejected()
        {
            var fixture = ReadyTechnicianBarcode();
            var viewer = new ResultReviewActor { HasModuleAccess = true };
            try
            {
                fixture.Manager.GetPending(viewer, "Technician", null);
                Assert.Fail("Expected technician authority check.");
            }
            catch (UnauthorizedAccessException)
            {
            }

            var approveOnly = Technician();
            approveOnly.CanTechnicianApprove = false;
            try
            {
                fixture.Manager.Approve(approveOnly, new ResultReviewApproveRequest
                {
                    Stage = "Technician",
                    SampleNo = "BRD1",
                    Fingerprint = "ABC"
                });
                Assert.Fail("Expected technician approval authority check.");
            }
            catch (UnauthorizedAccessException)
            {
            }

            var doctorViewer = new ResultReviewActor { HasModuleAccess = true, CanDoctorApprove = false };
            try
            {
                fixture.Manager.GetPending(doctorViewer, "Doctor", null);
                Assert.Fail("Expected doctor authority check.");
            }
            catch (UnauthorizedAccessException)
            {
            }

            var doctorApproveOnly = Doctor();
            doctorApproveOnly.CanDoctorApprove = false;
            try
            {
                fixture.Manager.Approve(doctorApproveOnly, new ResultReviewApproveRequest
                {
                    Stage = "Doctor",
                    SampleNo = "BRD2",
                    Fingerprint = "ABC"
                });
                Assert.Fail("Expected doctor approval authority check.");
            }
            catch (UnauthorizedAccessException)
            {
            }

            var doctorRejectOnly = Doctor();
            doctorRejectOnly.CanDoctorReject = false;
            var doctorFixture = ReadyDoctorBarcode();
            try
            {
                doctorFixture.Manager.Reject(doctorRejectOnly, new ResultReviewRejectRequest
                {
                    Stage = "Doctor",
                    SampleNo = "BRD2",
                    TestRequestId = 21,
                    Fingerprint = "ABC"
                });
                Assert.Fail("Expected doctor rejection authority check.");
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static ResultReviewApproveRequest ApproveRequest(ResultReviewDetailDto detail)
        {
            return new ResultReviewApproveRequest
            {
                Stage = detail.Stage,
                SampleNo = detail.SampleNo,
                Fingerprint = detail.Fingerprint,
                TestFingerprints = detail.Tests.Select(t => new ResultReviewTestFingerprint
                {
                    TestRequestId = t.TestRequestId,
                    Fingerprint = t.Fingerprint
                }).ToList()
            };
        }

        private static ResultReviewSaveRequest SaveRequest(ResultReviewDetailDto detail, string value)
        {
            return new ResultReviewSaveRequest
            {
                Stage = "Technician",
                SampleNo = detail.SampleNo,
                Fingerprint = detail.Fingerprint,
                Tests = new List<TestResultEditSaveRequest>
                {
                    new TestResultEditSaveRequest
                    {
                        TestRequestId = detail.Tests[0].TestRequestId,
                        TestResultId = detail.Tests[0].TestResultId,
                        ExpectedFingerprint = detail.Tests[0].Fingerprint,
                        Parameters = new List<TestResultEditParameterSaveDto>
                        {
                            new TestResultEditParameterSaveDto { DetailId = 1, ResultValue = value }
                        }
                    }
                }
            };
        }

        private static Fixture ReadyTechnicianBarcode()
        {
            var fixture = Fixture.Create();
            var request = Request(11, "BRD1", ReportStatusType.ReportGenerated);
            fixture.Patients.Items = new[] { request };
            fixture.Requests.BySample["BRD1"] = new[] { request };
            fixture.Requests.ById[11] = request;
            fixture.Editor.Samples["BRD1"] = Sample("BRD1", 11, 31, 2, true);
            return fixture;
        }

        private static Fixture ReadyDoctorBarcode()
        {
            var fixture = Fixture.Create();
            var request = Request(21, "BRD2", ReportStatusType.TechnicianApproved);
            fixture.Patients.Items = new[] { request };
            fixture.Requests.BySample["BRD2"] = new[] { request };
            fixture.Requests.ById[21] = request;
            fixture.Editor.Samples["BRD2"] = Sample("BRD2", 21, 41, 3, true);
            return fixture;
        }

        private static ResultReviewActor Technician()
        {
            return new ResultReviewActor
            {
                HasModuleAccess = true,
                CanTechnicianApprove = true,
                CanTechnicianReject = true
            };
        }

        private static ResultReviewActor TechnicianEdit()
        {
            var actor = Technician();
            actor.CanEditResults = true;
            return actor;
        }

        private static ResultReviewActor Doctor()
        {
            return new ResultReviewActor
            {
                HasModuleAccess = true,
                CanDoctorApprove = true,
                CanDoctorReject = true
            };
        }

        private static TestRequestDetail Request(long id, string sampleNo, ReportStatusType status)
        {
            return new TestRequestDetail
            {
                Id = id,
                SampleNo = sampleNo,
                HISRequestNo = "INV1",
                ReportStatus = status,
                SampleCollectionDate = new DateTime(2026, 12, 1),
                SampleReceivedDate = new DateTime(2026, 12, 1),
                Patient = new PatientDetail { Name = "Synthetic Patient", HisPatientId = "P1", Age = 40, Gender = "M" }
            };
        }

        private static TestResultEditSampleDto Sample(string sampleNo, long requestId, long resultId, int status, bool canEdit)
        {
            return new TestResultEditSampleDto
            {
                SampleNo = sampleNo,
                InvoiceNo = "INV1",
                PatientName = "Synthetic Patient",
                PatientId = "P1",
                Age = "40",
                Gender = "M",
                Tests = new List<TestResultEditTestDto>
                {
                    new TestResultEditTestDto
                    {
                        TestRequestId = requestId,
                        TestResultId = resultId,
                        ReportStatus = status,
                        CanEdit = canEdit,
                        Parameters = new List<TestResultEditParameterDto>
                        {
                            new TestResultEditParameterDto { DetailId = 1, ParameterCode = "HB", ResultValue = "13.2", IsEditable = canEdit, IsCalculated = false },
                            new TestResultEditParameterDto { DetailId = 2, ParameterCode = "HCT", ResultValue = "40", IsEditable = false, IsCalculated = true }
                        }
                    }
                }
            };
        }

        private sealed class Fixture
        {
            public FakePatients Patients { get; private set; }
            public FakeEditor Editor { get; private set; }
            public FakeRequests Requests { get; private set; }
            public ResultReviewManager Manager { get; private set; }

            public static Fixture Create()
            {
                var fixture = new Fixture
                {
                    Patients = new FakePatients(),
                    Editor = new FakeEditor(),
                    Requests = new FakeRequests()
                };
                fixture.Manager = new ResultReviewManager(
                    fixture.Patients,
                    fixture.Editor,
                    fixture.Requests,
                    null,
                    new FakeLogger());
                return fixture;
            }
        }

        private sealed class FakePatients : IPatientDetailsManager
        {
            public TestRequestDetail[] Items = new TestRequestDetail[0];
            public ReportStatusType LastStatus;
            public Exception ThrowOnGet;

            public ItemList<TestRequestDetail> Get(ListOptions options)
            {
                if (ThrowOnGet != null)
                {
                    throw ThrowOnGet;
                }

                LastStatus = options.Status;
                var items = Items.Where(i => i.ReportStatus == options.Status).ToList();
                return new ItemList<TestRequestDetail> { Items = items, TotalRecord = items.Count };
            }

            public long Add(PatientDetail patientDetail) { throw new NotImplementedException(); }
            public void Update(PatientDetail patientDetail) { throw new NotImplementedException(); }
            public IEnumerable<PatientDetail> Get() { throw new NotImplementedException(); }
            public PatientDetail Get(long Id) { throw new NotImplementedException(); }
            public PatientDetail Get(string Code) { throw new NotImplementedException(); }
            public void Delete(PatientDetail patientDetail) { throw new NotImplementedException(); }
            public ItemList<PatientDetail> GetForBilling(ListOptions options) { throw new NotImplementedException(); }
            public long CreateNewOrder(NewOrder newOrder) { throw new NotImplementedException(); }
        }

        private sealed class FakeEditor : ITestResultEditManager
        {
            public Dictionary<string, TestResultEditSampleDto> Samples = new Dictionary<string, TestResultEditSampleDto>(StringComparer.OrdinalIgnoreCase);
            public int SaveCalls;
            public int PreviewCalls;
            public TestResultEditSaveRequest LastSave;

            public TestResultEditSampleDto GetByExactSampleNo(string sampleNo, bool isAdministrator)
            {
                return Samples[sampleNo];
            }

            public string ComputeTestFingerprint(long testRequestId)
            {
                var test = Samples.Values.SelectMany(s => s.Tests).First(t => t.TestRequestId == testRequestId);
                return test.Fingerprint ?? ResultReviewRules.BuildFingerprint(new[] { test });
            }

            public TestResultEditSaveResult Save(TestResultEditSaveRequest request, bool isAdministrator)
            {
                if (!string.IsNullOrWhiteSpace(request.ExpectedFingerprint))
                {
                    var actual = ComputeTestFingerprint(request.TestRequestId);
                    ResultReviewRules.EnsureFingerprint(request.ExpectedFingerprint, actual);
                }

                SaveCalls++;
                LastSave = request;
                var test = Samples.Values.SelectMany(s => s.Tests).FirstOrDefault(t => t.TestRequestId == request.TestRequestId);
                if (test != null && request.Parameters != null)
                {
                    foreach (var change in request.Parameters)
                    {
                        var parameter = test.Parameters.FirstOrDefault(p => p.DetailId == change.DetailId);
                        if (parameter != null && !parameter.IsCalculated)
                        {
                            parameter.ResultValue = change.ResultValue;
                        }
                    }

                    test.Fingerprint = ResultReviewRules.BuildFingerprint(new[] { test });
                }

                return new TestResultEditSaveResult { Success = true, Message = "Saved." };
            }

            public IList<TestResultEditSearchRow> Search(TestResultEditSearchOptions options) { throw new NotImplementedException(); }
            public TestResultEditSampleDto GetBySampleNo(string sampleNo, bool isAdministrator) { throw new NotImplementedException(); }
            public TestResultEditPreviewResult Preview(TestResultEditPreviewRequest request)
            {
                PreviewCalls++;
                return new TestResultEditPreviewResult { TestRequestId = request.TestRequestId };
            }
        }

        private sealed class FakeRequests : ITestRequestDetailsManager
        {
            public Dictionary<string, TestRequestDetail[]> BySample = new Dictionary<string, TestRequestDetail[]>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<long, TestRequestDetail> ById = new Dictionary<long, TestRequestDetail>();
            public List<ReviewCall> TechnicianReviews = new List<ReviewCall>();
            public List<ReviewCall> DoctorReviews = new List<ReviewCall>();
            public Dictionary<long, Exception> FailIds = new Dictionary<long, Exception>();

            public IEnumerable<TestRequestDetail> GetTestRequestsBySampleNo(string SampleNo)
            {
                TestRequestDetail[] rows;
                return BySample.TryGetValue(SampleNo, out rows) ? rows : new TestRequestDetail[0];
            }

            public TestRequestDetail GetTestRequestByRequestId(long RequestId)
            {
                TestRequestDetail row;
                return ById.TryGetValue(RequestId, out row) ? row : null;
            }

            public void TechnicianReview(long Id, ReportStatusType reportStatusType, string note, long recentTestRequestId)
            {
                TechnicianReview(Id, reportStatusType, note, recentTestRequestId, null);
            }

            public void TechnicianReview(long Id, ReportStatusType reportStatusType, string note, long recentTestRequestId, string expectedFingerprint)
            {
                Exception failure;
                if (FailIds.TryGetValue(Id, out failure))
                {
                    throw failure;
                }

                Guard(Id, expectedFingerprint);
                TechnicianReviews.Add(new ReviewCall { Id = Id, Status = reportStatusType, Fingerprint = expectedFingerprint });
                TestRequestDetail row;
                if (ById.TryGetValue(Id, out row))
                {
                    row.ReportStatus = reportStatusType;
                }
            }

            public void DoctorReview(long Id, ReportStatusType reportStatusType, string note, long recentTestRequestId)
            {
                DoctorReview(Id, reportStatusType, note, recentTestRequestId, null);
            }

            public void DoctorReview(long Id, ReportStatusType reportStatusType, string note, long recentTestRequestId, string expectedFingerprint)
            {
                Guard(Id, expectedFingerprint);
                DoctorReviews.Add(new ReviewCall { Id = Id, Status = reportStatusType, Fingerprint = expectedFingerprint });
                TestRequestDetail row;
                if (ById.TryGetValue(Id, out row))
                {
                    row.ReportStatus = reportStatusType;
                }
            }

            public Dictionary<long, string> CurrentFingerprints = new Dictionary<long, string>();

            private void Guard(long id, string expectedFingerprint)
            {
                if (string.IsNullOrWhiteSpace(expectedFingerprint))
                {
                    return;
                }

                string actual;
                if (CurrentFingerprints.TryGetValue(id, out actual)
                    && !string.Equals(expectedFingerprint, actual, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(ResultReviewConcurrency.StaleMessage);
                }

                TestRequestDetail row;
                if (ById.TryGetValue(id, out row)
                    && row.ReportStatus != ReportStatusType.ReportGenerated
                    && row.ReportStatus != ReportStatusType.TechnicianApproved
                    && row.ReportStatus != ReportStatusType.SentToEquipment)
                {
                    throw new InvalidOperationException(ResultReviewConcurrency.ProcessedMessage);
                }
            }

            public long Add(TestRequestDetail testRequestDetail) { throw new NotImplementedException(); }
            public void Update(TestRequestDetail testRequestDetail) { throw new NotImplementedException(); }
            public IEnumerable<TestRequestDetail> Get(long Id) { throw new NotImplementedException(); }
            public IEnumerable<LISDto> GetBySampleNo(string SampleNo) { throw new NotImplementedException(); }
            public IEnumerable<LISDto> GetDetailsBySampleNoWithAnlyser(string sampleNo, string analyserModel) { throw new NotImplementedException(); }
            public IEnumerable<TestRequestDetail> GetAllNewSamples(ReportStatusType status) { throw new NotImplementedException(); }
            public IEnumerable<BarCodeDto> GetBarCodeSamples(ReportStatusType status) { throw new NotImplementedException(); }
            public IEnumerable<TestRequestDetail> GetByHisRequestNo(string RequestNo, ReportStatusType status) { throw new NotImplementedException(); }
            public IEnumerable<BarCodeDto> GetBarCodeSamplesByRequestNo(string RequestNo, ReportStatusType status) { throw new NotImplementedException(); }
            public bool IsPanelTest(string SampleNo, string LisHostCode) { throw new NotImplementedException(); }
            public List<TestRequestDetail> GetRequestDetails(string SampleNo, int? EquipmentId) { throw new NotImplementedException(); }
            public void Delete(TestRequestDetail testRequestDetail) { throw new NotImplementedException(); }
            public bool Ping() { throw new NotImplementedException(); }
            public bool UpdateStatus(long Id, ReportStatusType status) { throw new NotImplementedException(); }
            public IEnumerable<NameValue> DailySampleSummary() { throw new NotImplementedException(); }
            public IEnumerable<NameValue> DailyTechnicianApprovalSummary() { throw new NotImplementedException(); }
            public IEnumerable<NameValue> DailyDoctorApprovalSummary() { throw new NotImplementedException(); }
            public ReviewTest GetTestResultByRequestId(long RequestId) { throw new NotImplementedException(); }
            public long[] GetTestResultByRequestId(string SampleNumber) { throw new NotImplementedException(); }
            public IEnumerable<TestResultDetails> GetTestResultDetailsByRequestId(long ResultId) { throw new NotImplementedException(); }
            public IEnumerable<TestParameter> GetTestParametersByRequestId(long RequestId) { throw new NotImplementedException(); }
            public IList<TestParameter> EnsureTestParameters(TestRequestDetail request) { throw new NotImplementedException(); }
            public string GenerateNextRequestNo() { throw new NotImplementedException(); }
        }

        private sealed class ReviewCall
        {
            public long Id { get; set; }
            public ReportStatusType Status { get; set; }
            public string Fingerprint { get; set; }
        }

        private sealed class FakeLogger : ILogger
        {
            public void LogTrace(string message) { }
            public void LogException(Exception exception) { }
            public void LogException(string message, Exception exception) { }
            public void LogException(string format, Exception exception, params object[] args) { }
            public void LogFatal(string message) { }
            public void LogFatal(string format, params object[] args) { }
            public void LogError(string message) { }
            public void LogError(string format, params object[] args) { }
            public void LogWarning(string message) { }
            public void LogWarning(string format, params object[] args) { }
            public void LogInfo(string message) { }
            public void LogInfo(string format, params object[] args) { }
            public void LogDebug(string message) { }
            public void LogDebug(string format, params object[] args) { }
        }
    }
}
