using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace LIS.DtoModel.Models
{
    [Table("TestRequestDetails")]
    public class TestRequestDetail
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public long Id { get; set; }
        [MaxLength(30)]
        public string SampleNo { get; set; }
        [MaxLength(20)]
        public string HISTestCode { get; set; }
        [MaxLength(100)]
        public string HISTestName { get; set; }
        public DateTime SampleCollectionDate { get; set; }
        public DateTime SampleReceivedDate { get; set; }
        [MaxLength(20)]
        public string SpecimenCode { get; set; }
        [MaxLength(100)]
        public string SpecimenName { get; set; }
        [MaxLength(80)]
        public string CreatedBy { get; set; }
        public DateTime CreatedOn { get; set; }
        [MaxLength(80)]
        public string CollectedBy { get; set; }
        [MaxLength(500)]
        public string CollectedRemarks { get; set; }
        [MaxLength(80)]
        public string ReceivedBy { get; set; }
        [MaxLength(500)]
        public string ReceivedRemarks { get; set; }
        public ReportStatusType ReportStatus { get; set; }
        
        [MaxLength(20)]
        public string HISRequestId { get; set; }
        [MaxLength(20)]
        public string HISRequestNo { get; set; }
        [MaxLength(20)]
        public string DepartmentId { get; set; }
        [MaxLength(80)]
        public string Department { get; set; }
        [NotMapped]
        public bool RequireReOpenion { get; set; }
        [NotMapped]
        public string LISTestCode { get; set; }
        [NotMapped]
        public string TestParameterNames { get; set; }
        [NotMapped]
        public string Fingerprint { get; set; }

        /* DTO Relations*/
        [ForeignKey("Patient")]
        public long PatientId { get; set; }

        public virtual PatientDetail Patient { get; set; }

        [ForeignKey("PatientVisit")]
        public long? PatientVisitId { get; set; }

        [JsonIgnore]
        public virtual PatientVisit PatientVisit { get; set; }

        [JsonIgnore]
        public virtual IEnumerable<TestResult> TestResults { get; set; }

        [JsonIgnore]
        public virtual IEnumerable<TestParameter> TestParameters { get; set; }
    }

    public class BarCodeDto
    {       
        public string SampleNo { get; set; }       
        public string HISTestName { get; set; } 
        public string SpecimenName { get; set; }
        public string PatientName { get; set; }
        public DateTime SampleCollectionDate { get; set; }
        public string MRNo { get; set; }
        public string VisitId { get; set; }        
        public string HISRequestNo { get; set; }
        public string Department { get; set; }
        public long PatientId { get; set; }
    }

    public class LISDto
    {
        public long TestRequestId { get; set; }
        public long PatientId { get; set; }
        public string SampleNo { get; set; }
        public DateTime SampleCollectionDate { get; set; }
        public string LISTestCode { get; set; }
        public string SpecimenName { get; set; }
        public string PatientName { get; set; }
        public DateTime DOB { get; set; }
        public string Gender { get; set; }
        public string GroupName { get; set; }
    }
}
