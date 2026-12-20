import { Component, OnInit } from '@angular/core';
import { ResultReviewApprovalService } from '../../../_services/result-review-approval.service';
import { AlertService } from '../../../_services/alert.service';
import { extractApiError } from '../../../_helpers/api-error';

const ANALYZER_DISCREPANCY_TEXT = 'Analyzer value differs from calculated value. Please review.';

@Component({
  selector: 'app-result-review-approval',
  templateUrl: './result-review-approval.component.html',
  styleUrls: ['./result-review-approval.component.css']
})
export class ResultReviewApprovalComponent implements OnInit {
  readonly discrepancyText = ANALYZER_DISCREPANCY_TEXT;

  context: any = null;
  stage = '';
  search = '';
  barcodes: any[] = [];
  pendingCount = 0;
  selected: { [sampleNo: string]: boolean } = {};
  activeSampleNo = '';
  detail: any = null;
  rejectTestRequestId: number = null;
  loading = false;
  acting = false;
  loadError = '';
  unsaved = false;
  pendingSwitchSampleNo: string = null;
  showUnsavedPrompt = false;
  private detailSeq = 0;
  private previewTimer: any;
  private previewSeq = 0;
  private originalValues: { [key: string]: string } = {};

  constructor(
    private reviewService: ResultReviewApprovalService,
    private alertService: AlertService) { }

  ngOnInit(): void {
    this.loading = true;
    this.reviewService.getContext().subscribe(
      context => {
        this.context = context;
        this.stage = context.defaultStage || '';
        this.loading = false;
        if (!this.stage) {
          this.loadError = 'No technician or doctor approval authority is assigned.';
          return;
        }
        this.refreshPending();
      },
      err => {
        this.loading = false;
        this.loadError = extractApiError(err, 'Unable to open Result Review & Approval.');
      }
    );
  }

  get isTechnicianMode(): boolean {
    return this.stage === 'Technician';
  }

  get isDoctorMode(): boolean {
    return this.stage === 'Doctor';
  }

  get selectedCount(): number {
    return this.barcodes.filter(b => this.selected[b.sampleNo]).length;
  }

  get selectedSampleNos(): string[] {
    return this.barcodes.filter(b => this.selected[b.sampleNo]).map(b => b.sampleNo);
  }

  changeStage(stage: string): void {
    if (!stage || stage === this.stage) {
      return;
    }
    if (this.unsaved) {
      this.alertService.error('Save or discard unsaved corrections before changing approval mode.');
      return;
    }
    this.stage = stage;
    this.clearSelection();
    this.activeSampleNo = '';
    this.detail = null;
    this.refreshPending();
  }

  refreshPending(): void {
    if (!this.stage) {
      return;
    }
    this.loading = true;
    this.reviewService.getPending(this.stage, this.search).subscribe(
      result => {
        this.barcodes = result.barcodes || [];
        this.pendingCount = result.pendingCount || 0;
        const visible = {};
        this.barcodes.forEach(b => {
          if (this.selected[b.sampleNo]) {
            visible[b.sampleNo] = true;
          }
        });
        this.selected = visible;
        this.loading = false;
        if (this.activeSampleNo && !this.barcodes.some(b => b.sampleNo === this.activeSampleNo)) {
          this.activeSampleNo = '';
          this.detail = null;
        }
      },
      err => {
        this.loading = false;
        this.loadError = extractApiError(err, 'Unable to load pending barcodes.');
        this.alertService.error(this.loadError);
      }
    );
  }

  openBarcode(sampleNo: string): void {
    if (!sampleNo || sampleNo === this.activeSampleNo) {
      return;
    }
    if (this.unsaved) {
      this.pendingSwitchSampleNo = sampleNo;
      this.showUnsavedPrompt = true;
      return;
    }
    this.loadBarcode(sampleNo);
  }

  confirmSaveAndSwitch(): void {
    this.showUnsavedPrompt = false;
    this.save(() => {
      if (this.pendingSwitchSampleNo) {
        this.loadBarcode(this.pendingSwitchSampleNo);
        this.pendingSwitchSampleNo = null;
      }
    });
  }

  confirmDiscardAndSwitch(): void {
    this.showUnsavedPrompt = false;
    this.unsaved = false;
    if (this.pendingSwitchSampleNo) {
      this.loadBarcode(this.pendingSwitchSampleNo);
      this.pendingSwitchSampleNo = null;
    }
  }

  cancelSwitch(): void {
    this.showUnsavedPrompt = false;
    this.pendingSwitchSampleNo = null;
  }

  toggleBarcode(sampleNo: string, checked: boolean): void {
    this.selected[sampleNo] = checked;
  }

