# Billing & Credits

## Credits (Phase 14 - done)

Every organization has exactly one `CreditAccount` (created lazily via
`ICreditService.EnsureAccountAsync` - eagerly at registration in practice,
see `AuthService.RegisterAsync`), seeded with a configurable
`CreditCosts:InitialGrant` (default 500). Every expensive operation is
metered against it:

| Operation | Cost (default, `CreditCosts` config) |
|---|---|
| Content generation (one AI text call - Description, a caption, a calendar day, etc. - charged per asset, not per batch) | 2 |
| Image enhancement (per photo) | 3 |
| Poster | 5 |
| Instagram Carousel | 8 |
| Brochure PDF | 10 |
| Reel video | 15 |

None of this is hardcoded at the call site - `PropertyMarketingContentService`
and `PropertyImageService` both read `IOptions<CreditCostOptions>`
(`RealEstateAI.Infrastructure/Services/CreditCostOptions.cs`, bound from
`appsettings.json`'s `CreditCosts` section).

### Reserve → Consume/Refund

Credits are **reserved before the expensive operation runs, not charged
after it succeeds** - `ICreditService.ReserveCreditsAsync` atomically
checks the balance and deducts it in one `UPDATE ... WHERE Balance >=
amount` (the same conditional-update pattern `MarketingJobService`
established for atomic status transitions - never a read-then-write race).
If the org can't afford it, nothing is attempted: the asset/photo is
marked `Failed` immediately with `"Insufficient credits. Please add
credits to continue."` - a real, honest failure, never a fake success and
never silently free work.

Once the reservation succeeds, the actual work runs:

- On success, `ConsumeReservationAsync` finalizes the reservation - no
  further balance change, since the deduction already happened at Reserve
  time.
- On failure (AI provider outage, a bad photo, `ffmpeg` timing out, ...),
  `RefundReservationAsync` credits the reserved amount back. **A failed
  operation never costs the agent credits** - this is the whole reason the
  reserve/consume/refund split exists instead of a simpler "charge on
  success" model, which would still be atomic but would make "insufficient
  balance discovered only after doing free, unbillable work" a real
  failure mode instead of one this design closes structurally.

Every reservation carries a `ReservationKey` - unique per
`(OrganizationId, ReservationKey)` at the database level (a filtered
unique index, `CreditTransactionConfiguration`), not just an
application-layer check. A retried `ReserveCreditsAsync` call with the
same key returns the original reservation instead of deducting twice.
Callers mint a fresh key per real attempt (`{assetId}:{Guid.NewGuid()}`) -
a regenerate is a deliberately new billable event, so it charges again;
what the key protects against is the same attempt somehow being charged
twice (a genuine race is closed by catching the unique-index violation and
returning the winner's reservation, refunding the loser's already-taken
balance back).

### Phase 13 interaction

Phase 13's idempotency (an already-`Completed` asset is skipped on a plain
"Market This Property" click) and Phase 14's credit reservation compose
correctly for free: `TryReserveAsync` is only ever called from inside
`PopulateAssetAsync`/`Render*Async`, which Phase 13's skip-if-Completed
check in `GenerateAsync` never even calls for an asset that's already
done. A skipped asset costs nothing, by construction, not by a special
case.

## Usage Metering (Phase 15)

Every operation's `CreditTransaction` row now also carries real metering
data, recorded when the reservation is finalized (Consumed or Refunded -
`ICreditService.ConsumeReservationAsync`/`RefundReservationAsync` both
gained `provider`/`model`/`durationMs`/`errorMessage` parameters):

- **Provider**: `"Mock"`/`"Gemini"` for an AI text call (the real
  `IAiContentService.ProviderName`), `"Internal"` for a deterministic
  renderer (Poster/Carousel/Brochure/Reel/image enhancement) - never
  overclaims a renderer called a real AI provider.
- **Model**: the real AI model name for a text call, or a short label of
  the renderer's actual underlying technique for everything else
  (`"ImageSharpComposite"`, `"PDFsharp"`, `"ffmpeg"`,
  `"ClassicImageProcessing"`).
- **DurationMs**: wall-clock time of the actual operation, timed with a
  real `Stopwatch` around the call site - not estimated, not a placeholder.
- **ErrorMessage**: only set on a Refunded (failed) reservation, always
  the same sanitized string already used for the asset/photo's own stored
  error - never a raw exception.

This deliberately lives on the existing `CreditTransaction` ledger row
rather than a separate `UsageRecord` table - every metered event already
*is* a credit transaction (Phase 14), so a second table recording the same
event would just be a join waiting to happen. The Phase 15 spec's "Track:
AI requests, image processing, poster/carousel/brochure/reel generation,
credits consumed, provider, model, duration, errors" is fully covered by
one table, not two.

**Used for:**
- **Billing** - the ledger already is the billing record (Phase 14).
- **Cost control** - `ReserveCreditsAsync`'s atomic
  balance-can't-go-negative guard *is* the cost control mechanism; nothing
  further is needed for V1.
- **Admin/analytics** - `GET /api/credits/transactions` is the raw data
  surface a dashboard would aggregate; Phase 20 (Admin Dashboard) and
  Phase 21 (Analytics) are expected to build UI on top of this data, not
  re-instrument the call sites.

No secrets or request/response bodies are ever logged here - `Description`
is a short fixed label (e.g. `"Poster generation (English)"`), and
`ErrorMessage` is always the same pre-sanitized generic string already
used elsewhere, never the AI provider's raw response or a stack trace.

### What's exposed today

`GET /api/credits` (balance) and `GET /api/credits/transactions`
(paginated ledger) - both org-scoped, read-only. The frontend header shows
the real live balance (refetched on every route change) via a small
`CreditService`/`CreditsController` pair - see `AppHeaderComponent`.

`ICreditService.AddCreditsAsync` (Purchase/generic Refund) and
`AdminAdjustAsync` (manual correction, positive or negative, still never
allowed to push the balance negative) exist and are tested directly, but
aren't reachable via a public API endpoint yet - `AddCreditsAsync` needs a
real payment flow behind it (Phase 16, Razorpay Billing) and
`AdminAdjustAsync` needs an operator-only surface (Phase 20, Admin
Dashboard). Wiring the service methods now, ahead of their UI, is a
deliberate ordering choice - it means Phase 16/20 only need to add a
controller action, not touch the ledger logic.

## Planned (not yet implemented)

- **Payments:** `IBillingService` abstraction with `MockBillingService`
  (dev default, no external credentials required) and
  `RazorpayBillingService` for production - Phase 16.
- **Plans:** Free (1 property), Starter (₹499/mo), Professional (₹999/mo),
  Agency (₹1999/mo) - suggested starting prices, not final; plan pricing
  must stay configurable, not hardcoded - Phase 17.

## Entities

`CreditAccount`, `CreditTransaction` - see [DATABASE.md](DATABASE.md).
Planned but not yet migrated: `Plan`, `Subscription`, `Payment`,
`Invoice` - all scoped to `OrganizationId` like every other business
table.
