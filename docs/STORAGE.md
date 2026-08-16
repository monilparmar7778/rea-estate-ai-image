# File Storage

**Status: not yet implemented.**

## Planned design

`IFileStorageService` abstraction with two implementations, selected via
`Storage:Provider` config (`Local` | `S3`):

- `LocalFileStorageService` — dev default, writes under
  `Storage:LocalBasePath` (`storage/` by default, gitignored).
- `S3FileStorageService` — production, backed by AWS S3
  (`AWS_S3_BUCKET`, `AWS_S3_REGION`, credentials via environment/IAM role,
  never hardcoded).

## Upload safety rules (planned, non-negotiable)

- Validate MIME type, file extension, and file signature (magic bytes) —
  never trust the client-supplied content-type alone.
- Enforce a configurable max file size and reasonable image dimension
  bounds.
- Generate a random/opaque storage filename server-side; **never** use the
  client-supplied original filename as (or part of) the storage path, to
  prevent path traversal and collisions.
- 5–30 photos per `Property`, JPG/JPEG/PNG/WEBP only.
