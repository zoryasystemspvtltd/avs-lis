import { Component, OnInit } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { AlertService } from '../../_services';
import { CalculatedFormulaService } from '../../_services/calculated-formula.service';
import { extractApiError } from '../../_helpers/api-error';

interface FormulaTerm {
  kind: string;
  parameterId?: number;
  text?: string;
}

@Component({
  selector: 'app-calculated-formulas',
  templateUrl: './calculated-formulas.component.html'
})
export class CalculatedFormulasComponent implements OnInit {
  mode: 'list' | 'create' | 'view' | 'revise' = 'list';
  loading = false;
  search = '';
  formulas: any[] = [];
  filtered: any[] = [];
  parameters: any[] = [];
  detail: any = null;
  name = '';
  outputParameterId: number = null;
  decimalPlaces = 2;
  roundingMode = 'AwayFromZero';
  terms: FormulaTerm[] = [];
  selectedIndex: number = null;
  pendingParameterId: number = null;
  pendingNumber = '';
  samples: { parameterId: number, name: string, value: string }[] = [];
  preview: any = null;
  readonly roundingModes = [
    { value: 'AwayFromZero', label: 'Away from zero' },
    { value: 'ToEven', label: 'To even' },
    { value: 'TowardZero', label: 'Toward zero' },
    { value: 'TowardPositive', label: 'Toward positive' },
    { value: 'TowardNegative', label: 'Toward negative' }
  ];

  constructor(
    private route: ActivatedRoute,
    private router: Router,
    private formulasApi: CalculatedFormulaService,
    private alertService: AlertService) { }

  ngOnInit() {
    const parts = this.route.snapshot.url.map(s => s.path);
    const id = +(this.route.snapshot.params['id'] || 0);
    if (parts.indexOf('create') >= 0) {
      this.mode = 'create';
    } else if (parts.indexOf('revise') >= 0) {
      this.mode = 'revise';
    } else if (id) {
      this.mode = 'view';
    }
    if (this.mode === 'list') {
      this.loadList();
    } else {
      this.loadParameters(id);
    }
  }

  loadList() {
    this.loading = true;
    this.formulasApi.list().subscribe(
      rows => {
        this.formulas = rows || [];
        this.applyFilter();
        this.loading = false;
      },
      err => {
        this.loading = false;
        this.alertService.error(extractApiError(err, 'The formula list could not be loaded.'));
      });
  }

  applyFilter() {
    const query = (this.search || '').trim().toLowerCase();
    this.filtered = (this.formulas || []).filter(row => {
      if (!query) {
        return true;
      }
      const text = [row.name, row.outputParameterName, row.versionNumber, row.status, row.readableExpression]
        .join(' ')
        .toLowerCase();
      return text.indexOf(query) >= 0;
    });
  }

  loadParameters(id: number) {
    this.loading = true;
    this.formulasApi.parameters().subscribe(
      rows => {
        this.parameters = rows || [];
        if (id) {
          this.loadDetail(id);
        } else {
          this.loading = false;
        }
      },
      err => {
        this.loading = false;
        this.alertService.error(extractApiError(err, 'Parameters could not be loaded.'));
      });
  }

  loadDetail(id: number) {
    this.formulasApi.get(id).subscribe(
      detail => {
        this.detail = detail;
        this.name = detail.name;
        this.outputParameterId = detail.outputParameterId;
        const versions = detail.versions || [];
        const latest = versions.length ? versions[versions.length - 1] : null;
        if (this.mode === 'revise' && latest) {
          this.decimalPlaces = latest.displayDecimalPlaces;
          this.roundingMode = latest.roundingMode;
          this.terms = (latest.terms || []).map(term => ({
            kind: term.kind,
            parameterId: term.parameterId,
            text: term.text
          }));
          this.refreshSamples();
        }
        this.loading = false;
      },
      err => {
        this.loading = false;
        this.alertService.error(extractApiError(err, 'The formula could not be opened.'));
      });
  }

  inputChoices() {
    return (this.parameters || []).filter(p => +p.id !== +this.outputParameterId);
  }

  termLabel(term: FormulaTerm): string {
    if (!term) {
      return '';
    }
    if (term.kind === 'Parameter') {
      const match = (this.parameters || []).find(p => +p.id === +term.parameterId);
      return match ? (match.name || match.label) : 'Parameter';
    }
    if (term.kind === 'Number') {
      return term.text || '';
    }
    if (term.kind === 'Operator') {
      return { '+': '+', '-': '−', '*': '×', '/': '÷' }[term.text] || term.text;
    }
    if (term.kind === 'OpenParen') {
      return '(';
    }
    if (term.kind === 'CloseParen') {
      return ')';
    }
    return '';
  }

  readableExpression(): string {
    let text = '';
    this.terms.forEach(term => {
      const label = this.termLabel(term);
      if (!label) {
        return;
      }
      if (text && label !== ')' && text.charAt(text.length - 1) !== '(') {
        text += ' ';
      }
      text += label;
    });
    return text;
  }

  selectTerm(index: number) {
    this.selectedIndex = index;
  }

  onExpressionKey(event: KeyboardEvent) {
    if (event.key === 'ArrowRight') {
      event.preventDefault();
      this.moveSelection(1);
    } else if (event.key === 'ArrowLeft') {
      event.preventDefault();
      this.moveSelection(-1);
    } else if (event.key === 'Delete' || event.key === 'Backspace') {
      event.preventDefault();
      this.removeSelected();
    }
  }