  toggleSelectAll(checked: boolean): void {
    this.barcodes.forEach(b => this.selected[b.sampleNo] = checked);
  }

  onBarcodeCheck(sampleNo: string, event: any): void {
    this.toggleBarcode(sampleNo, !!(event && event.target && event.target.checked));
  }

  onSelectAllChange(event: any): void {
    this.toggleSelectAll(!!(event && event.target && event.target.checked));
  }

  isParameterReadonly(param: any): boolean {
    return ResultReviewApprovalComponent.isParameterReadonly(this.isDoctorMode, param);
  }

  static isParameterReadonly(doctorMode: boolean, param: any): boolean {
    return doctorMode || !param || param.isCalculated === true || param.isEditable === false;
  }

  static showDiscrepancy(param: any): boolean {
    return !!param && param.hasDiscrepancy === true;
  }

  showDiscrepancy(param: any): boolean {
    return ResultReviewApprovalComponent.showDiscrepancy(param);
  }

  onValueChange(test: any): void {
    if (!this.isTechnicianMode) {
      return;
    }
    this.unsaved = this.hasUnsavedChanges();
    this.schedulePreview(test);
  }

  save(afterSave?: () => void): void {
    if (!this.isTechnicianMode || !this.detail || this.acting) {
      return;
    }
    this.acting = true;
    const request = {
      stage: this.stage,
      sampleNo: this.detail.sampleNo,
      fingerprint: this.detail.fingerprint,
      tests: (this.detail.tests || []).map((test: any) => ({
        testRequestId: test.testRequestId,
        testResultId: test.testResultId,
        expectedFingerprint: test.fingerprint,
        parameters: (test.parameters || [])
          .filter((p: any) => !p.isCalculated)
          .map((p: any) => ({
            detailId: p.detailId || 0,
            parameterCode: p.parameterCode,
            resultValue: p.resultValue,
            remark: p.remark || ''
          }))
      }))
    };
    this.reviewService.save(request).subscribe(
      result => {
        this.acting = false;
        this.unsaved = false;
        this.alertService.success(result.message || 'Results saved.');
        this.loadBarcode(this.detail.sampleNo);
        if (afterSave) {
          afterSave();
        }
      },
      err => {
        this.acting = false;
        this.alertService.error(extractApiError(err, 'Unable to save results.'));
      }
    );
  }

  approve(): void {
    if (!this.detail || this.acting) {
      return;
    }
    if (this.unsaved) {
      this.alertService.error('Save corrections before approving this barcode.');
      return;
    }
    this.acting = true;
    this.reviewService.approve({
      stage: this.stage,
      sampleNo: this.detail.sampleNo,
      fingerprint: this.detail.fingerprint,
      testFingerprints: (this.detail.tests || []).map((test: any) => ({
        testRequestId: test.testRequestId,
        fingerprint: test.fingerprint
      })),
      note: ''
    }).subscribe(
      result => {
        this.acting = false;
        this.alertService.success(result.message || 'Approval recorded.');
        this.selected[this.detail.sampleNo] = false;
        this.detail = null;
        this.activeSampleNo = '';
        this.refreshPending();
      },
      err => {
        this.acting = false;
        this.alertService.error(extractApiError(err, 'Unable to approve barcode.'));
      }
    );
  }

  reject(): void {
    if (!this.detail || this.acting || !this.rejectTestRequestId) {
      return;
    }
    this.acting = true;
    const selected = (this.detail.tests || []).find((test: any) => test.testRequestId === this.rejectTestRequestId);
    this.reviewService.reject({
      stage: this.stage,
      sampleNo: this.detail.sampleNo,
      testRequestId: this.rejectTestRequestId,
      fingerprint: selected ? selected.fingerprint : this.detail.fingerprint,
      note: ''
    }).subscribe(
      () => {
        this.acting = false;
        this.alertService.success('Rejection recorded.');
        this.detail = null;
        this.activeSampleNo = '';
        this.refreshPending();
      },
      err => {
        this.acting = false;
        this.alertService.error(extractApiError(err, 'Unable to reject the selected test.'));
      }
    );
  }

