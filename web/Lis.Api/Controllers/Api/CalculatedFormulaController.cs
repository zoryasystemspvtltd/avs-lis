using Lis.Api.Providers;
using LIS.BusinessLogic;
using LIS.Logger;
using System;
using System.Net;
using System.Web.Http;

namespace Lis.Api.Controllers.Api
{
    [RoutePrefix("api/CalculatedFormula")]
    public class CalculatedFormulaController : ApiController
    {
        private readonly CalculatedFormulaManager manager;
        private readonly ILogger logger;

        public CalculatedFormulaController(CalculatedFormulaManager manager, ILogger logger)
        {
            this.manager = manager;
            this.logger = logger;
        }

        [HttpGet]
        [Route("")]
        [QAuthorize(ModuleName = "CalculatedParameterFormulas", MenuKey = "MASTER_CALCULATED_FORMULA", ModulePermissionTypes = ModulePermissionType.CanView)]
        public IHttpActionResult List(string search = null)
        {
            return Execute(() => Ok(manager.List(search)));
        }

        [HttpGet]
        [Route("{id:int}")]
        [QAuthorize(ModuleName = "CalculatedParameterFormulas", MenuKey = "MASTER_CALCULATED_FORMULA", ModulePermissionTypes = ModulePermissionType.CanView)]
        public IHttpActionResult Get(int id)
        {
            return Execute(() => Ok(manager.Get(id)));
        }

        [HttpGet]
        [Route("parameters")]
        [QAuthorize(ModuleName = "CalculatedParameterFormulas", MenuKey = "MASTER_CALCULATED_FORMULA", ModulePermissionTypes = ModulePermissionType.CanView)]
        public IHttpActionResult Parameters()
        {
            return Execute(() => Ok(manager.Parameters()));
        }

        [HttpGet]
        [Route("options")]
        [QAuthorize(ModuleName = "Masters", AlternateModuleName = "CalculatedParameterFormulas", MenuKey = "MASTER_TEST_PARAM_MAPPING", ModulePermissionTypes = ModulePermissionType.CanView)]
        public IHttpActionResult Options(int outputParameterId, int? includeVersionId = null)
        {
            return Execute(() => Ok(manager.Options(outputParameterId, includeVersionId)));
        }

        [HttpPost]
        [Route("")]
        [QAuthorize(ModuleName = "CalculatedParameterFormulas", MenuKey = "MASTER_CALCULATED_FORMULA", ModulePermissionTypes = ModulePermissionType.CanAdd)]
        public IHttpActionResult Create(FormulaSaveRequest request)
        {
            return Execute(() => Ok(manager.Create(request)));
        }

        [HttpPost]
        [Route("{id:int}/revise")]
        [QAuthorize(ModuleName = "CalculatedParameterFormulas", MenuKey = "MASTER_CALCULATED_FORMULA", ModulePermissionTypes = ModulePermissionType.CanEdit)]
        public IHttpActionResult Revise(int id, FormulaSaveRequest request)
        {
            return Execute(() => Ok(manager.Revise(id, request)));
        }

        [HttpPost]
        [Route("{id:int}/retire")]
        [QAuthorize(ModuleName = "CalculatedParameterFormulas", MenuKey = "MASTER_CALCULATED_FORMULA", ModulePermissionTypes = ModulePermissionType.CanEdit)]
        public IHttpActionResult Retire(int id)
        {
            return Execute(() => Ok(manager.RetireFormula(id)));
        }

        [HttpPost]
        [Route("versions/{versionId:int}/retire")]
        [QAuthorize(ModuleName = "CalculatedParameterFormulas", MenuKey = "MASTER_CALCULATED_FORMULA", ModulePermissionTypes = ModulePermissionType.CanEdit)]
        public IHttpActionResult RetireVersion(int versionId)
        {
            return Execute(() => Ok(manager.RetireVersion(versionId)));
        }

        [HttpPost]
        [Route("preview")]
        [QAuthorize(ModuleName = "CalculatedParameterFormulas", MenuKey = "MASTER_CALCULATED_FORMULA", ModulePermissionTypes = ModulePermissionType.CanView | ModulePermissionType.CanAdd | ModulePermissionType.CanEdit)]
        public IHttpActionResult Preview(FormulaSaveRequest request)
        {
            return Execute(() => Ok(manager.Preview(request)));
        }

        private IHttpActionResult Execute(Func<IHttpActionResult> action)
        {
            try
            {
                return action();
            }
            catch (InvalidOperationException ex)
            {
                return Content(HttpStatusCode.Conflict, new { message = ex.Message });
            }
            catch (Exception ex)
            {
                logger.LogException(ex);
                return BadRequest(ex.Message);
            }
        }
    }
}
