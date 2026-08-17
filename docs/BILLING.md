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

## Razorpay Billing (Phase 16 - done)

Credit purchases go through `IBillingService`
(`RealEstateAI.Application/Features/Billing`), with two real
implementations sharing one base class (`BillingServiceBase` -
`RealEstateAI.Infrastructure/Billing`) so the security-relevant logic
(signature verification, idempotency, when credits are actually granted)
is identical between them - only how each talks to the outside world
differs:

- **`RazorpayBillingService`** - the real production integration, calling
  Razorpay's REST API (`https://api.razorpay.com/v1/orders`,
  `/v1/payments/{id}/refund`) with Basic Auth. Selected automatically
  when both `RAZORPAY_KEY_ID` and `RAZORPAY_KEY_SECRET` are set (plain env
  vars, read directly - never written to `appsettings.json`).
- **`MockBillingService`** - the default when those aren't set. Never
  pretends a real payment occurred (no money ever moves, order ids are
  prefixed `mock_order_`, the "key id" handed to the frontend is the
  obviously-fake `mock_key_id_not_real`), but runs through the exact same
  `BillingServiceBase` signature-verification code as Razorpay would, with
  its own dev-only secret - so that code path is genuinely exercised by
  tests (`BillingControllerTests`), not skipped.

**Honesty note (no live Razorpay account in this environment):**
`RazorpayBillingService` is implemented correctly against Razorpay's
documented, stable REST contract, but the two methods that actually call
`api.razorpay.com` (order creation, refund) have not been exercised
against the live API - there are no real credentials configured here to
test against. The signature-verification logic needs no network access at
all and *is* fully tested, via `MockBillingService` running the identical
code path. This is disclosed, not glossed over - if you configure real
credentials, verify order creation and refunds against a Razorpay test
account before relying on them in production.

### Order → verify/webhook → credit

1. `POST /api/billing/orders` (`CreateOrderRequest{ CreditAmount }`) -
   creates a `Payment` row (`Status=Created`) and a provider order, priced
   via `CreditCosts:PricePerCreditRupees` (default ₹1/credit - a simple,
   transparent, configurable rate, not a final price). Returns the order
   id, amount, and the provider's public key id for the frontend's
   checkout widget.
2. The frontend's Razorpay Checkout widget (real integration) or a
   simulated flow (Mock) hands back `orderId`/`providerPaymentId`/
   `signature`. `POST /api/billing/verify` independently recomputes
   `HMAC-SHA256(orderId|providerPaymentId, KeySecret)` **server-side** and
   compares it to the supplied signature - **credits are only ever granted
   on a genuine match, never on the client's say-so**. This is the literal
   answer to "never trust client payment success": there is no code path
   that credits an account from a client-supplied boolean or status field.
