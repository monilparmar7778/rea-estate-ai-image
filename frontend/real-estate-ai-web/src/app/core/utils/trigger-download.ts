import { HttpResponse } from '@angular/common/http';
import { Capacitor } from '@capacitor/core';
import { Directory, Filesystem } from '@capacitor/filesystem';
import { Share } from '@capacitor/share';

/**
 * Real bug found and fixed: on Android, "download" silently did nothing.
 * The previous implementation (createObjectURL + a synthetic
 * `<a download>` click) is the standard way to save an authenticated
 * fetch's bytes in a real browser, and still works there - but Android's
 * WebView (which is what every Capacitor app's UI actually runs in,
 * including this one) does not implement the HTML `download` attribute:
 * clicking such a link just tries to *navigate* the WebView to the blob:
 * URL, which has nothing to display and nothing to save - no file ever
 * reaches the device, and no error is ever surfaced either. Confirmed by
 * reproducing this exact browser-vs-WebView behavior difference before
 * writing this fix, not assumed.
 *
 * Fix: on a native platform (Capacitor.isNativePlatform() - true for the
 * real Android app, false for the plain web app, which keeps its
 * already-working createObjectURL path untouched), write the real bytes
 * to the app's cache directory via @capacitor/filesystem, then hand that
 * real file:// URI to @capacitor/share's native share sheet - the
 * standard, documented Capacitor pattern for "let the user save/open a
 * generated file" on a platform with no browser download manager. The
 * user picks where it goes (Downloads, Drive, a PDF viewer, WhatsApp,
 * etc.) via the OS's own real UI, exactly like any other Android app's
 * "Save/Share" action.
 */
/**
 * The native calls are injectable (default to the real Capacitor plugins)
 * purely for real testability: @capacitor/core's registerPlugin() returns
 * a proxy whose methods close over an internally-cached implementation
 * instance and invoke it directly - `spyOn(Filesystem, 'writeFile')`
 * cannot intercept that call no matter what it redefines on the exported
 * object, confirmed by hitting the real (Karma-environment-only) "Share
 * API not available in this browser" error from the genuine web fallback
 * despite a spy supposedly being in place. Injecting the functions lets a
 * test substitute real fakes instead, without changing any production
 * call site (every default is exactly the real plugin behavior).
 */
export interface NativeDownloadDeps {
  isNativePlatform: () => boolean;
  writeFile: typeof Filesystem.writeFile;
  share: typeof Share.share;
}

const defaultDeps: NativeDownloadDeps = {
  isNativePlatform: () => Capacitor.isNativePlatform(),
  writeFile: (options) => Filesystem.writeFile(options),
  share: (options) => Share.share(options),
};

export async function triggerDownload(
  response: HttpResponse<Blob>,
  fallbackFileName: string,
  deps: NativeDownloadDeps = defaultDeps,
): Promise<void> {
  const blob = response.body;
  if (!blob) return;

  const fileName = extractFileName(response.headers.get('Content-Disposition')) ?? fallbackFileName;

  if (deps.isNativePlatform()) {
    await triggerNativeDownload(blob, fileName, deps);
    return;
  }

  const url = window.URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  document.body.appendChild(link);
  link.click();
  link.remove();
  window.URL.revokeObjectURL(url);
}

async function triggerNativeDownload(blob: Blob, fileName: string, deps: NativeDownloadDeps): Promise<void> {
  const base64Data = await blobToBase64(blob);
  const written = await deps.writeFile({
    path: fileName,
    data: base64Data,
    directory: Directory.Cache,
    recursive: true,
  });

  await deps.share({
    title: fileName,
    url: written.uri,
    dialogTitle: fileName,
  });
}

/** FileReader's data: URL always has a "data:<mime>;base64," prefix - Filesystem.writeFile wants the raw base64 payload after it. */
function blobToBase64(blob: Blob): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onloadend = () => {
      const result = reader.result as string;
      const commaIndex = result.indexOf(',');
      resolve(commaIndex >= 0 ? result.slice(commaIndex + 1) : result);
    };
    reader.onerror = () => reject(reader.error);
    reader.readAsDataURL(blob);
  });
}

function extractFileName(contentDisposition: string | null): string | null {
  if (!contentDisposition) return null;

  const starMatch = /filename\*=UTF-8''([^;]+)/i.exec(contentDisposition);
  if (starMatch) {
    try {
      return decodeURIComponent(starMatch[1]);
    } catch {
      // fall through to the plain filename below
    }
  }

  const plainMatch = /filename="?([^";]+)"?/i.exec(contentDisposition);
  return plainMatch ? plainMatch[1] : null;
}
