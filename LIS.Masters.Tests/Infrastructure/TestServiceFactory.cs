using LIS.BusinessLogic;
using LIS.BusinessLogic.Notifications;
using LIS.Businesslogic;
using LIS.DataAccess;
using LIS.DataAccess.Repo;
using LIS.DtoModel;
using LIS.DtoModel.Interfaces;
using LIS.DtoModel.Models;
using LIS.Logger;
using System;

namespace LIS.Masters.Tests.Infrastructure
{
    /// <summary>
    /// Wires managers against an authorized isolated test database. Operational ZoryaLMS is refused.
    /// </summary>
    public sealed class TestServiceFactory : IDisposable
    {
        public ApplicationDBContext Db { get; }
        public GenericUnitOfWork Uow { get; }
        public ILogger Logger { get; }
        public IModuleIdentity Identity { get; }

        public ReferralDoctorManager ReferralDoctor { get; }
        public SampleCollectorManager SampleCollector { get; }
        public ReferralDoctorCommissionRateManager DoctorCommissionRate { get; }
        public SampleCollectorCommissionRateManager CollectorCommissionRate { get; }
        public CorporateManager Corporate { get; }
        public TestGroupManager TestGroup { get; }
        public TestCategoryManager TestCategory { get; }
        public UnitManager Unit { get; }
        public MethodManager Method { get; }
        public SampleTypeManager SampleType { get; }
        public ContainerManager Container { get; }
        public TestProfileMasterManager TestProfile { get; }
        public DepartmentManager Department { get; }
        public SpecimenManager Specimen { get; }
        public HISTestMasterManager HisTest { get; }
        public TestRateMasterManager TestRate { get; }
        public SaleInvoiceManager SaleInvoice { get; }
        public CommissionCalculationService Commission { get; }
        public CommissionReportService CommissionReport { get; }
        public CommissionPayoutManager CommissionPayout { get; }
        public PatientVisitManager PatientVisit { get; }
        public PatientMasterManager PatientMaster { get; }
        public PatientDetailManager PatientWorkflow { get; }
        public HisParameterMasterManager HisParameter { get; }
        public HisParameterRangeCrudManager HisParameterRange { get; }
        public TestMappingCrudManager TestMapping { get; }
        public EquipmentManager Equipment { get; }
        public ReportManager Report { get; }
        public TestRequestDetailsManager TestRequest { get; }
        public SampleCollectionManager SampleCollection { get; }
        public SampleReceivingManager SampleReceiving { get; }
        public RadiologyReportManager RadiologyReport { get; }
        public INotificationManager NotificationManager { get; }
        public INotificationService NotificationService { get; }
        public TestResultEditManager TestResultEdit { get; }
        public ResultReviewManager ResultReview { get; }