3. `POST /api/billing/webhook` (no auth - Razorpay calls this
   server-to-server) independently recomputes
   `HMAC-SHA256(rawRequestBody, WebhookSecret)` against the
   `X-Razorpay-Signature` header, over the **raw, unparsed body bytes**
   (re-serializing a bound model would change the exact bytes the
   signature was computed over and always fail verification). A verified
   `payment.captured` event grants credits exactly like step 2 would (in
   case the client's tab closed before `verify` was called); `payment.failed`
   marks the `Payment` `Failed` with a sanitized reason. An unverified
   signature is rejected outright - never processed.
4. Both the verify and webhook paths are idempotent: an order that's
   already `Paid` is simply returned as-is on a repeat call, never
   re-credited.

### Refund

`POST /api/billing/{paymentId}/refund` issues a real provider-side refund
(the money), then **best-effort** claws back the same credit amount via
`ICreditService.AdminAdjustAsync`. The provider refund always proceeds
regardless of whether the clawback succeeds - if the organization has
since spent those credits, `AdminAdjustAsync`'s never-go-negative guard
fails cleanly and the clawback is simply skipped (logged, not silently
dropped). Money and credits are deliberately separate ledgers: a
legitimate refund must never be blocked on unrelated credit usage that
happened after the purchase.

### Security notes

- Webhook signatures are verified over the raw body, not a re-parsed
  object - see above.
- `RAZORPAY_KEY_SECRET`/`RAZORPAY_WEBHOOK_SECRET` are never sent to the
  frontend, logged, or written to `appsettings.json` - only the public
  `KeyId` is ever returned to the client (`PaymentOrderDto.KeyId`),
  exactly as Razorpay's own checkout flow expects.
- `FailureReason` is always a fixed, sanitized string - never a raw
  provider error body.

## Subscription Plans (Phase 17 - done)

Every organization is on exactly one `Plan` at a time, tracked by its
`Subscription` row (`ISubscriptionService` -
`RealEstateAI.Application/Features/Subscriptions`). Plans are real,
database-backed, admin-configurable rows - never a hardcoded enum -
seeded with representative starting values that are explicitly **not**
final prices:

| Plan | Price/mo | Credits/mo | Max properties |
|---|---|---|---|
| Free | ₹0 | 100 | 1 |
| Starter | ₹499 | 300 | 5 |
| Professional | ₹999 | 750 | 20 |
| Agency | ₹1999 | 2000 | unlimited (`-1`) |

A new organization is put on the Free plan automatically at registration
(`AuthService.RegisterAsync` calls `EnsureSubscriptionAsync`, same pattern
as the Phase 14 initial credit grant).

**Entitlement enforcement is real and server-side.** The property-count
limit is checked inside `PropertyService.CreateAsync` itself
(`ISubscriptionService.CheckPropertyLimitAsync`) - not something the
frontend can bypass by calling the API directly, and not merely a hidden
button. Exceeding the limit returns a real `403` with a clear message
("Your Free plan allows up to 1 property. Upgrade your plan to add
more."), never a silent success. Fixing this surfaced a genuine
pre-existing gap: `PropertiesController.Create` never actually checked
whether `CreateAsync` had failed before dereferencing its result - harmless
while `CreateAsync` was infallible, but a real bug waiting to happen the
moment it gained a failure path. Fixed alongside this phase.

**Upgrade/downgrade** (`POST /api/subscriptions/change-plan`) is immediate,
with no proration in V1 - switching `PlanId` in place on the org's single
`Subscription` row (no separate plan-change history table yet, a
deliberate V1 scoping choice). Downgrading never deletes existing
over-limit resources (e.g. a property count above the new plan's cap) -
it just blocks creating more until the org is back under the limit or
upgrades again, matching how real SaaS grandfathering typically works.

**Monthly renewal/expiry is lazy, not a background job** - there's no
scheduler infrastructure in this codebase yet (see docs/AI.md's Marketing
Job Engine limitations). `ISubscriptionService.GetCurrentAsync` (called by
every entitlement check and by `GET /api/subscriptions/current`) checks
whether `CurrentPeriodEnd` has passed: an `Active` subscription past due
is renewed in place (grants `Plan.CreditsPerMonth` via
`ICreditService.AddCreditsAsync(Type=PlanRenewal)`, rolls the period
forward by exactly one month from where it ended); a `Cancelled`
subscription past due reverts to the Free plan. `POST
/api/subscriptions/cancel` marks `Cancelled` but keeps the current plan's
entitlements until `CurrentPeriodEnd` - the org already paid for that
period.

`GET /api/plans` is intentionally public (no auth) - a pricing page needs
to be visible before someone registers, same reasoning as
`GET /api/languages`.

No frontend pricing/upgrade page yet - deliberately deferred for the same
reason as Phase 16's checkout UI (see below); the header does show the
real current plan name and credit balance, both live, refetched on every
route change.

## Entities

`CreditAccount`, `CreditTransaction`, `Payment`, `Plan`, `Subscription` -
see [DATABASE.md](DATABASE.md). Planned but not yet migrated: `Invoice` -
all scoped to `OrganizationId` like every
other business table.
