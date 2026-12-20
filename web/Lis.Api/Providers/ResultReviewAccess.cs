using LIS.DtoModel.Models.ResultReview;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Web;

namespace Lis.Api.Providers
{
    public static class ResultReviewAccess
    {
        public const string ModuleName = "ResultReviewApproval";
        public const string MenuKey = "WORKING_BOARD_RESULT_REVIEW";

        public static ResultReviewActor FromCurrentUser()
        {
            var user = HttpContext.Current?.User;
            var actor = new ResultReviewActor
            {
                ActivityMember = user?.Identity?.Name
            };

            if (user?.Identity?.IsAuthenticated != true)
            {
                return actor;
            }

            if (user.IsInRole("Administrator"))
            {
                actor.IsAdministrator = true;
                actor.HasModuleAccess = true;
                actor.CanTechnicianApprove = true;
                actor.CanTechnicianReject = true;
                actor.CanDoctorApprove = true;
                actor.CanDoctorReject = true;
                actor.CanEditResults = true;
                return actor;
            }

            var identity = user.Identity as ClaimsIdentity;
            var permissions = ReadModulePermissions(identity);
            actor.HasModuleAccess = HasBits(permissions, ModuleName, ModulePermissionType.CanView);
            actor.CanTechnicianApprove = HasBits(permissions, "Reports", ModulePermissionType.CanAuthorize);
            actor.CanTechnicianReject = HasBits(permissions, "Reports", ModulePermissionType.CanReject);
            actor.CanDoctorApprove = HasBits(permissions, "DoctorsApprovals", ModulePermissionType.CanAuthorize);
            actor.CanDoctorReject = HasBits(permissions, "DoctorsApprovals", ModulePermissionType.CanReject);
            actor.CanEditResults = HasBits(permissions, "Reports", ModulePermissionType.CanEdit)
                || HasBits(permissions, "Reports", ModulePermissionType.CanAdd)
                || HasBits(permissions, "Reports", ModulePermissionType.CanAuthorize)
                || HasBits(permissions, "Samples", ModulePermissionType.CanEdit)
                || HasBits(permissions, "Samples", ModulePermissionType.CanAdd)
                || HasBits(permissions, "Samples", ModulePermissionType.CanAuthorize);
            return actor;
        }

        public static ResultReviewActor FromPermissions(
            bool isAdministrator,
            IList<ModulePermission> permissions)
        {
            if (isAdministrator)
            {
                return new ResultReviewActor
                {
                    IsAdministrator = true,
                    HasModuleAccess = true,
                    CanTechnicianApprove = true,
                    CanTechnicianReject = true,
                    CanDoctorApprove = true,
                    CanDoctorReject = true,
                    CanEditResults = true
                };
            }

            return new ResultReviewActor
            {
                HasModuleAccess = HasBits(permissions, ModuleName, ModulePermissionType.CanView),
                CanTechnicianApprove = HasBits(permissions, "Reports", ModulePermissionType.CanAuthorize),
                CanTechnicianReject = HasBits(permissions, "Reports", ModulePermissionType.CanReject),
                CanDoctorApprove = HasBits(permissions, "DoctorsApprovals", ModulePermissionType.CanAuthorize),
                CanDoctorReject = HasBits(permissions, "DoctorsApprovals", ModulePermissionType.CanReject),
                CanEditResults = HasBits(permissions, "Reports", ModulePermissionType.CanEdit)
                    || HasBits(permissions, "Samples", ModulePermissionType.CanEdit)
            };
        }

        private static List<ModulePermission> ReadModulePermissions(ClaimsIdentity identity)
        {
            var claim = identity?.Claims.FirstOrDefault(p => p.Type.Equals("modulePermisions", StringComparison.OrdinalIgnoreCase));
            if (claim == null || string.IsNullOrWhiteSpace(claim.Value))
            {
                return new List<ModulePermission>();
            }

            return JsonConvert.DeserializeObject<List<ModulePermission>>(claim.Value) ?? new List<ModulePermission>();
        }

        private static bool HasBits(IEnumerable<ModulePermission> permissions, string moduleName, ModulePermissionType bit)
        {
            if (permissions == null)
            {
                return false;
            }

            var access = permissions
                .Where(p => p != null && p.Name != null && p.Name.Equals(moduleName, StringComparison.OrdinalIgnoreCase))
                .Aggregate(0, (current, item) => current | item.Access);
            return (access & (int)bit) != 0;
        }
    }
}
