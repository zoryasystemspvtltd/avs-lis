using LIS.DtoModel.Models.TestResultEdit;
using System;
using System.Collections.Generic;

namespace LIS.DtoModel.Models.ResultReview
{
    public static class ResultReviewStages
    {
        public const string Technician = "Technician";
        public const string Doctor = "Doctor";
    }

    public class ResultReviewActor
    {
        public bool IsAdministrator { get; set; }
        public bool HasModuleAccess { get; set; }
        public bool CanTechnicianApprove { get; set; }
        public bool CanTechnicianReject { get; set; }
        public bool CanDoctorApprove { get; set; }
        public bool CanDoctorReject { get; set; }
        public bool CanEditResults { get; set; }
        public string ActivityMember { get; set; }
    }

    public class ResultReviewContextDto
    {
        public bool CanTechnician { get; set; }
        public bool CanDoctor { get; set; }
        public bool CanEdit { get; set; }
        public string DefaultStage { get; set; }
        public bool RequiresStageSelection { get; set; }
    }

    public class ResultReviewBarcodeDto
    {
        public string SampleNo { get; set; }
        public string PatientName { get; set; }
        public string PatientId { get; set; }
        public string InvoiceNo { get; set; }
        public int TestCount { get; set; }
        public DateTime? CollectionDate { get; set; }
    }

    public class ResultReviewPendingDto
    {
        public string Stage { get; set; }
        public int PendingCount { get; set; }
        public IList<ResultReviewBarcodeDto> Barcodes { get; set; }
    }

    public class ResultReviewDetailDto
    {
        public string Stage { get; set; }
        public string SampleNo { get; set; }
        public string InvoiceNo { get; set; }
        public string PatientName { get; set; }
        public string PatientId { get; set; }
        public string Age { get; set; }
        public string Gender { get; set; }
        public DateTime? SampleCollectionDate { get; set; }
        public DateTime? SampleReceivedDate { get; set; }
        public string SpecimenName { get; set; }
        public string SpecimenCode { get; set; }
        public bool CanEdit { get; set; }
        public string Fingerprint { get; set; }
        public IList<long> EligibleTestRequestIds { get; set; }
        public IList<TestResultEditTestDto> Tests { get; set; }
    }

    public class ResultReviewSaveRequest
    {
        public string Stage { get; set; }
        public string SampleNo { get; set; }
        public string Fingerprint { get; set; }
        public IList<TestResultEditSaveRequest> Tests { get; set; }
    }

    public class ResultReviewApproveRequest
    {
        public string Stage { get; set; }
        public string SampleNo { get; set; }
        public string Note { get; set; }
        public string Fingerprint { get; set; }
        public IList<ResultReviewTestFingerprint> TestFingerprints { get; set; }
    }

    public class ResultReviewRejectRequest
    {
        public string Stage { get; set; }
        public string SampleNo { get; set; }
        public long TestRequestId { get; set; }
        public string Note { get; set; }
        public string Fingerprint { get; set; }
    }

    public class ResultReviewBulkApproveRequest
    {
        public string Stage { get; set; }
        public IList<string> SampleNos { get; set; }
        public string Note { get; set; }
        public IList<ResultReviewBarcodeFingerprint> Fingerprints { get; set; }
    }

    public class ResultReviewTestFingerprint
    {
        public long TestRequestId { get; set; }
        public string Fingerprint { get; set; }
    }

    public class ResultReviewBarcodeFingerprint
    {
        public string SampleNo { get; set; }
        public string Fingerprint { get; set; }
        public IList<ResultReviewTestFingerprint> TestFingerprints { get; set; }
    }

    public class ResultReviewOperationResult
    {
        public bool Success { get; set; }
        public string SampleNo { get; set; }
        public string Outcome { get; set; }
        public string Message { get; set; }
        public int ApprovedTestCount { get; set; }
        public string ResultingStatus { get; set; }
    }

    public class ResultReviewBulkResult
    {
        public int RequestedCount { get; set; }
        public int SuccessCount { get; set; }
        public int FailedCount { get; set; }
        public int SkippedCount { get; set; }
        public int ApprovedTestCount { get; set; }
        public bool PartialSuccess { get; set; }
        public IList<ResultReviewOperationResult> Barcodes { get; set; }
    }
}
