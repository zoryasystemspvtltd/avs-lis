import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';

@Injectable({ providedIn: 'root' })
export class ResultReviewApprovalService {
  private baseUrl = `${environment.ApplicationServer}/api/ResultReview`;

  constructor(private http: HttpClient) { }

  getContext(): Observable<any> {
    return this.http.get<any>(`${this.baseUrl}/context`);
  }

  getPending(stage: string, search?: string): Observable<any> {
    let params = new HttpParams().set('stage', stage || '');
    if (search) {
      params = params.set('search', search);
    }
    return this.http.get<any>(`${this.baseUrl}/pending`, { params });
  }

  getBarcode(stage: string, sampleNo: string): Observable<any> {
    const params = new HttpParams()
      .set('stage', stage || '')
      .set('sampleNo', sampleNo || '');
    return this.http.get<any>(`${this.baseUrl}/barcode`, { params });
  }

  save(request: any): Observable<any> {
    return this.http.put<any>(`${this.baseUrl}/results`, request);
  }

  preview(stage: string, sampleNo: string, request: any): Observable<any> {
    const params = new HttpParams()
      .set('stage', stage || '')
      .set('sampleNo', sampleNo || '');
    return this.http.post<any>(`${this.baseUrl}/preview`, request, { params });
  }

  approve(request: any): Observable<any> {
    return this.http.post<any>(`${this.baseUrl}/approve`, request);
  }

  reject(request: any): Observable<any> {
    return this.http.post<any>(`${this.baseUrl}/reject`, request);
  }

  approveBulk(request: any): Observable<any> {
    return this.http.post<any>(`${this.baseUrl}/approve-bulk`, request);
  }
}
