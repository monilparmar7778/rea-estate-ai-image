# AI Services

**Status: not yet implemented.** Planned design, documented here so the
eventual implementation has a fixed contract to build against.

## Planned interfaces

- `IAiContentService` — property descriptions, SEO copy, social captions,
  carousel/reel copy, 30-day calendar, translation. Providers:
  `MockAiContentService` (dev default), `GeminiAiContentService`.
- `IAiImageService` — photo enhancement, sky enhancement, clutter removal,
  virtual staging. Providers: `MockAiImageService`, `GeminiAiImageService`.

Provider selection is configuration-driven (`AI_PROVIDER=Mock|Gemini`), not
hardcoded, so adding OpenAI/Replicate/etc. later doesn't touch call sites.

## Non-negotiable safety rule

AI-generated copy must be derived **only** from the structured property
data the agent actually entered. It must never invent facts — schools,
metro distance, amenities, RERA status, legal status, price, or size — that
weren't explicitly supplied. If a field is missing, the generated copy
omits it rather than guessing or writing something generic that implies its
presence (e.g. no parking data supplied → never write "dedicated parking
available"). This constraint belongs in the system prompt for every content
generation call, and should have a corresponding test once the service
exists (assert that omitted fields never appear in generated output).

## Cost tracking (planned)

Every generation call records provider, model, operation, input/output
size, estimated cost, duration, and success/failure — feeding both
`docs/BILLING.md`'s credit system and admin-facing usage analytics.
