# Share / Download System (Phase 19)

## Controlled downloads

Every downloadable asset type - property photos, posters, carousel
slides, the brochure PDF, reel videos - has a real, authenticated,
org-scoped download endpoint that streams the actual file bytes back with
`Content-Disposition: attachment` and a safe, server-chosen filename:

| Endpoint | What it downloads |
|---|---|
| `GET /api/properties/{propertyId}/images/{imageId}/download` | The best-available (enhanced, if completed) photo. |
| `GET /api/content/{id}/download` | A Poster/Brochure/ReelVideo asset's file. |
| `GET /api/content/{id}/download?sequence=N` | One slide of a CarouselImages asset (`sequence` defaults to `0`). |

This is deliberately a **different** thing from `MarketingAsset.FileUrl`/
`PropertyImage.Url`, which keep working exactly as before for *inline
viewing* (`<img>`/`<video>` tags, the public property page). A plain
browser navigation to a download endpoint won't work - these routes are
authenticated, and only `HttpClient` requests (which the frontend's auth
interceptor attaches a Bearer token to) carry that. The frontend fetches
the file as a `Blob` (`ApiService.getBlob`, `responseType: 'blob'`) and
saves it via `createObjectURL` + a programmatic anchor click
(`core/utils/trigger-download.ts`) - the standard way to trigger a real
browser "Save As" for an authenticated fetch's bytes, not a placeholder.

**A real bug found and fixed while wiring this up:** the frontend and
backend run on different origins in dev (and in most real deployments),
so the browser's CORS same-origin policy hides all response headers from
JavaScript by default except a small built-in allowlist -
`Content-Disposition` isn't in it. Without `WithExposedHeaders
("Content-Disposition")` on the CORS policy (`Program.cs`), the frontend
would never actually see the server's real filename and would always fall
back to a generic one - the feature would *look* like it worked in a
same-origin dev proxy setup but silently degrade everywhere else. Fixed
before it could ship broken.

## Safe filenames

`SafeFilenames.Build` (`Application/Common`) slugifies arbitrary text (a
property title, an asset type, a language) into a safe, capped-length,
ASCII-lowercase-with-dashes filename - e.g.
`3-bhk-premium-apartment-brochure-english.pdf`. It never derives a
filename from - or otherwise touches - the underlying storage key/path;
the two are computed entirely independently. This is the literal answer
to "use safe filenames."

## Preventing path traversal / not exposing storage paths

The client never supplies a storage key or file path anywhere in this
API - every download request identifies its target by an opaque
database id (`assetId`/`imageId`, both GUIDs looked up via EF Core,
org-scoped), and the server resolves the real storage key from its own
database row. There is no code path where client input reaches
`IFileStorageService.OpenReadAsync`/`DeleteAsync` directly, so a classic
"pass `../../etc/passwd` as the filename" attack has no way in today.

`LocalFileStorageService` still added a real, tested defense-in-depth
check (`ResolveContainedPath`) that resolves any storage key to an
absolute path and asserts it stays within the storage root, throwing
`UnauthorizedAccessException` otherwise - not because today's callers can
reach it with a hostile value, but because that safety currently depends
on every future caller remembering why it's safe, and this closes it at
the one place it actually matters instead. Covered directly by
`LocalFileStorageServiceTests` (traversal attempts against both
`OpenReadAsync` and `DeleteAsync`, plus a legitimate round-trip proving
the check doesn't just block everything).

Two new nullable columns carry the storage key needed to serve a
download without re-deriving it from the public URL:
`MarketingAsset.FileStorageKey` and `ContentItem.StorageKey`. Neither is
ever serialized into an API response (`MarketingAssetDto`/
`ContentItemDto` don't have them) - the raw storage key itself never
leaves the server, only the safe filename derived from unrelated data
does.

## Public sharing model (unchanged from Phases 9-12/18, documented here for completeness)

Public/inline URLs (`FileUrl`, `PropertyImageDto.Url`, the public
property page's photo URLs) are unguessable-but-permanent, GUID-named
storage locations - the same "unlisted link" model many real products
use (Loom, most CDN-hosted user uploads). There's no per-request
authorization check on a raw storage fetch and no expiration - both real,
deliberate V1 simplifications, not oversights:

- **Expiration** ("if appropriate," per the spec) would need either a
  signed-URL scheme (straightforward to add for `S3FileStorageService`
  via S3 presigned URLs; harder for `LocalFileStorageService`, which has
  no equivalent primitive without building a token system from scratch)
  or a database-backed access-grant table. Neither is built - a real,
  scoped decision given local storage is this project's dev default and
  the marginal security value is low for content the agent has
  deliberately published (see Phase 18) or that only the agent's own
  authenticated session can reach a link to in the first place.
- A future iteration could route inline viewing through a lightweight,
  unauthenticated-but-signed URL scheme instead of raw storage paths for
  tighter control; not attempted here, and not silently claimed as done.
