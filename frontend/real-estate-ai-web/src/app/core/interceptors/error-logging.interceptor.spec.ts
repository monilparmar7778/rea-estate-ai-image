import { TestBed } from '@angular/core/testing';
import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { errorLoggingInterceptor } from './error-logging.interceptor';

describe('errorLoggingInterceptor', () => {
  let httpMock: HttpTestingController;
  let http: HttpClient;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(withInterceptors([errorLoggingInterceptor])), provideHttpClientTesting()],
    });
    httpMock = TestBed.inject(HttpTestingController);
    http = TestBed.inject(HttpClient);
    spyOn(console, 'error');
  });

  afterEach(() => httpMock.verify());

  it('logs the real traceId from a 500 response, and never swallows the error', (done) => {
    http.get('/api/whatever').subscribe({
      error: (err) => {
        expect(err.status).toBe(500); // the error still reaches the caller unchanged
        expect(console.error).toHaveBeenCalledWith('Server error (traceId: abc-123) for GET /api/whatever');
        done();
      },
    });

    httpMock.expectOne('/api/whatever').flush({ error: 'An unexpected error occurred.', traceId: 'abc-123' }, { status: 500, statusText: 'Server Error' });
  });

  it('never logs anything for a normal client error (4xx) - only real server-side failures', (done) => {
    http.get('/api/whatever').subscribe({
      error: () => {
        expect(console.error).not.toHaveBeenCalled();
        done();
      },
    });

    httpMock.expectOne('/api/whatever').flush({ error: 'Not found.' }, { status: 404, statusText: 'Not Found' });
  });
});
