using LIS.DataAccess.Repo;
using LIS.DtoModel.Models;
using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;

namespace LIS.BusinessLogic
{
    /// <summary>
    /// Per-test optimistic concurrency. A short UPDLOCK serializes writers of one
    /// test request. Barcode-level locking is intentionally not used.
    /// </summary>
    public static class ResultReviewConcurrency
    {
        public const string StaleMessage =
            "The test result has been modified by another user. Please refresh and review the latest result.";

        public const string ProcessedMessage =
            "This test has already been processed or is no longer eligible for this action.";

        public static ResultReviewLock Begin(GenericUnitOfWork unitOfWork, IEnumerable<long> testRequestIds)
        {
            var ids = (testRequestIds ?? Enumerable.Empty<long>())
                .Where(id => id > 0)
                .Distinct()
                .OrderBy(id => id)
                .ToList();

            if (unitOfWork == null || unitOfWork.Context == null || ids.Count == 0)
            {
                return ResultReviewLock.NoOp();
            }

            var database = unitOfWork.Context.Database;
            DbContextTransaction owned = null;
            if (database.CurrentTransaction == null)
            {
                owned = database.BeginTransaction();
            }

            try
            {
                foreach (var id in ids)
                {
                    database.SqlQuery<long>(
                        "SELECT Id FROM dbo.TestRequestDetails WITH (UPDLOCK, ROWLOCK) WHERE Id = {0}",
                        id).ToList();
                }

                return new ResultReviewLock(owned);
            }
            catch
            {
                if (owned != null)
                {
                    try { owned.Rollback(); } catch { }
                    owned.Dispose();
                }

                throw;
            }
        }

        public static void ReloadTracked(GenericUnitOfWork unitOfWork)
        {
            if (unitOfWork == null || unitOfWork.Context == null)
            {
                return;
            }

            foreach (var entry in unitOfWork.Context.ChangeTracker.Entries().ToList())
            {
                if (entry.State == EntityState.Detached || entry.State == EntityState.Added)
                {
                    continue;
                }

                entry.Reload();
            }
        }

        public static bool IsEligibleForAction(string stage, ReportStatusType current, ReportStatusType requested)
        {
            if (requested == ReportStatusType.TechnicianApproved)
            {
                return current == ReportStatusType.ReportGenerated
                    || current == ReportStatusType.SentToEquipment;
            }

            if (requested == ReportStatusType.TechnicianRejected)
            {
                return current == ReportStatusType.ReportGenerated
                    || current == ReportStatusType.SentToEquipment
                    || current == ReportStatusType.TechnicianApproved;
            }

            if (requested == ReportStatusType.DoctorApproved || requested == ReportStatusType.DoctorRejected)
            {
                return current == ReportStatusType.TechnicianApproved;
            }

            if (string.Equals(stage, "Doctor", StringComparison.OrdinalIgnoreCase))
            {
                return current == ReportStatusType.TechnicianApproved;
            }

            return current == ReportStatusType.ReportGenerated
                || current == ReportStatusType.SentToEquipment;
        }

        public static bool IsConcurrencyMessage(string message)
        {
            return string.Equals(message, StaleMessage, StringComparison.Ordinal)
                || string.Equals(message, ProcessedMessage, StringComparison.Ordinal);
        }
    }

    public sealed class ResultReviewLock : IDisposable
    {
        private readonly DbContextTransaction owned;
        private bool committed;
        private bool disposed;

        internal ResultReviewLock(DbContextTransaction owned)
        {
            this.owned = owned;
        }

        public static ResultReviewLock NoOp()
        {
            return new ResultReviewLock(null);
        }

        public void Commit()
        {
            if (owned != null && !committed)
            {
                owned.Commit();
                committed = true;
            }
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            if (owned != null)
            {
                if (!committed)
                {
                    try { owned.Rollback(); } catch { }
                }

                owned.Dispose();
            }
        }
    }
}
