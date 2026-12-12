using LIS.DtoModel.Models;
using LIS.DtoModel.Models.Notification;
using LIS.DtoModel.Models.Reports;
using System.Data.Entity;
using System.Data.Entity.ModelConfiguration.Conventions;

namespace LIS.DataAccess
{
    /// <summary>
    /// Application DB Context Class,Inherits DbContext
    /// </summary>
    [DbConfigurationType(typeof(EntityFrameworkConfiguration))]
    public class ApplicationDBContext : DbContext
    {
        /// <summary>
        /// Default Constructor
        /// </summary>
        public ApplicationDBContext() : base("name=DefaultConnection")
        {
            // Disabled: empty MigrationHistory.Model rows cause XmlException on Initialize (breaks all API lists).
            Database.SetInitializer<ApplicationDBContext>(null);
        }

        public static ApplicationDBContext Create()
        {
            return new ApplicationDBContext();
        }

        // HIS Data Used for mapping - no UI will be provided - Data will be inserted from backend
        public virtual DbSet<HisTestMaster> HisTestMaster { get; set; }
        public virtual DbSet<HISParameterMaster> HISParameterMaster { get; set; }
        public virtual DbSet<HISParameterRangMaster> HISParameterRangMaster { get; set; }
        public virtual DbSet<HISSpecimenMaster> HISSpecimenMaster { get; set; } // TODO May be not in use

        //Equipment Master and mapping with HIS
        public virtual DbSet<EquipmentMaster> EquipmentMaster { get; set; }
        public virtual DbSet<TestMappingMaster> TestMappingMaster { get; set; }
        public virtual DbSet<TestParameterMappingMaster> TestParameterMappingMaster { get; set; }
        public virtual DbSet<CalculatedFormula> CalculatedFormula { get; set; }
        public virtual DbSet<CalculatedFormulaVersion> CalculatedFormulaVersion { get; set; }
        public virtual DbSet<CalculatedFormulaInput> CalculatedFormulaInput { get; set; }
        public virtual DbSet<EquipmentHeartBeat> EquipmentHeartBeat { get; set; }
        public virtual DbSet<Departments> Department { get; set; }

        //Incoming Data
        public virtual DbSet<PatientDetail> PatientDetails { get; set; }
        public virtual DbSet<PatientVisit> PatientVisit { get; set; }
        public virtual DbSet<TestRequestDetail> TestRequestDetails { get; set; }
        public virtual DbSet<TestParameter> TestParameters { get; set; }

        //Outgoing Data
        public virtual DbSet<TestResult> TestResults { get; set; }
        public virtual DbSet<TestResultDetails> TestResultDetails { get; set; }

        //Control Data
        public virtual DbSet<ControlResult> ControlResults { get; set; }
        public virtual DbSet<ControlResultDetails> ControlResultDetails { get; set; }

        //SaleInvoice
        public virtual DbSet<SaleInvoice> SaleInvoices { get; set; }
        public virtual DbSet<SaleInvoiceDetail> SaleInvoiceDetails { get; set; }
        public virtual DbSet<TestRateMaster> TestRateMaster { get; set; }

        // Billing / lookup masters
        public virtual DbSet<ReferralDoctorMaster> ReferralDoctorMaster { get; set; }
        public virtual DbSet<SampleCollectorMaster> SampleCollectorMaster { get; set; }
        public virtual DbSet<ReferralDoctorCommissionRate> ReferralDoctorCommissionRate { get; set; }
        public virtual DbSet<SampleCollectorCommissionRate> SampleCollectorCommissionRate { get; set; }
        public virtual DbSet<CommissionPayout> CommissionPayout { get; set; }
        public virtual DbSet<CommissionPayoutDetail> CommissionPayoutDetail { get; set; }
        public virtual DbSet<CorporateMaster> CorporateMaster { get; set; }
        public virtual DbSet<TestGroupMaster> TestGroupMaster { get; set; }
        public virtual DbSet<TestCategoryMaster> TestCategoryMaster { get; set; }
        public virtual DbSet<TestProfileMaster> TestProfileMaster { get; set; }
        public virtual DbSet<TestProfileDetail> TestProfileDetail { get; set; }
        public virtual DbSet<UnitMaster> UnitMaster { get; set; }
        public virtual DbSet<MethodMaster> MethodMaster { get; set; }
        public virtual DbSet<SampleTypeMaster> SampleTypeMaster { get; set; }
        public virtual DbSet<ContainerMaster> ContainerMaster { get; set; }
        public virtual DbSet<SampleRejectionReasonMaster> SampleRejectionReasonMaster { get; set; }
        public virtual DbSet<RadiologyRequestDetail> RadiologyRequestDetail { get; set; }
        public virtual DbSet<RadiologyResultDetail> RadiologyResultDetail { get; set; }

        public virtual DbSet<NotificationConfiguration> NotificationConfiguration { get; set; }
        public virtual DbSet<NotificationTemplate> NotificationTemplate { get; set; }
        public virtual DbSet<NotificationAudit> NotificationAudit { get; set; }
        public virtual DbSet<SecureLinkToken> SecureLinkToken { get; set; }
        public virtual DbSet<ReportLayoutConfiguration> ReportLayoutConfiguration { get; set; }
        public virtual DbSet<ReportTemplate> ReportTemplate { get; set; }
        public virtual DbSet<ReportTemplateVersion> ReportTemplateVersion { get; set; }
        public virtual DbSet<ReportTemplateAssignment> ReportTemplateAssignment { get; set; }
        public virtual DbSet<ReportTemplateModeSetting> ReportTemplateModeSetting { get; set; }

        protected override void OnModelCreating(DbModelBuilder modelBuilder)
        {
            if (modelBuilder != null)
            {
                modelBuilder.Entity<TestRequestDetail>()
                .HasIndex(entity => new { entity.SampleNo, entity.HISTestCode, entity.ReportStatus }).IsUnique();

                modelBuilder.Conventions.Remove<OneToManyCascadeDeleteConvention>();
                base.OnModelCreating(modelBuilder);
            }
        }
    }
}
