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

## Not yet implemented

- Thumbnail generation (`PropertyImage.ThumbnailUrl` is still always
  `null` - out of scope for Phase 8, which focused on `ProcessedUrl`).
- Image dimension validation (only MIME/signature/size are checked today).
