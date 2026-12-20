import { ResultReviewApprovalComponent } from './result-review-approval.component';

describe('ResultReviewApprovalComponent', () => {
  it('UI-011 doctor mode keeps measured parameters read-only', () => {
    expect(ResultReviewApprovalComponent.isParameterReadonly(true, { isCalculated: false, isEditable: true })).toBe(true);
  });

  it('UI-012 calculated parameters stay read-only in technician mode', () => {
    expect(ResultReviewApprovalComponent.isParameterReadonly(false, { isCalculated: true, isEditable: true })).toBe(true);
  });

  it('UI-010 technician measured parameters remain editable when permitted', () => {
    expect(ResultReviewApprovalComponent.isParameterReadonly(false, { isCalculated: false, isEditable: true })).toBe(false);
  });

  it('UI-014 analyzer discrepancy indicator is preserved', () => {
    expect(ResultReviewApprovalComponent.showDiscrepancy({ hasDiscrepancy: true })).toBe(true);
    expect(ResultReviewApprovalComponent.showDiscrepancy({ hasDiscrepancy: false })).toBe(false);
  });

  it('UI-004 and UI-007 keep checkbox selection independent of the active barcode', () => {
    const component = createComponent();
    component.barcodes = [{ sampleNo: 'BRD1' }, { sampleNo: 'BRD2' }];
    component.toggleBarcode('BRD1', true);
    component.activeSampleNo = 'BRD2';
    expect(component.selected['BRD1']).toBe(true);
    expect(component.activeSampleNo).toBe('BRD2');
    expect(component.selectedCount).toBe(1);
  });

  it('UI-006 select all applies only to the displayed barcodes', () => {
    const component = createComponent();
    component.barcodes = [{ sampleNo: 'BRD1' }, { sampleNo: 'BRD2' }];
    component.toggleSelectAll(true);
    expect(component.selectedCount).toBe(2);
    component.toggleSelectAll(false);
    expect(component.selectedCount).toBe(0);
  });

  it('UI-017 doctor mode is identified from stage', () => {
    const component = createComponent();
    component.stage = 'Doctor';
    expect(component.isDoctorMode).toBe(true);
    expect(component.isTechnicianMode).toBe(false);
  });

  it('UI-021 selected barcodes are the bulk approval targets only', () => {
    const component = createComponent();
    component.barcodes = [{ sampleNo: 'BRD1' }, { sampleNo: 'BRD2' }];
    component.toggleBarcode('BRD2', true);
    expect(component.selectedSampleNos).toEqual(['BRD2']);
  });

  it('CON-UI approve sends per-test fingerprints', () => {
    const posted: any[] = [];
    const alerts: string[] = [];
    const component = createComponent(alerts, posted);
    component.stage = 'Technician';
    component.detail = {
      sampleNo: 'BRD1',
      fingerprint: 'ABC',
      tests: [{ testRequestId: 11, fingerprint: 'T11' }]
    };
    component.approve();
    expect(posted[0].testFingerprints[0].fingerprint).toBe('T11');
  });

  it('UI-023 approval is blocked while corrections are unsaved', () => {
    const alerts: string[] = [];
    const component = createComponent(alerts);
    component.detail = { sampleNo: 'BRD1', fingerprint: 'ABC' };
    component.unsaved = true;
    component.approve();
    expect(alerts[0]).toContain('Save corrections');
  });

  function createComponent(alerts: string[] = [], posted: any[] = []): ResultReviewApprovalComponent {
    const alertService: any = {
      error: (message: string) => alerts.push(message),
      success: () => { }
    };
    const reviewService: any = {
      approve: (request: any) => {
        posted.push(request);
        return { subscribe: () => { } };
      }
    };
    return new ResultReviewApprovalComponent(reviewService, alertService);
  }
});
