using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Lis.Api.Controllers.Api;
using Lis.Api.Providers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LIS.Masters.Tests.Security
{
    [TestClass]
    public class ResultReviewAccessTests
    {
        [TestMethod]
        public void AUTH002_User_Without_Module_Permission_Has_No_Access()
        {
            var actor = ResultReviewAccess.FromPermissions(false, new List<ModulePermission>
            {
                new ModulePermission { Name = "Reports", Access = 63 }
            });
            Assert.IsFalse(actor.HasModuleAccess);
        }

        [TestMethod]
        public void AUTH003_Technician_Authority_Is_Read_From_Reports()
        {
            var actor = ResultReviewAccess.FromPermissions(false, new List<ModulePermission>
            {
                new ModulePermission { Name = "ResultReviewApproval", Access = 32 },
                new ModulePermission { Name = "Reports", Access = 4 }
            });
            Assert.IsTrue(actor.HasModuleAccess);
            Assert.IsTrue(actor.CanTechnicianApprove);
            Assert.IsFalse(actor.CanDoctorApprove);
        }

        [TestMethod]
        public void AUTH004_Technician_Does_Not_Receive_Doctor_Authority()
        {
            var actor = ResultReviewAccess.FromPermissions(false, new List<ModulePermission>
            {
                new ModulePermission { Name = "ResultReviewApproval", Access = 32 },
                new ModulePermission { Name = "Reports", Access = 4 | 8 }
            });
            Assert.IsFalse(actor.CanDoctorApprove);
            Assert.IsFalse(actor.CanDoctorReject);
        }

        [TestMethod]
        public void AUTH011_Both_Authorities_Are_Independent()
        {
            var actor = ResultReviewAccess.FromPermissions(false, new List<ModulePermission>
            {
                new ModulePermission { Name = "ResultReviewApproval", Access = 32 },
                new ModulePermission { Name = "Reports", Access = 4 },
                new ModulePermission { Name = "DoctorsApprovals", Access = 4 }
            });
            Assert.IsTrue(actor.CanTechnicianApprove);
            Assert.IsTrue(actor.CanDoctorApprove);
        }

        [TestMethod]
        public void AUTH012_All_ResultReview_Actions_Require_QAuthorize()
        {
            var actions = typeof(ResultReviewController)
                .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttributes(typeof(QAuthorizeAttribute), true).Any())
                .ToList();

            Assert.IsTrue(actions.Count >= 8);
            foreach (var action in typeof(ResultReviewController).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (action.Name == "Context" || action.Name == "Pending" || action.Name == "Barcode"
                    || action.Name == "Save" || action.Name == "Preview" || action.Name == "Approve"
                    || action.Name == "Reject" || action.Name == "ApproveBulk")
                {
                    var auth = action.GetCustomAttributes(typeof(QAuthorizeAttribute), true)
                        .Cast<QAuthorizeAttribute>()
                        .FirstOrDefault();
                    Assert.IsNotNull(auth, action.Name);
                    Assert.AreEqual("ResultReviewApproval", auth.ModuleName);
                    Assert.AreEqual("WORKING_BOARD_RESULT_REVIEW", auth.MenuKey);
                }
            }
        }

        [TestMethod]
        public void MenuCatalog_Registers_One_Result_Review_Entry()
        {
            var item = MenuCatalog.Find("WORKING_BOARD_RESULT_REVIEW");
            Assert.IsNotNull(item);
            Assert.AreEqual("ResultReviewApproval", item.ModuleName);
            Assert.AreEqual("Working Board", item.Section);
            Assert.AreEqual("/result-review-approval", item.Route);
            Assert.AreEqual(95, item.Order);
            Assert.AreEqual(1, MenuCatalog.All.Count(menu => menu.MenuKey == "WORKING_BOARD_RESULT_REVIEW"));
            Assert.IsNotNull(MenuCatalog.Find("WORKING_BOARD_TECHNICIAN_APPROVAL"));
            Assert.IsNotNull(MenuCatalog.Find("WORKING_BOARD_DOCTOR_APPROVAL"));
        }

        [TestMethod]
        public void REJ008_Controller_Has_No_Bulk_Reject_Action()
        {
            var names = typeof(ResultReviewController)
                .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Select(m => m.Name)
                .ToList();
            Assert.IsFalse(names.Any(n => n.IndexOf("RejectBulk", System.StringComparison.OrdinalIgnoreCase) >= 0));
            Assert.IsFalse(names.Any(n => n.IndexOf("BulkReject", System.StringComparison.OrdinalIgnoreCase) >= 0));
        }
    }
}
