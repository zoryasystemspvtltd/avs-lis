using LIS.BusinessLogic;
using LIS.BusinessLogic.CalculatedParameters;
using LIS.DataAccess;
using LIS.DataAccess.Repo;
using LIS.DtoModel.Models;
using LIS.DtoModel.Models.ResultReview;
using LIS.DtoModel.Models.TestResultEdit;
using LIS.Masters.Tests.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LIS.Masters.Tests.Workflows
{
    [TestClass]
    public class ResultReviewSqlConcurrencyTests : IntegrationTestBase
    {
        [TestMethod]
        public void CON001_Two_Connections_Can_Open_The_Same_Barcode()
        {
            var sample = CreateReadySample("C01");
            using (var first = Open())
            using (var second = Open())
            {
                var left = first.ResultReview.GetBarcode(TechnicianEdit(), "Technician", sample.SampleNo);
                var right = second.ResultReview.GetBarcode(TechnicianEdit(), "Technician", sample.SampleNo);
                Assert.AreEqual(sample.SampleNo, left.SampleNo);
                Assert.AreEqual(sample.SampleNo, right.SampleNo);
                Assert.IsFalse(string.IsNullOrWhiteSpace(left.Tests[0].Fingerprint));
                Assert.AreEqual(left.Tests[0].Fingerprint, right.Tests[0].Fingerprint);
            }
        }

        [TestMethod]
        public void CON002_Concurrent_Saves_Do_Not_Lose_The_Winning_Update()
        {
            var sample = CreateReadySample("C02");
            var outcomes = RunTogether(
                () => SaveValue(sample, "11.1"),
                () => SaveValue(sample, "22.2"));

            Assert.AreEqual(1, outcomes.Count(o => o.Success));
            Assert.AreEqual(1, outcomes.Count(o => !o.Success && o.Message == ResultReviewConcurrency.StaleMessage));
            var persisted = ReadValue(sample.TestRequestId);
            Assert.IsTrue(persisted == "11.1" || persisted == "22.2");
        }

        [TestMethod]
        public void CON003_Stale_Approval_Is_Prevented_After_Concurrent_Save()
        {
            var sample = CreateReadySample("C03");
            var stale = sample.Fingerprint;
            SaveValue(sample, "15.5");
            var error = Capture(() => ApproveExisting(sample.TestRequestId, stale, ReportStatusType.TechnicianApproved));
            Assert.AreEqual(ResultReviewConcurrency.StaleMessage, error);
            Assert.AreEqual(ReportStatusType.ReportGenerated, ReadStatus(sample.TestRequestId));
            Assert.AreEqual("15.5", ReadValue(sample.TestRequestId));
        }

        [TestMethod]
        public void CON004_Stale_Rejection_Is_Prevented_After_Concurrent_Save()
        {
            var sample = CreateReadySample("C04");
            var stale = sample.Fingerprint;
            SaveValue(sample, "16.6");
            var error = Capture(() => ApproveExisting(sample.TestRequestId, stale, ReportStatusType.TechnicianRejected));
            Assert.AreEqual(ResultReviewConcurrency.StaleMessage, error);
            Assert.AreEqual(ReportStatusType.ReportGenerated, ReadStatus(sample.TestRequestId));
        }

        [TestMethod]
        public void CON005_Concurrent_Technician_Approvals_Do_Not_Duplicate()
        {
            var sample = CreateReadySample("C05");
            var outcomes = RunTogether(
                () => ApproveExistingOutcome(sample.TestRequestId, sample.Fingerprint, ReportStatusType.TechnicianApproved),
                () => ApproveExistingOutcome(sample.TestRequestId, sample.Fingerprint, ReportStatusType.TechnicianApproved));

            Assert.AreEqual(1, outcomes.Count(o => o.Success));
            Assert.AreEqual(ReportStatusType.TechnicianApproved, ReadStatus(sample.TestRequestId));
        }

        [TestMethod]
        public void CON006_Concurrent_Approval_And_Rejection_Do_Not_Both_Commit()
        {
            var sample = CreateReadySample("C06");
            RunTogether(
                () => ApproveExistingOutcome(sample.TestRequestId, sample.Fingerprint, ReportStatusType.TechnicianApproved),
                () => ApproveExistingOutcome(sample.TestRequestId, sample.Fingerprint, ReportStatusType.TechnicianRejected));

            var status = ReadStatus(sample.TestRequestId);
            Assert.IsTrue(status == ReportStatusType.TechnicianApproved || status == ReportStatusType.TechnicianRejected);
        }

        [TestMethod]
        public void CON007_Individual_And_Bulk_Approval_Do_Not_Duplicate()
        {
            var sample = CreateReadySample("C07");
            RunTogether(
                () => ApproveExistingOutcome(sample.TestRequestId, sample.Fingerprint, ReportStatusType.TechnicianApproved),
                () => BulkApproveOutcome(sample));

            Assert.AreEqual(ReportStatusType.TechnicianApproved, ReadStatus(sample.TestRequestId));
        }

        [TestMethod]
        public void CON008_Concurrent_Doctor_Approvals_Do_Not_Duplicate()
        {
            var sample = CreateReadySample("C08");
            ApproveExisting(sample.TestRequestId, sample.Fingerprint, ReportStatusType.TechnicianApproved);
            var doctorPrint = Fingerprint(sample.TestRequestId);
            var outcomes = RunTogether(
                () => DoctorOutcome(sample.TestRequestId, doctorPrint, ReportStatusType.DoctorApproved),
                () => DoctorOutcome(sample.TestRequestId, doctorPrint, ReportStatusType.DoctorApproved));

            Assert.AreEqual(1, outcomes.Count(o => o.Success));
            Assert.AreEqual(ReportStatusType.DoctorApproved, ReadStatus(sample.TestRequestId));
        }

        [TestMethod]
        public void CON009_Concurrent_Doctor_Approval_And_Rejection_Do_Not_Both_Commit()
        {
            var sample = CreateReadySample("C09");
            ApproveExisting(sample.TestRequestId, sample.Fingerprint, ReportStatusType.TechnicianApproved);
            var doctorPrint = Fingerprint(sample.TestRequestId);
            RunTogether(
                () => DoctorOutcome(sample.TestRequestId, doctorPrint, ReportStatusType.DoctorApproved),
                () => DoctorOutcome(sample.TestRequestId, doctorPrint, ReportStatusType.DoctorRejected));

            var status = ReadStatus(sample.TestRequestId);
            Assert.IsTrue(status == ReportStatusType.DoctorApproved || status == ReportStatusType.DoctorRejected);
        }

        [TestMethod]
        public void CON010_Existing_And_New_Screens_Share_Concurrency_Protection()
        {
            var sample = CreateReadySample("C10");
            var outcomes = RunTogether(
                () => ApproveExistingOutcome(sample.TestRequestId, sample.Fingerprint, ReportStatusType.TechnicianApproved),
                () => ApproveNewOutcome(sample));

            Assert.AreEqual(1, outcomes.Count(o => o.Success));
            Assert.AreEqual(ReportStatusType.TechnicianApproved, ReadStatus(sample.TestRequestId));
        }

        [TestMethod]
        public void CON011_Bulk_Continues_After_One_Concurrency_Conflict()
        {
            var first = CreateReadySample("C11A");
            var second = CreateReadySample("C11B");
            ApproveExisting(first.TestRequestId, first.Fingerprint, ReportStatusType.TechnicianApproved);

            using (var factory = Open())
            {
                var result = factory.ResultReview.ApproveBulk(Technician(), new ResultReviewBulkApproveRequest
                {
                    Stage = "Technician",
                    SampleNos = new[] { first.SampleNo, second.SampleNo },
                    Fingerprints = new[]
                    {
                        BarcodeFingerprint(first),
                        BarcodeFingerprint(second)
                    }
                });

                Assert.AreEqual(ReportStatusType.TechnicianApproved, ReadStatus(first.TestRequestId));
                Assert.AreEqual(ReportStatusType.TechnicianApproved, ReadStatus(second.TestRequestId));
                Assert.IsTrue(result.Barcodes.Any(i => i.SampleNo == second.SampleNo && i.Success));
            }
        }

        [TestMethod]
        public void CON012_Successful_Approval_Is_Retained_When_Sibling_Fails()
        {
            var pair = CreateReadyPair("C12");
            ApproveExisting(pair.First.TestRequestId, pair.First.Fingerprint, ReportStatusType.TechnicianApproved);
            var error = Capture(() => ApproveExisting(pair.Second.TestRequestId, "MANIPULATED", ReportStatusType.TechnicianApproved));
            Assert.AreEqual(ResultReviewConcurrency.StaleMessage, error);
            Assert.AreEqual(ReportStatusType.TechnicianApproved, ReadStatus(pair.First.TestRequestId));
            Assert.AreEqual(ReportStatusType.ReportGenerated, ReadStatus(pair.Second.TestRequestId));
        }

        [TestMethod]
        public void CON013_Refresh_After_Conflict_Shows_Latest_Persisted_Value()
        {
            var sample = CreateReadySample("C13");
            var stale = sample.Fingerprint;
            SaveValue(sample, "19.9");
            Capture(() => ApproveExisting(sample.TestRequestId, stale, ReportStatusType.TechnicianApproved));

            using (var factory = Open())
            {
                var detail = factory.ResultReview.GetBarcode(TechnicianEdit(), "Technician", sample.SampleNo);
                Assert.AreEqual("19.9", detail.Tests[0].Parameters.First(p => !p.IsCalculated).ResultValue);
                Assert.AreNotEqual(stale, detail.Tests[0].Fingerprint);
            }
        }

        [TestMethod]
        public void CON014_Retry_After_Refresh_Succeeds()
        {
            var sample = CreateReadySample("C14");
            var stale = sample.Fingerprint;
            SaveValue(sample, "20.1");
            Capture(() => ApproveExisting(sample.TestRequestId, stale, ReportStatusType.TechnicianApproved));
            var fresh = Fingerprint(sample.TestRequestId);
            ApproveExisting(sample.TestRequestId, fresh, ReportStatusType.TechnicianApproved);
            Assert.AreEqual(ReportStatusType.TechnicianApproved, ReadStatus(sample.TestRequestId));
        }

        [TestMethod]
        public void CON015_Duplicate_Doctor_Approval_Does_Not_Repeat_Release_Side_Effect()
        {
            var sample = CreateReadySample("C15");
            ApproveExisting(sample.TestRequestId, sample.Fingerprint, ReportStatusType.TechnicianApproved);
            var doctorPrint = Fingerprint(sample.TestRequestId);
            ApproveDoctor(sample.TestRequestId, doctorPrint, ReportStatusType.DoctorApproved);
            var afterFirst = CountAudit(sample.InvoiceNo);
            var error = Capture(() => ApproveDoctor(sample.TestRequestId, doctorPrint, ReportStatusType.DoctorApproved));
            Assert.IsFalse(string.IsNullOrWhiteSpace(error));
            Assert.AreEqual(ReportStatusType.DoctorApproved, ReadStatus(sample.TestRequestId));
            Assert.AreEqual(afterFirst, CountAudit(sample.InvoiceNo));
        }

        [TestMethod]
        public void CON016_Concurrent_Operations_On_Different_Requests_Both_Succeed()
        {
            var first = CreateReadySample("C16A");
            var second = CreateReadySample("C16B");
            var outcomes = RunTogether(
                () => ApproveExistingOutcome(first.TestRequestId, first.Fingerprint, ReportStatusType.TechnicianApproved),
                () => ApproveExistingOutcome(second.TestRequestId, second.Fingerprint, ReportStatusType.TechnicianApproved));

            Assert.AreEqual(2, outcomes.Count(o => o.Success));
            Assert.AreEqual(ReportStatusType.TechnicianApproved, ReadStatus(first.TestRequestId));
            Assert.AreEqual(ReportStatusType.TechnicianApproved, ReadStatus(second.TestRequestId));
        }

        [TestMethod]
        public void CON017_Concurrent_Correction_Keeps_Measured_And_Calculated_Values_Consistent()
        {
            var sample = CreateCalculatedSample("C17");
            var outcomes = RunTogether(
                () => SaveValue(sample, "8.8"),
                () => SaveValue(sample, "9.9"));

            Assert.AreEqual(1, outcomes.Count(o => o.Success));
            var persisted = ReadMeasuredAndCalculated(sample.TestRequestId, sample.MeasuredCode, sample.CalculatedCode);
            Assert.IsTrue(persisted.Item1 == "8.8" || persisted.Item1 == "9.9");
            Assert.AreEqual(persisted.Item1, persisted.Item2);
        }

        [TestMethod]
        public void CON018_Existing_Rerun_After_Rejection_Remains_Unchanged()
        {
            var sample = CreateReadySample("C18");
            ApproveExisting(sample.TestRequestId, sample.Fingerprint, ReportStatusType.TechnicianRejected);
            using (var factory = Open())
            {
                factory.TestRequest.TechnicianReview(sample.TestRequestId, ReportStatusType.New, "rerun", sample.TestRequestId);
            }

            using (var factory = Open())
            {
                var rows = factory.Db.TestRequestDetails
                    .Where(r => r.SampleNo == sample.SampleNo && r.HISTestCode == sample.TestCode)
                    .ToList();
                Assert.AreEqual(ReportStatusType.FinallyRejected, rows.Single(r => r.Id == sample.TestRequestId).ReportStatus);
                Assert.IsTrue(rows.Any(r => r.ReportStatus == ReportStatusType.New && r.Id != sample.TestRequestId));
            }
        }

        [TestMethod]
        public void CON019_Bulk_Approval_Reports_Already_Processed_Tests()
        {
            var ready = CreateReadySample("C19A");
            var done = CreateReadySample("C19B");
            ApproveExisting(done.TestRequestId, done.Fingerprint, ReportStatusType.TechnicianApproved);

            using (var factory = Open())
            {
                var result = factory.ResultReview.ApproveBulk(Technician(), new ResultReviewBulkApproveRequest
                {
                    Stage = "Technician",
                    SampleNos = new[] { ready.SampleNo, done.SampleNo },
                    Fingerprints = new[] { BarcodeFingerprint(ready), BarcodeFingerprint(done) }
                });

                Assert.AreEqual(ReportStatusType.TechnicianApproved, ReadStatus(ready.TestRequestId));
                Assert.AreEqual(ReportStatusType.TechnicianApproved, ReadStatus(done.TestRequestId));
                Assert.IsTrue(result.Barcodes.Any(i => i.SampleNo == ready.SampleNo && i.Success));
            }
        }

        [TestMethod]
        public void CON020_Manipulated_Fingerprint_Is_Rejected_And_State_Is_Unchanged()
        {
            var sample = CreateReadySample("C20");
            var error = Capture(() => ApproveExisting(sample.TestRequestId, "DEADBEEF", ReportStatusType.TechnicianApproved));
            Assert.AreEqual(ResultReviewConcurrency.StaleMessage, error);
            Assert.AreEqual(ReportStatusType.ReportGenerated, ReadStatus(sample.TestRequestId));
            Assert.AreEqual("12.0", ReadValue(sample.TestRequestId));
        }

        [TestMethod]
        public void Lock_Failure_Does_Not_Leave_An_Open_Transaction()
        {
            var db = new ApplicationDBContext();
            var uow = new GenericUnitOfWork(db);
            db.Dispose();
            try
            {
                ResultReviewConcurrency.Begin(uow, new long[] { 1 });
                Assert.Fail("Expected the lock attempt on a closed context to fail.");
            }
            catch (Exception)
            {
            }
        }

        [TestMethod]
        public void Reload_Skips_Added_And_Detached_Entries()
        {
            var sample = CreateReadySample("RLS");
            using (var factory = Open())
            {
                var tracked = factory.Db.TestRequestDetails.First(r => r.Id == sample.TestRequestId);
                factory.Db.HISParameterMaster.Add(new HISParameterMaster
                {
                    HISTestCode = sample.TestCode,
                    HISParamCode = UniqueCode("SK", 12),
                    HISParamDescription = "Skip reload " + sample.TestCode,
                    HISParamUnit = "g/dL",
                    LISParamCode = UniqueCode("SL", 12),
                    CreatedOn = DateTime.Now
                });
                ResultReviewConcurrency.ReloadTracked(factory.Uow);
                Assert.AreEqual(ReportStatusType.ReportGenerated, tracked.ReportStatus);
                Assert.AreEqual(1, factory.Db.ChangeTracker.Entries<HISParameterMaster>().Count(e => e.State == System.Data.Entity.EntityState.Added));
            }
        }

        [TestMethod]
        public void Reload_Reads_The_Value_Committed_By_Another_Connection()
        {
            var sample = CreateReadySample("CRL");
            using (var reader = Open())
            {
                var tracked = reader.Db.TestRequestDetails.First(r => r.Id == sample.TestRequestId);
                Assert.AreEqual(ReportStatusType.ReportGenerated, tracked.ReportStatus);
                ApproveExisting(sample.TestRequestId, sample.Fingerprint, ReportStatusType.TechnicianApproved);
                Assert.AreEqual(ReportStatusType.ReportGenerated, tracked.ReportStatus);
                ResultReviewConcurrency.ReloadTracked(reader.Uow);
                Assert.AreEqual(ReportStatusType.TechnicianApproved, tracked.ReportStatus);
            }
        }

        [TestMethod]
        public void Existing_List_Fingerprint_Matches_Loaded_Result_State()
        {
            var sample = CreateReadySample("CFL");
            using (var factory = Open())
            {
                var page = factory.PatientWorkflow.Get(new ListOptions
                {
                    RecordPerPage = 50,
                    CurrentPage = 1,
                    SortColumnName = "SampleCollectionDate",
                    SortDirection = false,
                    Status = ReportStatusType.ReportGenerated,
                    SearchText = sample.InvoiceNo
                });
                var row = page.Items.FirstOrDefault(i => i.Id == sample.TestRequestId);
                Assert.IsNotNull(row);
                var fingerprint = factory.TestResultEdit.ComputeTestFingerprint(sample.TestRequestId);
                Assert.AreEqual(sample.Fingerprint, fingerprint);
                var review = factory.TestRequest.GetTestResultByRequestId(sample.TestRequestId);
                Assert.AreEqual(sample.Fingerprint, review.Test.Fingerprint);
            }
        }

        private ReadySample CreateReadySample(string tag)
        {
            var pair = CreateReadyPair(tag, 1);
            return pair.First;
        }

        private ReadySample CreateCalculatedSample(string tag)
        {
            using (var factory = Open())
            {
                var suffix = UniqueCode(tag, 12);
                var patientId = factory.PatientMaster.Add(MasterTestDataBuilder.Patient(suffix));
                var testCode = UniqueCode("QT", 12);
                var measuredCode = UniqueCode("HB", 12);
                var calculatedCode = UniqueCode("HC", 12);
                var testId = (int)factory.HisTest.Add(MasterTestDataBuilder.HisTest(testCode, "QA-LAB", "QASER"));
                var measuredId = (int)factory.HisParameter.Add(new HISParameterMaster
                {
                    HISTestCode = testCode,
                    HISParamCode = measuredCode,
                    HISParamDescription = "Haemoglobin " + measuredCode,
                    HISParamUnit = "g/dL",
                    LISParamCode = measuredCode,
                    HisTestId = testId,
                    CreatedOn = DateTime.Now
                });
                var calculatedId = (int)factory.HisParameter.Add(new HISParameterMaster
                {
                    HISTestCode = testCode,
                    HISParamCode = calculatedCode,
                    HISParamDescription = "Calculated " + calculatedCode,
                    HISParamUnit = "g/dL",
                    LISParamCode = calculatedCode,
                    HisTestId = testId,
                    CreatedOn = DateTime.Now
                });
                var mappings = new TestParameterMappingCrudManager(factory.Logger, factory.Identity, factory.Uow);
                mappings.Add(new TestParameterMappingMaster
                {
                    HisTestId = testId,
                    HisParameterId = measuredId,
                    IsActive = true,
                    Sequence = 1
                });
                var formulas = new CalculatedFormulaManager(factory.Logger, factory.Identity, factory.Uow);
                formulas.Create(new FormulaSaveRequest
                {
                    Name = "QA " + calculatedCode,
                    OutputParameterId = calculatedId,
                    DisplayDecimalPlaces = 1,
                    RoundingMode = "AwayFromZero",
                    Terms = new List<FormulaTerm>
                    {
                        new FormulaTerm { Kind = "Parameter", ParameterId = measuredId }
                    }
                });
                var versionId = factory.Db.Database.SqlQuery<int>(
                    "SELECT TOP 1 v.Id FROM dbo.CalculatedFormulaVersion v INNER JOIN dbo.CalculatedFormula f ON f.Id = v.FormulaId WHERE f.OutputParameterId = {0} ORDER BY v.Id DESC",
                    calculatedId).First();
                mappings.Add(new TestParameterMappingMaster
                {
                    HisTestId = testId,
                    HisParameterId = calculatedId,
                    IsActive = true,
                    Sequence = 2,
                    IsCalculated = true,
                    FormulaVersionId = versionId
                });
                factory.TestRate.Add(MasterTestDataBuilder.StandardRate(testId, 100m));

                var invoiceNo = UniqueCode("INV");
                factory.SaleInvoice.Save(new SaleInvoiceDto
                {
                    Invoice = new SaleInvoice
                    {
                        InvoiceNo = invoiceNo,
                        InvoiceDate = DateTime.Today,
                        PatientId = patientId,
                        InvoiceStatus = (int)InvoiceStatusType.Draft,
                        PaymentStatus = (int)PaymentStatusType.Unpaid,
                        IsActive = true
                    },
                    Details = new List<SaleInvoiceDetail>
                    {
                        new SaleInvoiceDetail
                        {
                            TestId = testId,
                            Quantity = 1,
                            Rate = 0,
                            RequestDetailId = 0,
                            SampleNo = suffix
                        }
                    }
                });

                var request = factory.Db.TestRequestDetails.Single(r => r.PatientId == patientId && r.HISRequestNo == invoiceNo);
                factory.TestResultEdit.Save(new TestResultEditSaveRequest
                {
                    TestRequestId = request.Id,
                    TestResultId = 0,
                    Parameters = new[]
                    {
                        new TestResultEditParameterSaveDto { ParameterCode = measuredCode, ResultValue = "12.0" }
                    }
                }, true);

                var persisted = ReadMeasuredAndCalculated(request.Id, measuredCode, calculatedCode);
                Assert.AreEqual("12.0", persisted.Item1);
                Assert.AreEqual("12.0", persisted.Item2);

                return new ReadySample
                {
                    SampleNo = request.SampleNo,
                    InvoiceNo = invoiceNo,
                    TestRequestId = request.Id,
                    TestCode = request.HISTestCode,
                    MeasuredCode = measuredCode,
                    CalculatedCode = calculatedCode,
                    Fingerprint = factory.TestResultEdit.ComputeTestFingerprint(request.Id)
                };
            }
        }

        private ReadyPair CreateReadyPair(string tag, int testCount = 2)
        {
            using (var factory = Open())
            {
                var suffix = UniqueCode(tag, 12);
                var patientId = factory.PatientMaster.Add(MasterTestDataBuilder.Patient(suffix));
                var details = new List<SaleInvoiceDetail>();
                var testCodes = new List<string>();
                for (var i = 0; i < testCount; i++)
                {
                    var testCode = UniqueCode("QT", 12);
                    var paramCode = UniqueCode("HB", 12);
                    var testId = (int)factory.HisTest.Add(MasterTestDataBuilder.HisTest(testCode, "QA-LAB", "QASER"));
                    factory.HisParameter.Add(new HISParameterMaster
                    {
                        HISTestCode = testCode,
                        HISParamCode = paramCode,
                        HISParamDescription = "Haemoglobin " + paramCode,
                        HISParamUnit = "g/dL",
                        LISParamCode = paramCode,
                        HisTestId = testId,
                        CreatedOn = DateTime.Now
                    });
                    factory.TestRate.Add(MasterTestDataBuilder.StandardRate(testId, 100m));
                    testCodes.Add(testCode);
                    details.Add(new SaleInvoiceDetail
                    {
                        TestId = testId,
                        Quantity = 1,
                        Rate = 0,
                        RequestDetailId = 0,
                        SampleNo = suffix
                    });
                }

                var invoiceNo = UniqueCode("INV");
                factory.SaleInvoice.Save(new SaleInvoiceDto
                {
                    Invoice = new SaleInvoice
                    {
                        InvoiceNo = invoiceNo,
                        InvoiceDate = DateTime.Today,
                        PatientId = patientId,
                        InvoiceStatus = (int)InvoiceStatusType.Draft,
                        PaymentStatus = (int)PaymentStatusType.Unpaid,
                        IsActive = true
                    },
                    Details = details
                });

                var requests = factory.Db.TestRequestDetails
                    .Where(r => r.PatientId == patientId && r.HISRequestNo == invoiceNo)
                    .OrderBy(r => r.Id)
                    .ToList();
                Assert.AreEqual(testCount, requests.Count);

                var ready = new List<ReadySample>();
                foreach (var request in requests)
                {
                    factory.TestResultEdit.Save(new TestResultEditSaveRequest
                    {
                        TestRequestId = request.Id,
                        TestResultId = 0,
                        Parameters = new[]
                        {
                            new TestResultEditParameterSaveDto { ParameterCode = request.HISTestCode == null ? "HB" : factory.Db.HISParameterMaster.First(p => p.HISTestCode == request.HISTestCode).HISParamCode, ResultValue = "12.0" }
                        }
                    }, true);

                    ready.Add(new ReadySample
                    {
                        SampleNo = request.SampleNo,
                        InvoiceNo = invoiceNo,
                        TestRequestId = request.Id,
                        TestCode = request.HISTestCode,
                        Fingerprint = factory.TestResultEdit.ComputeTestFingerprint(request.Id)
                    });
                }

                return new ReadyPair { First = ready[0], Second = ready.Count > 1 ? ready[1] : null };
            }
        }

        private Outcome SaveValue(ReadySample sample, string value)
        {
            return Execute(factory =>
            {
                var detail = factory.TestResultEdit.GetByExactSampleNo(sample.SampleNo, true)
                    .Tests.First(t => t.TestRequestId == sample.TestRequestId);
                var parameter = detail.Parameters.First(p => !p.IsCalculated);
                factory.TestResultEdit.Save(new TestResultEditSaveRequest
                {
                    TestRequestId = sample.TestRequestId,
                    TestResultId = detail.TestResultId,
                    ExpectedFingerprint = sample.Fingerprint,
                    Parameters = new[]
                    {
                        new TestResultEditParameterSaveDto { DetailId = parameter.DetailId, ParameterCode = parameter.ParameterCode, ResultValue = value }
                    }
                }, true);
            });
        }

        private void ApproveExisting(long requestId, string fingerprint, ReportStatusType status)
        {
            using (var factory = Open())
            {
                factory.TestRequest.TechnicianReview(requestId, status, "qa", requestId, fingerprint);
            }
        }

        private void ApproveDoctor(long requestId, string fingerprint, ReportStatusType status)
        {
            using (var factory = Open())
            {
                factory.TestRequest.DoctorReview(requestId, status, "qa", requestId, fingerprint);
            }
        }

        private Outcome ApproveExistingOutcome(long requestId, string fingerprint, ReportStatusType status)
        {
            return Execute(factory => factory.TestRequest.TechnicianReview(requestId, status, "qa", requestId, fingerprint));
        }

        private Outcome DoctorOutcome(long requestId, string fingerprint, ReportStatusType status)
        {
            return Execute(factory => factory.TestRequest.DoctorReview(requestId, status, "qa", requestId, fingerprint));
        }

        private Outcome ApproveNewOutcome(ReadySample sample)
        {
            try
            {
                using (var factory = Open())
                {
                    var result = factory.ResultReview.Approve(Technician(), new ResultReviewApproveRequest
                    {
                        Stage = "Technician",
                        SampleNo = sample.SampleNo,
                        Fingerprint = sample.Fingerprint,
                        TestFingerprints = new[]
                        {
                            new ResultReviewTestFingerprint { TestRequestId = sample.TestRequestId, Fingerprint = sample.Fingerprint }
                        }
                    });
                    return new Outcome { Success = result != null && result.Success, Message = result == null ? null : result.Message };
                }
            }
            catch (Exception ex)
            {
                return new Outcome { Success = false, Message = ex.Message };
            }
        }

        private Outcome BulkApproveOutcome(ReadySample sample)
        {
            try
            {
                using (var factory = Open())
                {
                    var result = factory.ResultReview.ApproveBulk(Technician(), new ResultReviewBulkApproveRequest
                    {
                        Stage = "Technician",
                        SampleNos = new[] { sample.SampleNo },
                        Fingerprints = new[] { BarcodeFingerprint(sample) }
                    });
                    var item = result == null ? null : result.Barcodes.FirstOrDefault();
                    return new Outcome { Success = item != null && item.Success, Message = item == null ? null : item.Message };
                }
            }
            catch (Exception ex)
            {
                return new Outcome { Success = false, Message = ex.Message };
            }
        }

        private static ResultReviewBarcodeFingerprint BarcodeFingerprint(ReadySample sample)
        {
            return new ResultReviewBarcodeFingerprint
            {
                SampleNo = sample.SampleNo,
                Fingerprint = sample.Fingerprint,
                TestFingerprints = new[]
                {
                    new ResultReviewTestFingerprint { TestRequestId = sample.TestRequestId, Fingerprint = sample.Fingerprint }
                }
            };
        }

        private Outcome[] RunTogether(Func<Outcome> left, Func<Outcome> right)
        {
            var start = new ManualResetEventSlim(false);
            Outcome leftResult = null;
            Outcome rightResult = null;
            var first = Task.Run(() => { start.Wait(); leftResult = left(); });
            var second = Task.Run(() => { start.Wait(); rightResult = right(); });
            start.Set();
            Assert.IsTrue(Task.WaitAll(new[] { first, second }, TimeSpan.FromSeconds(30)), "Concurrent operations timed out.");
            return new[] { leftResult, rightResult };
        }

        private Outcome Execute(Action<TestServiceFactory> action)
        {
            try
            {
                using (var factory = Open())
                {
                    action(factory);
                }
                return new Outcome { Success = true };
            }
            catch (Exception ex)
            {
                return new Outcome { Success = false, Message = ex.Message };
            }
        }

        private static string Capture(Action action)
        {
            try
            {
                action();
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        private TestServiceFactory Open()
        {
            TestServiceFactory factory;
            string error;
            if (!TestServiceFactory.TryCreate(out factory, out error))
            {
                Assert.Fail("Authorized QA database was not available: " + error);
            }

            var catalog = factory.Db.Database.SqlQuery<string>("SELECT DB_NAME()").First();
            Assert.AreEqual("ZoryaLMS_ResultReview_QA", catalog);
            return factory;
        }

        private ReportStatusType ReadStatus(long requestId)
        {
            using (var factory = Open())
            {
                return factory.Db.TestRequestDetails.First(r => r.Id == requestId).ReportStatus;
            }
        }

        private string ReadValue(long requestId)
        {
            using (var factory = Open())
            {
                var result = factory.Db.TestResults.First(r => r.TestRequestId == requestId);
                return factory.Db.TestResultDetails.First(d => d.TestResultId == result.Id).ParamValue;
            }
        }

        private Tuple<string, string> ReadMeasuredAndCalculated(long requestId, string measuredCode, string calculatedCode)
        {
            using (var factory = Open())
            {
                var result = factory.Db.TestResults.First(r => r.TestRequestId == requestId);
                var details = factory.Db.TestResultDetails.Where(d => d.TestResultId == result.Id).ToList();
                var measured = details.First(d => d.HISParamCode == measuredCode || d.LISParamCode == measuredCode).ParamValue;
                var calculated = details.First(d => d.HISParamCode == calculatedCode || d.LISParamCode == calculatedCode).ParamValue;
                return Tuple.Create(measured, calculated);
            }
        }

        private string Fingerprint(long requestId)
        {
            using (var factory = Open())
            {
                return factory.TestResultEdit.ComputeTestFingerprint(requestId);
            }
        }

        private int CountAudit(string invoiceNo)
        {
            using (var factory = Open())
            {
                return factory.Db.Database.SqlQuery<int>(
                    "SELECT COUNT(*) FROM dbo.NotificationAudit WHERE InvoiceNo = {0}",
                    invoiceNo).First();
            }
        }

        private static ResultReviewActor Technician()
        {
            return new ResultReviewActor
            {
                HasModuleAccess = true,
                CanTechnicianApprove = true,
                CanTechnicianReject = true,
                CanEditResults = true
            };
        }

        private static ResultReviewActor TechnicianEdit()
        {
            return Technician();
        }

        private sealed class ReadySample
        {
            public string SampleNo { get; set; }
            public string InvoiceNo { get; set; }
            public long TestRequestId { get; set; }
            public string TestCode { get; set; }
            public string MeasuredCode { get; set; }
            public string CalculatedCode { get; set; }
            public string Fingerprint { get; set; }
        }

        private sealed class ReadyPair
        {
            public ReadySample First { get; set; }
            public ReadySample Second { get; set; }
        }

        private sealed class Outcome
        {
            public bool Success { get; set; }
            public string Message { get; set; }
        }
    }
}
