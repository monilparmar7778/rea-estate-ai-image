# File Storage

**Status: implemented (Local provider), tested end-to-end.** S3 provider
is implemented for real (not a mock) but unexercised - no AWS account is
available in this dev environment.

## Design

`IFileStorageService` (`SaveAsync`, `DeleteAsync`) with two implementations,
selected via `Storage:Provider` config (`Local` | `S3`):

- `LocalFileStorageService` — dev default. Writes under
  `Storage:LocalBasePath` (`storage/` by default, gitignored), organized
  `{yyyy}/{MM}/{random-guid}.{ext}`. Served back out by `app.UseStaticFiles`
  mapped at `/uploads` (see `Program.cs`), only when `Storage:Provider=Local`.
  A relative `LocalBasePath` is resolved against `IHostEnvironment.ContentRootPath`
  (both for writing *and* for the static-file server that reads it back) -
  **not** the process's current working directory. A real bug, found via
  Phase 11's brochure test (the first test to actually fetch a stored file
  back through `/uploads` and assert on the response, rather than just
  checking the returned URL string): before this fix, `LocalFileStorageService`
  resolved the relative path against CWD, which only happened to match
  `ContentRootPath` when the API was launched with its CWD set to its own
  project directory - true for `dotnet run` from `RealEstateAI.Api/`, false
  for the integration test host (CWD is `RealEstateAI.Tests/bin/.../`), and
  potentially false for other real deployment setups too (e.g. a systemd
  unit or container `ENTRYPOINT` without an explicit `WorkingDirectory`).
  See [AI.md](AI.md)'s "Brochure PDF" for the full account.
- `S3FileStorageService` — production. Requires `Storage:S3Bucket` /
  `Storage:S3Region` and AWS credentials resolved via the default credential
  chain (environment variables, IAM role, etc.) — never hardcoded.

`PropertyImageService` (Infrastructure) is the layer above both providers
that actually handles uploads: it validates, then calls whichever provider
is registered, then writes the `PropertyImage` row. Application code never
talks to `IFileStorageService` directly.

## Upload safety rules (implemented)

- **Real content validation, not just the header.** `FileSignatureValidator`
  checks the actual file bytes (JPEG/PNG/WEBP magic numbers) — a client
  claiming `Content-Type: image/jpeg` for a text file is rejected regardless
  of what it claims. Covered by
  `PropertyImagesControllerTests.Upload_WithNonImageContent_IsRejectedRegardlessOfClaimedContentType`.
- **Size limit:** `Storage:MaxFileSizeBytes` (10 MB default), checked both
  against the declared `Content-Length` and the actual bytes read.
- **Count limit:** `Storage:MaxImagesPerProperty` (30 default, per the
  product spec's 5–30 range) — enforced server-side, not just in the UI.
- **No client-controlled storage paths.** The stored filename is always a
  server-generated GUID; the extension comes from the *detected* content
  type (post signature-check), never the client's claimed one or the
  original filename — eliminates path traversal via a crafted filename.
- **Organization isolation carries over from Property.** Every image
  operation resolves through a property lookup scoped to the caller's
  `OrganizationId` first (`PropertyImageService.FindOwnedImageAsync` /
  the upload path's own scoped query) — verified by
  `CrossOrganizationImageAccess_IsAlwaysRejected`.
- **Cover photo invariant:** the first uploaded image is automatically the
  cover; deleting the cover photo promotes the next one by display order so
  a property with images never ends up without a cover.

## Server-side image reading (Phase 8)

`IFileStorageService` gained `OpenReadAsync` in Phase 8 (previously
write/delete-only) so server-side processing - image enhancement - can
operate on an already-uploaded original without the client re-uploading
it. Both providers fully buffer the file into memory before returning it,
so the caller never has to know which provider is in use or worry about a
disposed HTTP/file handle outliving the read.

## Image enhancement (Phase 8)

`ProcessedUrl` is now populated - see [AI.md](AI.md)'s "Image Enhancement"
section for the full design (what "enhanced" means, licensing note on the
image-processing library, failure handling, and how it's wired into the
Marketing Job Engine).

## File/Media Security (Phase 24)

`PropertyImageService.ProcessImageForStorageAsync` runs on every upload,
after the magic-byte signature check and before anything is stored - real,
additional validation the signature check alone can't provide, plus a
genuine privacy fix:

1. **Actually decodes the file.** A file can carry a valid magic-number
   header yet be truncated or malformed afterward - the signature check
   only inspects the first ~16 bytes. Decoding at upload time surfaces
   corruption immediately, rather than the first time something tries to
   process the file (enhancement, poster/carousel/brochure/reel
   rendering) - closing the exact gap this file used to note as "not yet
   implemented".
2. **Decompression-bomb guard.** `Storage:MaxImageMegapixels` (default 40)
   caps the decoded pixel grid. A small, valid file can still declare an
   enormous width x height - what's actually expensive is decoding or
   processing it, not its on-disk size, so this check has to run after
   decode, not before. Comfortably covers real DSLR/phone photos (a 45MP
   full-frame sensor is already an outlier) while rejecting anything built
   to be disproportionately expensive to decode.
3. **EXIF stripped unconditionally.** Camera EXIF commonly includes GPS
   coordinates - a real, easy-to-miss way an uploaded property photo could
   leak the photographer's/agent's exact location once served from a
   publicly-servable URL (see [PUBLIC_PAGES.md](PUBLIC_PAGES.md)).
   `image.Metadata.ExifProfile` is cleared entirely (not just GPS tags) -
   simpler and strictly safer, since no other EXIF field is ever displayed
   or needed by this product.

The file is then re-encoded (JPEG stays JPEG at quality 95, PNG stays
PNG; WEBP becomes PNG - this ImageSharp version has no WEBP encoder, only
a decoder, same conversion `AutoEnhanceImageEnhancementService` already
established as precedent) and *that* re-encoded, EXIF-stripped result is
what's actually stored - never the raw uploaded bytes.

Tested end-to-end by `ImageSecurityTests` (dimension guard rejection and
acceptance, and a real round-trip proof that a JPEG with an EXIF tag set
comes back with `Metadata.ExifProfile == null` after being fetched
through the real authenticated download endpoint) and
`PropertyImagesControllerTests.Upload_WithCorruptImageData_IsRejectedAtUploadTime`.
Adding this required updating two existing tests
(`ContentControllerTests.Generate_WithCorruptCoverPhoto_*` and
`PropertyImagesControllerTests.Enhance_ForCorruptImageData_*`) that
previously relied on uploading an undecodable "corrupt JPEG" fixture
through the real upload endpoint to reach a later failure point - that
fixture is now rejected at upload time itself (the point of this phase),
so both tests were changed to upload a real photo and then simulate
storage-level corruption *after* the fact (directly swapping the stored
`StorageKey`), preserving genuine coverage of the renderers' own
decode-failure handling.

## Not yet implemented

- Thumbnail generation (`PropertyImage.ThumbnailUrl` is still always
  `null` - out of scope for Phase 8, which focused on `ProcessedUrl`).
- No malware/virus scanning (e.g. ClamAV) - no such service is available
  in this environment; the real, concrete mitigations that *are* in place
  (decode validation, dimension guard, EXIF stripping, server-generated
  filenames, org-scoped access, path-traversal containment - see
  [SECURITY.md](SECURITY.md)) cover the file-format-level attack surface
  a real-estate photo upload actually presents. Documented as an honest
  gap, not silently thin coverage.
