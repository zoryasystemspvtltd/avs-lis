import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';

@Injectable({ providedIn: 'root' })
export class CalculatedFormulaService {
  private baseUrl = `${environment.ApplicationServer}/api/CalculatedFormula`;

  constructor(private http: HttpClient) { }

  list(search?: string): Observable<any[]> {
    const query = search ? `?search=${encodeURIComponent(search)}` : '';
    return this.http.get<any[]>(`${this.baseUrl}${query}`);
  }

  get(id: number): Observable<any> {
    return this.http.get<any>(`${this.baseUrl}/${id}`);
  }

  parameters(): Observable<any[]> {
    return this.http.get<any[]>(`${this.baseUrl}/parameters`);
  }

  options(outputParameterId: number, includeVersionId?: number): Observable<any[]> {
    let url = `${this.baseUrl}/options?outputParameterId=${outputParameterId}`;
    if (includeVersionId) {
      url += `&includeVersionId=${includeVersionId}`;
    }
    return this.http.get<any[]>(url);
  }

  create(request: any): Observable<any> {
    return this.http.post<any>(this.baseUrl, request);
  }

  revise(id: number, request: any): Observable<any> {
    return this.http.post<any>(`${this.baseUrl}/${id}/revise`, request);
  }

  retire(id: number): Observable<any> {
    return this.http.post<any>(`${this.baseUrl}/${id}/retire`, {});
  }

  retireVersion(versionId: number): Observable<any> {
    return this.http.post<any>(`${this.baseUrl}/versions/${versionId}/retire`, {});
  }

  preview(request: any): Observable<any> {
    return this.http.post<any>(`${this.baseUrl}/preview`, request);
  }
}