  private moveSelection(step: number) {
    if (!this.terms.length) {
      this.selectedIndex = null;
      return;
    }
    const current = this.selectedIndex == null ? -1 : this.selectedIndex;
    const next = Math.max(0, Math.min(this.terms.length - 1, current + step));
    this.selectedIndex = next;
  }

  addParameter(replace: boolean) {
    if (!this.pendingParameterId) {
      this.alertService.error('Choose a parameter to add.');
      return;
    }
    this.place({ kind: 'Parameter', parameterId: +this.pendingParameterId }, replace);
  }

  addNumber(replace: boolean) {
    const text = (this.pendingNumber || '').trim();
    if (!text) {
      this.alertService.error('Enter a number to add.');
      return;
    }
    this.place({ kind: 'Number', text }, replace);
  }

  addOperator(op: string, replace: boolean) {
    this.place({ kind: 'Operator', text: op }, replace);
  }

  addParen(kind: string, replace: boolean) {
    this.place({ kind }, replace);
  }

  private place(term: FormulaTerm, replace: boolean) {
    if (replace) {
      if (this.selectedIndex == null || !this.terms[this.selectedIndex]) {
        this.alertService.error('Select the term to replace.');
        return;
      }
      this.terms.splice(this.selectedIndex, 1, term);
    } else if (this.selectedIndex == null) {
      this.terms.push(term);
      this.selectedIndex = this.terms.length - 1;
    } else {
      this.terms.splice(this.selectedIndex + 1, 0, term);
      this.selectedIndex = this.selectedIndex + 1;
    }
    this.preview = null;
    this.refreshSamples();
  }

  removeSelected() {
    if (this.selectedIndex == null || !this.terms[this.selectedIndex]) {
      return;
    }
    this.terms.splice(this.selectedIndex, 1);
    if (!this.terms.length) {
      this.selectedIndex = null;
    } else if (this.selectedIndex >= this.terms.length) {
      this.selectedIndex = this.terms.length - 1;
    }
    this.preview = null;
    this.refreshSamples();
  }

  refreshSamples() {
    const ids: number[] = [];
    this.terms.forEach(term => {
      if (term.kind === 'Parameter' && term.parameterId && ids.indexOf(+term.parameterId) < 0) {
        ids.push(+term.parameterId);
      }
    });
    const previous = this.samples || [];
    this.samples = ids.map(id => {
      const existing = previous.find(s => +s.parameterId === id);
      const match = (this.parameters || []).find(p => +p.id === id);
      return {
        parameterId: id,
        name: match ? (match.name || match.label) : 'Parameter',
        value: existing ? existing.value : ''
      };
    });
  }

  onOutputChanged() {
    this.terms = this.terms.filter(term => term.kind !== 'Parameter' || +term.parameterId !== +this.outputParameterId);
    if (this.pendingParameterId && +this.pendingParameterId === +this.outputParameterId) {
      this.pendingParameterId = null;
    }
    this.preview = null;
    this.refreshSamples();
  }

  testCalculation() {
    this.formulasApi.preview(this.requestBody()).subscribe(
      result => {
        this.preview = result;
        if (result && result.success === false) {
          this.alertService.error(result.message || 'The formula could not be calculated.');
        }
      },
      err => this.alertService.error(extractApiError(err, 'The formula could not be calculated.')));
  }

  save() {
    const request = this.requestBody();
    const call = this.mode === 'revise'
      ? this.formulasApi.revise(this.detail.id, request)
      : this.formulasApi.create(request);
    this.loading = true;
    call.subscribe(
      detail => {
        this.loading = false;
        this.alertService.success(this.mode === 'revise' ? 'Formula revision saved.' : 'Formula saved.');
        this.router.navigate(['/calculated-formulas', detail.id]);
      },
      err => {
        this.loading = false;
        this.alertService.error(extractApiError(err, 'The formula could not be saved.'));
      });
  }

  retireFormula() {
    if (!this.detail || !confirm('Retire this formula? Existing mappings can still display it. It will not be offered for new selections.')) {
      return;
    }
    this.formulasApi.retire(this.detail.id).subscribe(
      detail => {
        this.detail = detail;
        this.alertService.success('Formula retired.');
      },
      err => this.alertService.error(extractApiError(err, 'The formula could not be retired.')));
  }

  retireVersion(version: any) {
    if (!confirm('Retire version ' + version.versionNumber + '? Mappings that already use it keep that version.')) {
      return;
    }
    this.formulasApi.retireVersion(version.id).subscribe(
      detail => {
        this.detail = detail;
        this.alertService.success('Formula version retired.');
      },
      err => this.alertService.error(extractApiError(err, 'The formula version could not be retired.')));
  }

  roundingLabel(mode: string): string {
    const match = this.roundingModes.find(item => item.value === mode);
    return match ? match.label : (mode || '');
  }

  private requestBody() {
    return {
      name: this.name,
      outputParameterId: this.outputParameterId,
      displayDecimalPlaces: +this.decimalPlaces,
      roundingMode: this.roundingMode,
      terms: this.terms,
      samples: this.samples.map(sample => ({ parameterId: sample.parameterId, value: sample.value }))
    };
  }
}
