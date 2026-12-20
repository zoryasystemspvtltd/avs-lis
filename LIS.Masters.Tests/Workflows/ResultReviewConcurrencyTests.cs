using LIS.BusinessLogic;
using LIS.DtoModel.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;

namespace LIS.Masters.Tests.Workflows
{
    [TestClass]
    public class ResultReviewConcurrencyTests
    {
        [TestMethod]
        public void Messages_Match_The_Confirmed_User_Text()
        {
            Assert.AreEqual(
                "The test result has been modified by another user. Please refresh and review the latest result.",
                ResultReviewConcurrency.StaleMessage);
            Assert.AreEqual(
                "This test has already been processed or is no longer eligible for this action.",
                ResultReviewConcurrency.ProcessedMessage);
        }

        [TestMethod]
        public void Null_UnitOfWork_Does_Not_Take_A_Lock()
        {
            using (var scope = ResultReviewConcurrency.Begin(null, new long[] { 11 }))
            {
                scope.Commit();
            }
        }

        [TestMethod]
        public void Technician_Approval_Is_Eligible_Only_From_Pending_Statuses()
        {
            Assert.IsTrue(ResultReviewConcurrency.IsEligibleForAction("Technician", ReportStatusType.ReportGenerated, ReportStatusType.TechnicianApproved));
            Assert.IsTrue(ResultReviewConcurrency.IsEligibleForAction("Technician", ReportStatusType.SentToEquipment, ReportStatusType.TechnicianApproved));
            Assert.IsFalse(ResultReviewConcurrency.IsEligibleForAction("Technician", ReportStatusType.TechnicianApproved, ReportStatusType.TechnicianApproved));
            Assert.IsFalse(ResultReviewConcurrency.IsEligibleForAction("Technician", ReportStatusType.DoctorApproved, ReportStatusType.TechnicianApproved));
        }

        [TestMethod]
        public void Doctor_Approval_Requires_Technician_Approved()
        {
            Assert.IsTrue(ResultReviewConcurrency.IsEligibleForAction("Doctor", ReportStatusType.TechnicianApproved, ReportStatusType.DoctorApproved));
            Assert.IsFalse(ResultReviewConcurrency.IsEligibleForAction("Doctor", ReportStatusType.ReportGenerated, ReportStatusType.DoctorApproved));
            Assert.IsFalse(ResultReviewConcurrency.IsEligibleForAction("Doctor", ReportStatusType.DoctorApproved, ReportStatusType.DoctorRejected));
        }

        [TestMethod]
        public void Missing_Fingerprint_Is_Rejected()
        {
            try
            {
                ResultReviewRules.EnsureFingerprint(null, "ABC");
                Assert.Fail("Expected missing fingerprint rejection.");
            }
            catch (InvalidOperationException ex)
            {
                StringAssert.Contains(ex.Message, "required");
            }
        }

        [TestMethod]
        public void CON020_Invalid_Fingerprint_Uses_Stale_Message()
        {
            try
            {
                ResultReviewRules.EnsureFingerprint("AAAA", "BBBB");
                Assert.Fail("Expected invalid fingerprint rejection.");
            }
            catch (InvalidOperationException ex)
            {
                Assert.AreEqual(ResultReviewConcurrency.StaleMessage, ex.Message);
            }
        }

        [TestMethod]
        public void Rejection_Eligibility_Follows_The_Existing_Status_Rules()
        {
            Assert.IsTrue(ResultReviewConcurrency.IsEligibleForAction("Technician", ReportStatusType.ReportGenerated, ReportStatusType.TechnicianRejected));
            Assert.IsTrue(ResultReviewConcurrency.IsEligibleForAction("Technician", ReportStatusType.SentToEquipment, ReportStatusType.TechnicianRejected));
            Assert.IsTrue(ResultReviewConcurrency.IsEligibleForAction("Technician", ReportStatusType.TechnicianApproved, ReportStatusType.TechnicianRejected));
            Assert.IsFalse(ResultReviewConcurrency.IsEligibleForAction("Technician", ReportStatusType.DoctorApproved, ReportStatusType.TechnicianRejected));
            Assert.IsTrue(ResultReviewConcurrency.IsEligibleForAction("Doctor", ReportStatusType.TechnicianApproved, ReportStatusType.DoctorRejected));
            Assert.IsFalse(ResultReviewConcurrency.IsEligibleForAction("Doctor", ReportStatusType.ReportGenerated, ReportStatusType.DoctorRejected));
        }

        [TestMethod]
        public void Unknown_Requested_Status_Uses_The_Stage_Pending_Queue()
        {
            Assert.IsTrue(ResultReviewConcurrency.IsEligibleForAction("Doctor", ReportStatusType.TechnicianApproved, ReportStatusType.New));
            Assert.IsFalse(ResultReviewConcurrency.IsEligibleForAction("Doctor", ReportStatusType.ReportGenerated, ReportStatusType.New));
            Assert.IsTrue(ResultReviewConcurrency.IsEligibleForAction("Technician", ReportStatusType.ReportGenerated, ReportStatusType.New));
            Assert.IsTrue(ResultReviewConcurrency.IsEligibleForAction("Technician", ReportStatusType.SentToEquipment, ReportStatusType.New));
            Assert.IsFalse(ResultReviewConcurrency.IsEligibleForAction("Technician", ReportStatusType.TechnicianApproved, ReportStatusType.New));
        }

        [TestMethod]
        public void Concurrency_Messages_Are_Recognized_Exactly()
        {
            Assert.IsTrue(ResultReviewConcurrency.IsConcurrencyMessage(ResultReviewConcurrency.StaleMessage));
            Assert.IsTrue(ResultReviewConcurrency.IsConcurrencyMessage(ResultReviewConcurrency.ProcessedMessage));
            Assert.IsFalse(ResultReviewConcurrency.IsConcurrencyMessage("Approval recorded."));
            Assert.IsFalse(ResultReviewConcurrency.IsConcurrencyMessage(null));
        }

        [TestMethod]
        public void Empty_Lock_Request_Does_Not_Open_A_Transaction()
        {
            using (var scope = ResultReviewConcurrency.Begin(null, new long[0]))
            {
                scope.Commit();
                scope.Commit();
            }

            ResultReviewConcurrency.ReloadTracked(null);
            var scopeAgain = ResultReviewConcurrency.Begin(null, null);
            scopeAgain.Dispose();
            scopeAgain.Dispose();
        }
    }
}
