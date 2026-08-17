import { HttpResponse } from '@angular/common/http';

/**
 * Phase 19: saves a Blob response from a controlled download endpoint to
 * the browser's real Downloads flow - createObjectURL + a programmatic
 * anchor click, the standard way to save an authenticated fetch's bytes
 * (a plain <a href> can't be used for these endpoints; see ApiService.getBlob).
 * Prefers the server's real Content-Disposition filename; falls back to
 * fallbackFileName only if that header is somehow missing.
 */
export function triggerDownload(response: HttpResponse<Blob>, fallbackFileName: string): void {
  const blob = response.body;
  if (!blob) return;

  const fileName = extractFileName(response.headers.get('Content-Disposition')) ?? fallbackFileName;

  const url = window.URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  document.body.appendChild(link);
  link.click();
  link.remove();
  window.URL.revokeObjectURL(url);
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
