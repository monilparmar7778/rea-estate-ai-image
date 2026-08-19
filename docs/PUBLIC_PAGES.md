# Public Property Pages

## Public Property Landing Page (Phase 18 - done)

Every property has a real public landing page at `/property/{slug}` (the
frontend route) backed by `GET /api/public/properties/{slug}` (no auth,
no organization scoping - the one deliberately anonymous property
endpoint in this API). It's only ever reachable once the listing owner
explicitly publishes it.

### Publish/unpublish

`Property.IsPublished` (bool, default `false`) is a separate concept from
the existing internal `Status` workflow field (Draft/Active/Sold/...) -
an agent controls public visibility explicitly, rather than it being
implied by internal listing stage. A brand-new property starts private.

- `POST /api/properties/{id}/publish` / `POST /api/properties/{id}/unpublish`
  - authenticated, org-scoped, same pattern as every other property
    mutation.
- The property detail page has a real Publish/Unpublish button
  (`PropertyDetailComponent.togglePublish()`) - a genuine backend call,
  not a local-only UI flag. Once published, a "View public page" link
  appears pointing at the real `/property/{slug}` route.

### What the public endpoint returns

`PublicPropertyDto` - deliberately **not** the same shape as the
authenticated `PropertyDto`. Excluded: the property's own database id,
`OrganizationId`, the internal `Status` enum, the exact street `Address`,
and `CreatedAt`/`UpdatedAt` timestamps. Included: everything a real
marketing page needs - title, price, BHK, area, amenities, description,
photos (best-available/enhanced preferred, in display order), RERA
number, builder name, possession date, the organization's display name,
and a contact phone number (the organization's `AgencyOwner` member's
`User.Phone` - real existing data, not a new field, so publishing never
requires the agent to fill in anything extra first).

A slug that doesn't exist and a slug that exists but isn't published
return the **exact same** `404` - an anonymous caller can never
distinguish "no such listing" from "this agent has a private listing
here", the same information-hiding principle the rest of this API already
applies to cross-organization access.

### The page itself

`PropertyLandingComponent` - a standalone route with no `authGuard` and
no `<app-header>` (it's not part of the authenticated product shell).
Real content, mobile-responsive (Tailwind, tested down to phone widths):
a photo gallery/thumbnail strip (or a gradient placeholder if the
property has no photos - never a broken image), price/BHK/area/type/
transaction cards, a real Contact button (`tel:` link) and WhatsApp button
(`https://wa.me/{phone}?text=...` with a pre-filled inquiry message
naming the listing and its own URL) - both hidden entirely (not shown as
dead links) if the organization has no phone on file - amenities,
description, a details table (furnishing/floor/bathrooms/parking/builder/
RERA), and a Share button reusing the same real-Web-Share-API-with-
clipboard-fallback pattern the Marketing Kit page (Phase 13) already
established - never claims a share happened when it only copied a link.

**SEO (Phase 27 - an honest baseline, not a claim of full SEO):** the
page sets a real per-listing `<title>`, meta description, canonical
`<link>`, and schema.org `RealEstateListing` JSON-LD structured data
(price, address, floor size, image URLs - all built from the same real
`PublicProperty` data the page itself renders, never a placeholder
payload) once the listing loads, via Angular's `Title`/`Meta` services
plus direct `DOCUMENT` injection for the canonical link and JSON-LD
(Angular has no first-class API for either). Beyond the page itself:
`GET /sitemap.xml` and `GET /robots.txt` (backend, `SeoController`) are
real and dynamically generated - the sitemap lists every currently-
published property's actual public URL (never a static stub, and an
unpublished property is correctly absent), and robots.txt points
crawlers at `/property/*` while steering them away from the
authenticated app shell, which would just redirect an anonymous crawler
to `/login` anyway. See [API.md](API.md) for the routes themselves and
`infrastructure/docker/nginx.conf` for how they reach the frontend's
actual domain (the frontend is a static SPA with no server component of
its own to generate these).

This remains a client-rendered Angular SPA route, though - there's no
server-side rendering or prerendering in this codebase, so a crawler
that doesn't execute JavaScript won't see the `<title>`/meta/canonical/
JSON-LD tags on the initial HTML response (it *will* still discover the
page via the real sitemap/internal links, and a crawler that does
execute JS, like Googlebot, sees everything). Full SSR/prerendering is a
real, separate piece of work, not attempted here - documented as a known
limitation rather than silently glossed over.

### Social Sharing (Phase 29)

The same "no JS execution" limitation above is fatal for **social link
previews** specifically: WhatsApp, Facebook, Twitter/X, LinkedIn, Slack,
Telegram, and Discord all build a link's preview card by fetching its raw
HTML and reading `<meta property="og:*">`/`<meta name="twitter:*">` tags
directly - none of them run JavaScript first. Since the "Share" button on
both this page and the Marketing Kit page (Phase 13) is meant to be used
for exactly this - sharing a property to WhatsApp, this product's primary
Indian-market channel - client-side-only Open Graph tags would be
genuinely non-functional for the actual use case, not just a documented
gap.

The real fix: `SocialPreviewController` (`GET /property/{slug}` on the
**backend**, not the Angular app) returns a real, minimal HTML document
with genuine `og:title`/`og:description`/`og:image`/`og:url`/
`twitter:*` tags built from the same live, published property data the
real page renders - plus a `<meta http-equiv="refresh">` that instantly
sends any human who lands there directly to the real Angular page (bots
don't follow meta refresh, so this never intercepts a crawler's fetch).
`infrastructure/docker/nginx.conf` routes requests to `/property/{slug}`
based on `$http_user_agent`: known bot user agents go to this backend
snapshot, everyone else gets the normal Angular SPA. `PropertyLandingComponent`
still sets the equivalent tags client-side too (via `Meta`), for
consistency and any JS-executing context that does read them - but that
layer is explicitly *not* what makes real-world WhatsApp/Facebook/Twitter
previews work; the backend snapshot is.

Deliberately does **not** record a Phase 21 `PropertyView` analytics
event - a social platform's crawler re-fetches a shared link repeatedly
(to refresh its cached preview), which is real traffic but never a real
human view; `IPublicPropertyService.GetForSocialPreviewAsync` is a
separate method from `GetBySlugAsync` specifically so bot re-crawls can
never inflate real view counts. Verified directly by
`SocialPreviewTests.PropertyPreview_NeverRecordsAPropertyViewAnalyticsEvent_UnlikeTheRealPublicPageApi`
(several preview fetches move nothing; the real public page API call
right after still does).

**A real Angular 19 compiler quirk found while building this page:**
`PropertyLandingComponent`'s template is large enough that the compiler
genuinely mis-resolves `@if (property(); as p)` narrowing partway
through it - fields that type-check fine individually started failing
with "Property does not exist" once enough sibling `@if`/`@for` blocks
referenced the narrowed variable, confirmed not to be a typo (renaming
the variable reproduced the identical failure at the identical position).
Worked around by calling `property()!` directly throughout the template
instead of relying on `as` narrowing, and by computing the "Details" rows
as a single array in the component (`detailRows`) rather than several
sequential `@if` blocks. See the code comments in
`property-landing.component.ts` for the full account.
