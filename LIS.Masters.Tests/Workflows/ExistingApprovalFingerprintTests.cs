using LIS.BusinessLogic;
using LIS.DtoModel.Models;
using Lis.Api.Controllers.Api;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.IO;
using System.Reflection;

namespace LIS.Masters.Tests.Workflows
{
    [TestClass]
    public class ExistingApprovalFingerprintTests
    {
        [TestMethod]
        public void AuthorizeRequest_Keeps_Existing_Contract_And_Adds_Optional_Fingerprint()
        {
            var request = new AuthorizeRequest
            {
                Id = 11,
                Status = ReportStatusType.TechnicianApproved,
                Note = "ok",
                RunIndex = 11
            };

            Assert.AreEqual(11, request.Id);
            Assert.IsNull(request.ExpectedFingerprint);
            request.ExpectedFingerprint = "ABC";
            Assert.AreEqual("ABC", request.ExpectedFingerprint);
        }

        [TestMethod]
        public void SampleController_Passes_Optional_Fingerprint_To_Existing_Review_Methods()
        {
            var source = File.ReadAllText(@"d:\Project\LMS\avs-lis\web\Lis.Api\Controllers\Api\SampleController.cs");
            StringAssert.Contains(source, "request.ExpectedFingerprint");
            StringAssert.Contains(source, "TechnicianReview(request.Id, request.Status, request.Note, request.RunIndex, request.ExpectedFingerprint)");
            StringAssert.Contains(source, "DoctorReview(request.Id, request.Status, request.Note, request.RunIndex, request.ExpectedFingerprint)");
        }

        [TestMethod]
        public void Existing_Bulk_Approval_Passes_Optional_Fingerprint()
        {
            var source = File.ReadAllText(@"d:\Project\LMS\avs-lis\web\Lis.Api\Controllers\Api\PatientsController.cs");
            StringAssert.Contains(source, "sample.ExpectedFingerprint");
            StringAssert.Contains(source, "AttachFingerprints");
        }

        [TestMethod]
        public void Existing_Technician_And_Doctor_Screens_Submit_Fingerprint()
        {
            var technician = File.ReadAllText(@"d:\Project\LMS\avs-lis\web\Lis.Web\src\app\LIS\samples\technician-details\sample-details.component.ts");
            var doctor = File.ReadAllText(@"d:\Project\LMS\avs-lis\web\Lis.Web\src\app\LIS\samples\doctor-details\sample-details.component.ts");
            var bulk = File.ReadAllText(@"d:\Project\LMS\avs-lis\web\Lis.Web\src\app\_components\list-module\list-module.component.ts");
            StringAssert.Contains(technician, "expectedFingerprint");
            StringAssert.Contains(doctor, "expectedFingerprint");
            StringAssert.Contains(bulk, "expectedFingerprint");
            Assert.IsFalse(technician.Contains("rerunSample") && technician.Substring(technician.IndexOf("rerunSample")).Contains("expectedFingerprint"));
        }

        [TestMethod]
        public void Stale_Existing_Screen_Approval_Uses_Approved_Message()
        {
            try
            {
                ResultReviewRules.EnsureFingerprint("OLD", "NEW");
                Assert.Fail("Expected stale rejection.");
            }
            catch (System.InvalidOperationException ex)
            {
                Assert.AreEqual(ResultReviewConcurrency.StaleMessage, ex.Message);
            }
        }

        [TestMethod]
        public void Review_Overload_Remains_Backward_Compatible()
        {
            var fourArg = typeof(LIS.DtoModel.Interfaces.ITestRequestDetailsManager).GetMethod(
                "TechnicianReview",
                new[] { typeof(long), typeof(ReportStatusType), typeof(string), typeof(long) });
            var fiveArg = typeof(LIS.DtoModel.Interfaces.ITestRequestDetailsManager).GetMethod(
                "TechnicianReview",
                new[] { typeof(long), typeof(ReportStatusType), typeof(string), typeof(long), typeof(string) });
            Assert.IsNotNull(fourArg);
            Assert.IsNotNull(fiveArg);
        }

        [TestMethod]
        public void Rerun_Status_New_Does_Not_Require_Fingerprint()
        {
            var source = File.ReadAllText(@"d:\Project\LMS\avs-lis\LIS.Businesslogic\TestRequestDetailsManager.cs");
            StringAssert.Contains(source, "if (reportStatusType == ReportStatusType.New)");
            var technician = File.ReadAllText(@"d:\Project\LMS\avs-lis\web\Lis.Web\src\app\LIS\samples\technician-details\sample-details.component.ts");
            var rerun = technician.Substring(technician.IndexOf("rerunSample"));
            Assert.IsFalse(rerun.Contains("expectedFingerprint"));
        }
    }
}