        private TestServiceFactory(ApplicationDBContext db)
        {
            Db = db;
            Uow = new GenericUnitOfWork(db);
            Logger = LIS.Logger.Logger.LogInstance;
            Identity = new TestModuleIdentity();

            ReferralDoctor = new ReferralDoctorManager(Logger, Identity, Uow);
            SampleCollector = new SampleCollectorManager(Logger, Identity, Uow);
            DoctorCommissionRate = new ReferralDoctorCommissionRateManager(Logger, Identity, Uow);
            CollectorCommissionRate = new SampleCollectorCommissionRateManager(Logger, Identity, Uow);
            Corporate = new CorporateManager(Logger, Identity, Uow);
            TestGroup = new TestGroupManager(Logger, Identity, Uow);
            TestCategory = new TestCategoryManager(Logger, Identity, Uow);
            Unit = new UnitManager(Logger, Identity, Uow);
            Method = new MethodManager(Logger, Identity, Uow);
            SampleType = new SampleTypeManager(Logger, Identity, Uow);
            Container = new ContainerManager(Logger, Identity, Uow);
            TestProfile = new TestProfileMasterManager(Logger, Identity, Uow);
            Department = new DepartmentManager(Logger, Identity, Uow);
            Specimen = new SpecimenManager(Logger, Identity, Uow);
            HisTest = new HISTestMasterManager(Logger, Identity, Uow);
            TestRate = new TestRateMasterManager(Logger, Identity, Uow);
            PatientVisit = new PatientVisitManager(Logger, Identity, Uow);
            SaleInvoice = new SaleInvoiceManager(Logger, Identity, Uow, TestRate, TestProfile, PatientVisit);
            Commission = new CommissionCalculationService(Logger, Identity, Uow);
            CommissionReport = new CommissionReportService(Logger, Identity, Uow);
            CommissionPayout = new CommissionPayoutManager(Logger, Identity, Uow);
            PatientMaster = new PatientMasterManager(Logger, Identity, Uow, PatientVisit);
            PatientWorkflow = new PatientDetailManager(Logger, Identity, Uow, db);
            HisParameter = new HisParameterMasterManager(Logger, Identity, Uow);
            HisParameterRange = new HisParameterRangeCrudManager(Logger, Identity, Uow);
            TestMapping = new TestMappingCrudManager(Logger, Identity, Uow);
            Equipment = new EquipmentManager(Logger, Identity, Uow);
            Report = new ReportManager(Logger, Identity, Uow);
            var notificationConfigurationManager = new NotificationConfigurationManager(Logger, Identity, Uow);
            var notificationEventManager = new NotificationEventManager();
            var notificationTemplateManager = new NotificationTemplateManager(Logger, Identity, Uow);
            var httpTransport = new NotificationHttpTransport(Logger);
            var notificationProviderFactory = new NotificationProviderFactory(Logger, httpTransport);
            NotificationManager = new NotificationManager(
                Logger,
                Identity,
                Uow,
                notificationConfigurationManager,
                notificationEventManager,
                notificationTemplateManager,
                notificationProviderFactory);
            NotificationService = new NotificationService(NotificationManager);
            TestResultEdit = new TestResultEditManager(Logger, Identity, Uow);
            TestRequest = new TestRequestDetailsManager(Logger, Identity, Uow, new TestFileHandler(), NotificationManager, TestResultEdit);
            ResultReview = new ResultReviewManager(PatientWorkflow, TestResultEdit, TestRequest, Uow, Logger);
            SampleCollection = new SampleCollectionManager(Logger, Identity, Uow, TestRequest);
            SampleReceiving = new SampleReceivingManager(Logger, Identity, Uow, TestRequest);
            RadiologyReport = new RadiologyReportManager(Logger, Identity, Uow);
        }

        public static bool TryCreate(out TestServiceFactory factory, out string error)
        {
            factory = null;
            error = null;
            var decision = TestDatabaseGuard.EvaluateRuntime();
            if (!decision.IsAllowed)
            {
                error = decision.Reason;
                return false;
            }

            try
            {
                var db = new ApplicationDBContext();
                db.Database.Connection.Open();
                string actualCatalog;
                string actualServer;
                using (var command = db.Database.Connection.CreateCommand())
                {
                    command.CommandText = "SELECT @@SERVERNAME, DB_NAME()";
                    using (var reader = command.ExecuteReader())
                    {
                        if (!reader.Read())
                        {
                            db.Database.Connection.Close();
                            error = "Unable to verify the connected SQL Server and catalog.";
                            db.Dispose();
                            return false;
                        }

                        actualServer = reader.IsDBNull(0) ? string.Empty : reader.GetString(0);
                        actualCatalog = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                    }
                }

                db.Database.Connection.Close();
                var connected = TestDatabaseGuard.VerifyConnectedTarget(actualServer, actualCatalog, decision);
                if (!connected.IsAllowed)
                {
                    error = connected.Reason;
                    db.Dispose();
                    return false;
                }

                factory = new TestServiceFactory(db);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public void Dispose()
        {
            Uow?.Dispose();
            Db?.Dispose();
        }
    }
}
