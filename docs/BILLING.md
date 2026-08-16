# Billing & Credits

**Status: not yet implemented.**

## Planned design

- **Credits:** every AI operation (marketing kit, image enhancement,
  virtual staging, poster, carousel, brochure, reel) consumes credits via
  `ICreditService` (`GetBalance`, `ReserveCredits`, `ConsumeCredits`,
  `RefundCredits`, `AddCredits`). Credits are **reserved** before a job
  runs and **refunded automatically** if generation fails, so a failed AI
  call never silently costs the agent credits. Retries must not
  double-charge — reservation needs an idempotency key per job/attempt.
- **Credit pricing** lives in configuration/admin settings, never
  hardcoded in the frontend.
- **Plans:** Free (1 property), Starter (₹499/mo), Professional (₹999/mo),
  Agency (₹1999/mo) — these are *suggested starting prices*, not final;
  plan pricing must be configurable, not hardcoded.
- **Payments:** `IPaymentService` abstraction with `MockPaymentService`
  (dev default, no external credentials required) and
  `RazorpayPaymentService` for production.

## Entities (planned, not yet migrated)

`CreditTransaction`, `UsageRecord`, `Plan`, `Subscription`, `Payment`,
`Invoice` — all scoped to `OrganizationId` like every other business table
(see [DATABASE.md](DATABASE.md)).
