import { HttpHeaders, HttpResponse } from '@angular/common/http';
import { NativeDownloadDeps, triggerDownload } from './trigger-download';

function fakeResponse(fileName: string): HttpResponse<Blob> {
  return new HttpResponse({
    body: new Blob(['%PDF-1.4 fake pdf bytes'], { type: 'application/pdf' }),
    headers: new HttpHeaders({ 'Content-Disposition': `attachment; filename="${fileName}"` }),
    status: 200,
  });
}

describe('triggerDownload', () => {
  it('on the web, saves the file via a synthetic anchor click (the existing, already-working browser path)', () => {
    const deps: NativeDownloadDeps = {
      isNativePlatform: () => false,
      writeFile: jasmine.createSpy('writeFile'),
      share: jasmine.createSpy('share'),
    };
    const clickSpy = spyOn(HTMLAnchorElement.prototype, 'click');
    spyOn(window.URL, 'createObjectURL').and.returnValue('blob:fake-url');
    spyOn(window.URL, 'revokeObjectURL');

    triggerDownload(fakeResponse('brochure.pdf'), 'fallback.pdf', deps);

    expect(clickSpy).toHaveBeenCalled();
    expect(deps.writeFile).not.toHaveBeenCalled();
  });

  it('regression: on Android (a native platform), never relies on the anchor download attribute - it silently does nothing there. Writes the real file via Filesystem and opens the native Share sheet instead', async () => {
    const deps: NativeDownloadDeps = {
      isNativePlatform: () => true,
      writeFile: jasmine.createSpy('writeFile').and.resolveTo({ uri: 'file:///cache/brochure.pdf' }),
      share: jasmine.createSpy('share').and.resolveTo({ activityType: undefined }),
    };
    const clickSpy = spyOn(HTMLAnchorElement.prototype, 'click');

    await triggerDownload(fakeResponse('brochure.pdf'), 'fallback.pdf', deps);

    // The broken web-only path must never run on native.
    expect(clickSpy).not.toHaveBeenCalled();

    expect(deps.writeFile).toHaveBeenCalled();
    const writeArgs = (deps.writeFile as jasmine.Spy).calls.mostRecent().args[0];
    expect(writeArgs.path).toBe('brochure.pdf');
    expect(typeof writeArgs.data).toBe('string'); // real base64, not the Blob object itself

    expect(deps.share).toHaveBeenCalledWith(jasmine.objectContaining({ url: 'file:///cache/brochure.pdf' }));
  });

  it('does nothing when the response body is empty - never a broken/zero-byte "download"', async () => {
    const deps: NativeDownloadDeps = {
      isNativePlatform: () => true,
      writeFile: jasmine.createSpy('writeFile'),
      share: jasmine.createSpy('share'),
    };

    await triggerDownload(new HttpResponse<Blob>({ status: 200 }), 'fallback.pdf', deps);

    expect(deps.writeFile).not.toHaveBeenCalled();
  });
});
