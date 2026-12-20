using LIS.DtoModel.Models.ResultReview;
using LIS.DtoModel.Models.TestResultEdit;

namespace LIS.DtoModel.Interfaces
{
    public interface IResultReviewManager
    {
        ResultReviewContextDto GetContext(ResultReviewActor actor);
        ResultReviewPendingDto GetPending(ResultReviewActor actor, string stage, string search);
        ResultReviewDetailDto GetBarcode(ResultReviewActor actor, string stage, string sampleNo);
        TestResultEditSaveResult Save(ResultReviewActor actor, ResultReviewSaveRequest request);
        TestResultEditPreviewResult Preview(ResultReviewActor actor, string stage, string sampleNo, TestResultEditPreviewRequest request);
        ResultReviewOperationResult Approve(ResultReviewActor actor, ResultReviewApproveRequest request);
        ResultReviewOperationResult Reject(ResultReviewActor actor, ResultReviewRejectRequest request);
        ResultReviewBulkResult ApproveBulk(ResultReviewActor actor, ResultReviewBulkApproveRequest request);
    }
}
