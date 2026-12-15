import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { SubmitFeedback } from './submit-feedback';

describe('SubmitFeedback', () => {
  function setup() {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const fixture = TestBed.createComponent(SubmitFeedback);
    const httpMock = TestBed.inject(HttpTestingController);
    httpMock.expectOne('/api/stores').flush([{ id: 's1', code: 'S1', name: 'Store', city: 'Pune' }]);
    httpMock.expectOne('/api/lookups').flush({ categories: [], channels: [], sentiments: [] });
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    const component = fixture.componentInstance as any;
    return { fixture, component, httpMock };
  }

  it('requires a meaningful comment for low ratings', () => {
    const { component } = setup();
    const form = component.form;

    form.patchValue({ storeId: 's1', rating: 2, comment: 'bad' });
    expect(form.controls.comment.hasError('minlength')).toBe(true);

    form.patchValue({ rating: 4 });
    expect(form.controls.comment.valid).toBe(true);
  });

  it('submits the form and shows the result', () => {
    const { component, httpMock } = setup();
    component.form.patchValue({ storeId: 's1', rating: 5, comment: '  Great staff  ' });

    component.submit();

    const request = httpMock.expectOne('/api/feedback');
    expect(request.request.body.comment).toBe('Great staff');
    request.flush({ id: 'f1', storeName: 'Store', rating: 5, category: 'StaffBehaviour', sentiment: 'Positive' });
    expect(component.submitted()?.id).toBe('f1');
  });

  it('does not submit an invalid form', () => {
    const { component, httpMock } = setup();
    component.submit();
    httpMock.expectNone('/api/feedback');
    expect(component.form.touched).toBe(true);
  });
});
