# Performance (Phase 31)

Database-level optimization (fixing real N+1/over-fetching queries) was
Phase 25's work - see [DATABASE.md](DATABASE.md#database-optimization-phase-25).
Phase 31 covers the response/transport and frontend-asset-loading layer.

## Response compression

`AddResponseCompression`/`UseResponseCompression` (Brotli preferred,
Gzip fallback, `EnableForHttps = true`) compress every JSON API response
and served static file - real bandwidth savings for this product's real
usage pattern (agents on Indian mobile data, not always on fast/unmetered
connections). `EnableForHttps` is safe here: this API has no
secret-value-reflected-into-response pattern anywhere in its actual
responses (the classic BREACH-attack precondition - an attacker-
controlled value and a secret token compressed together in the same
HTTPS response), so there's no compression-oracle risk to guard against.

Verified end-to-end, not just "the middleware is registered":
`PerformanceTests.Response_WhenTheClientAcceptsGzip_IsActuallyCompressed_AndDecompressesBackToTheRealContent`
explicitly requests gzip (the test client's handler has automatic
decompression off by default, so the raw compressed bytes are what
actually arrive), asserts the real `Content-Encoding: gzip` header, and
decompresses the body by hand to confirm the real sitemap content
survives the round trip.

## Long-lived caching for immutable uploaded files

`/uploads/*` (`LocalFileStorageService`-backed, `Storage:Provider=Local`)
now serves every file with `Cache-Control: public, max-age=31536000,
immutable`. This is correct, not just convenient: every stored file's
name is a server-generated GUID that's never reused or overwritten in
place - a re-enhanced photo gets a brand-new `ProcessedStorageKey` rather
than replacing the bytes at the old one (see [STORAGE.md](STORAGE.md)) -
so a given URL's content genuinely never changes once published. A
browser (or CDN, once S3/CloudFront is the real production storage
provider) can cache it forever without ever risking stale content.

Verified by `PerformanceTests.UploadedFile_IsServedWithARealLongLivedImmutableCacheHeader` -
uploads a real photo, fetches it back the way a browser actually would
(through its own served URL, not an authenticated API route), and
asserts the real header values.

## Frontend: lazy-loaded images

`loading="lazy"` added to every `<img>` that isn't the single largest,
above-the-fold image on its page (a real distinction, not applied
blanket): property list card thumbnails, the property detail page's
photo-manager grid, the public property page's thumbnail strip, and
carousel slide previews on the Marketing Kit page. Deliberately **not**
applied to the public property page's main hero photo (Property Landing
Page's Largest Contentful Paint element - lazy-loading it would delay
the page's own most important paint, actively hurting the metric it's
supposed to help) or the Marketing Kit page's single poster preview (one
image, already visible the moment its section renders - nothing to defer).

Every existing lazy-loaded Angular route already produces its own
separate JS chunk (confirmed in the production build output - `ng build`
already code-splits per lazy route without any additional configuration
needed here), so route-level code-splitting was already real before this
phase; this phase's frontend work is specifically the image-loading
strategy.