  approveSelected(): void {
    if (this.acting) {
      return;
    }
    if (this.unsaved) {
      this.alertService.error('Save or discard unsaved corrections before bulk approval.');
      return;
    }
    const sampleNos = this.selectedSampleNos;
    if (!sampleNos.length) {
      this.alertService.error('Select at least one barcode.');
      return;
    }
    if (!window.confirm('Approve ' + sampleNos.length + ' selected barcode(s)?')) {
      return;
    }
    this.acting = true;
    const fingerprints = [];
    if (this.detail && this.detail.sampleNo && sampleNos.indexOf(this.detail.sampleNo) >= 0) {
      fingerprints.push({
        sampleNo: this.detail.sampleNo,
        fingerprint: this.detail.fingerprint,
        testFingerprints: (this.detail.tests || []).map((test: any) => ({
          testRequestId: test.testRequestId,
          fingerprint: test.fingerprint
        }))
      });
    }
    this.reviewService.approveBulk({
      stage: this.stage,
      sampleNos: sampleNos,
      fingerprints: fingerprints,
      note: ''
    }).subscribe(
      result => {
        this.acting = false;
        (result.barcodes || []).forEach((row: any) => {
          if (row.outcome === 'Approved') {
            this.selected[row.sampleNo] = false;
          }
        });
        if (result.partialSuccess || result.failedCount || result.skippedCount) {
          this.alertService.error(
            'Approved ' + result.successCount + ' of ' + result.requestedCount +
            ' barcode(s). Failed: ' + result.failedCount + '. Skipped: ' + result.skippedCount + '.'
          );
        } else {
          this.alertService.success('Approved ' + result.successCount + ' barcode(s).');
        }
        this.detail = null;
        this.activeSampleNo = '';
        this.refreshPending();
      },
      err => {
        this.acting = false;
        this.alertService.error(extractApiError(err, 'Unable to approve the selected barcodes.'));
      }
    );
  }

  private loadBarcode(sampleNo: string): void {
    const seq = ++this.detailSeq;
    this.activeSampleNo = sampleNo;
    this.loadError = '';
    this.reviewService.getBarcode(this.stage, sampleNo).subscribe(
      detail => {
        if (seq !== this.detailSeq) {
          return;
        }
        this.detail = detail;
        this.rejectTestRequestId = detail.tests && detail.tests.length ? detail.tests[0].testRequestId : null;
        this.captureOriginalValues();
        this.unsaved = false;
      },
      err => {
        if (seq !== this.detailSeq) {
          return;
        }
        this.detail = null;
        this.loadError = extractApiError(err, 'Unable to load barcode details.');
        this.alertService.error(this.loadError);
      }
    );
  }

  private schedulePreview(test: any): void {
    if (!this.isTechnicianMode || !test) {
      return;
    }
    if (this.previewTimer) {
      clearTimeout(this.previewTimer);
    }
    this.previewTimer = setTimeout(() => this.preview(test), 300);
  }

  private preview(test: any): void {
    const seq = ++this.previewSeq;
    const sampleNo = this.activeSampleNo;
    this.reviewService.preview(this.stage, sampleNo, {
      testRequestId: test.testRequestId,
      testResultId: test.testResultId,
      parameters: (test.parameters || [])
        .filter((p: any) => !p.isCalculated)
        .map((p: any) => ({
          detailId: p.detailId || 0,
          parameterCode: p.parameterCode,
          resultValue: p.resultValue
        }))
    }).subscribe(
      result => {
        if (seq !== this.previewSeq || sampleNo !== this.activeSampleNo || !this.detail) {
          return;
        }
        const current = (this.detail.tests || []).find((t: any) => t.testRequestId === test.testRequestId);
        if (!current) {
          return;
        }
        (result.parameters || []).forEach((match: any) => {
          const param = (current.parameters || []).find((p: any) =>
            (match.detailId && p.detailId === match.detailId) || p.parameterCode === match.parameterCode);
          if (!param || !param.isCalculated) {
            if (param) {
              param.flag = match.flag;
              param.isAbnormal = match.isAbnormal;
            }
            return;
          }
          param.resultValue = match.resultValue;
          param.calculatedValue = match.calculatedValue;
          param.flag = match.flag;
          param.isAbnormal = match.isAbnormal;
          param.hasDiscrepancy = match.hasDiscrepancy;
          param.calculationMessage = match.calculationMessage;
          param.resultOrigin = match.resultOrigin;
        });
      },
      () => { }
    );
  }

  private captureOriginalValues(): void {
    this.originalValues = {};
    ((this.detail && this.detail.tests) || []).forEach((test: any) => {
      (test.parameters || []).forEach((param: any) => {
        this.originalValues[test.testRequestId + ':' + param.detailId] = param.resultValue || '';
      });
    });
  }

  private hasUnsavedChanges(): boolean {
    return ((this.detail && this.detail.tests) || []).some((test: any) =>
      (test.parameters || []).some((param: any) =>
        !param.isCalculated &&
        (this.originalValues[test.testRequestId + ':' + param.detailId] || '') !== (param.resultValue || '')));
  }

  private clearSelection(): void {
    this.selected = {};
  }
}
