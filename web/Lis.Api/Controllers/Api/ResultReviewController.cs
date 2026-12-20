using Lis.Api.Providers;
using LIS.DtoModel.Interfaces;
using LIS.DtoModel.Models.ResultReview;
using LIS.DtoModel.Models.TestResultEdit;
using LIS.Logger;
using System;
using System.Net;
using System.Web.Http;

namespace Lis.Api.Controllers.Api
{
    [RoutePrefix("api/ResultReview")]
    public class ResultReviewController : ApiController
    {
        private readonly IResultReviewManager manager;
        private readonly ILogger logger;

        public ResultReviewController(IResultReviewManager manager, ILogger logger)
        {
            this.manager = manager;
            this.logger = logger;
        }

        [HttpGet]
        [Route("context")]
        [QAuthorize(ModuleName = ResultReviewAccess.ModuleName, MenuKey = ResultReviewAccess.MenuKey, ModulePermissionTypes = ModulePermissionType.CanView)]
        public IHttpActionResult Context()
        {
            return Execute(() => manager.GetContext(ResultReviewAccess.FromCurrentUser()));
        }

        [HttpGet]
        [Route("pending")]
        [QAuthorize(ModuleName = ResultReviewAccess.ModuleName, MenuKey = ResultReviewAccess.MenuKey, ModulePermissionTypes = ModulePermissionType.CanView)]
        public IHttpActionResult Pending(string stage, string search = null)
        {
            return Execute(() => manager.GetPending(ResultReviewAccess.FromCurrentUser(), stage, search));
        }

        [HttpGet]
        [Route("barcode")]
        [QAuthorize(ModuleName = ResultReviewAccess.ModuleName, MenuKey = ResultReviewAccess.MenuKey, ModulePermissionTypes = ModulePermissionType.CanView)]
        public IHttpActionResult Barcode(string stage, string sampleNo)
        {
            return Execute(() => manager.GetBarcode(ResultReviewAccess.FromCurrentUser(), stage, sampleNo));
        }

        [HttpPut]
        [Route("results")]
        [QAuthorize(ModuleName = ResultReviewAccess.ModuleName, MenuKey = ResultReviewAccess.MenuKey, ModulePermissionTypes = ModulePermissionType.CanView)]
        public IHttpActionResult Save(ResultReviewSaveRequest request)
        {
            return Execute(() => manager.Save(ResultReviewAccess.FromCurrentUser(), request));
        }

        [HttpPost]
        [Route("preview")]
        [QAuthorize(ModuleName = ResultReviewAccess.ModuleName, MenuKey = ResultReviewAccess.MenuKey, ModulePermissionTypes = ModulePermissionType.CanView)]
        public IHttpActionResult Preview(string stage, string sampleNo, TestResultEditPreviewRequest request)
        {
            return Execute(() => manager.Preview(ResultReviewAccess.FromCurrentUser(), stage, sampleNo, request));
        }

        [HttpPost]
        [Route("approve")]
        [QAuthorize(ModuleName = ResultReviewAccess.ModuleName, MenuKey = ResultReviewAccess.MenuKey, ModulePermissionTypes = ModulePermissionType.CanView)]
        public IHttpActionResult Approve(ResultReviewApproveRequest request)
        {
            return Execute(() => manager.Approve(ResultReviewAccess.FromCurrentUser(), request));
        }

        [HttpPost]
        [Route("reject")]
        [QAuthorize(ModuleName = ResultReviewAccess.ModuleName, MenuKey = ResultReviewAccess.MenuKey, ModulePermissionTypes = ModulePermissionType.CanView)]
        public IHttpActionResult Reject(ResultReviewRejectRequest request)
        {
            return Execute(() => manager.Reject(ResultReviewAccess.FromCurrentUser(), request));
        }

        [HttpPost]
        [Route("approve-bulk")]
        [QAuthorize(ModuleName = ResultReviewAccess.ModuleName, MenuKey = ResultReviewAccess.MenuKey, ModulePermissionTypes = ModulePermissionType.CanView)]
        public IHttpActionResult ApproveBulk(ResultReviewBulkApproveRequest request)
        {
            return Execute(() => manager.ApproveBulk(ResultReviewAccess.FromCurrentUser(), request));
        }

        private IHttpActionResult Execute(Func<object> action)
        {
            try
            {
                return Ok(action());
            }
            catch (UnauthorizedAccessException ex)
            {
                return Content(HttpStatusCode.Forbidden, ex.Message);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(ex.Message);
            }
            catch (Exception ex)
            {
                logger.LogException(ex);
                return BadRequest("The request could not be completed.");
            }
        }
    }
}
