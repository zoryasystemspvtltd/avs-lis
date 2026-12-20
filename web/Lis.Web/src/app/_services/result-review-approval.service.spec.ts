import { ResultReviewApprovalService } from './result-review-approval.service';

describe('ResultReviewApprovalService', () => {
  it('UI-003 requests the pending barcode list for the selected stage', () => {
    const calls: any[] = [];
    const http: any = {
      get: (url: string, options: any) => {
        calls.push({ url, options });
        return {};
      }
    };
    const service = new ResultReviewApprovalService(http);
    service.getPending('Technician', 'BRD1');
    expect(calls[0].url).toContain('/api/ResultReview/pending');
    expect(calls[0].options.params.get('stage')).toBe('Technician');
    expect(calls[0].options.params.get('search')).toBe('BRD1');
  });

  it('does not expose a bulk rejection call', () => {
    expect((ResultReviewApprovalService.prototype as any).rejectBulk).toBeUndefined();
    expect((ResultReviewApprovalService.prototype as any).approveBulk).toBeDefined();
  });
});
