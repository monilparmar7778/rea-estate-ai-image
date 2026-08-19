# Error Handling & Recovery (Phase 30)

## Backend

`ExceptionHandlingMiddleware` already converted every unhandled exception
into a consistent JSON error envelope (never a raw stack trace - see
[SECURITY.md](SECURITY.md)). Phase 30 adds a real correlation id: every
envelope now carries `traceId` - ASP.NET Core's own
`HttpContext.TraceIdentifier`, generated per-request for free, not a new
scheme invented here. It's logged alongside the exception server-side and
returned to the caller, so a user citing "error ID: {traceId}" in a
support request is directly grep-able in server logs - the one genuinely
useful piece of information for turning a vague "something broke" report
into a specific log entry, without exposing the exception's own message
or stack trace.

Tested directly (`ExceptionHandlingMiddlewareTests`, unit-level) rather
than through the full HTTP stack: every real endpoint that could throw
already catches its own exceptions before they'd reach this middleware
(per-asset AI failures, sanitized job/enhancement error messages - the
same discipline covered in [SECURITY.md](SECURITY.md)), so there's no
already-wired HTTP-synchronous crash point left in the app to trigger it
end-to-end. Constructing the middleware directly against a fake
`HttpContext` is the correct, standard way to test ASP.NET Core
middleware in isolation, and covers the real behavior: a 500 with a safe
message and the request's real trace id, a 400 with field-level
validation errors and its own trace id, and a no-exception pass-through
left completely untouched.

## Frontend

Every HTTP call in this app already has its own `.subscribe({ error })`
handling - what was missing was a safety net for the *other* kind of
failure: an uncaught error in a component's own code (a template error,
a bug in change-detection logic) that Angular's zone catches on the way
up. Previously this only ever reached the browser console - invisible to
the actual user, a real estate agent who was never going to open
devtools.

- **`GlobalErrorHandler`** (registered as Angular's `ErrorHandler`)
  always logs the real error to the console for debugging, and now also
  calls `ErrorNotificationService.show()` with a safe, generic message -
  never the raw error text, same "never expose internals" rule the
  backend follows. Skips HTTP errors (including one wrapped in a
  rejected promise's `.rejection`) since every HTTP call already has its
  own handling - this would just be a redundant, duplicate notification
  for the same failure. Never itself throws; a broken error handler
  would fail harder than the original error.
- **`ErrorNotificationService` + `ErrorToastComponent`** - a real,
  visible toast mounted once at the app root (`AppComponent`), auto-
  dismissing after 6 seconds or on click. The first time an uncaught
  frontend error becomes visible to the actual user, not just the
  developer console.
- **`ConnectivityService` + `OfflineBannerComponent`** - real, live
  `online`/`offline` browser event detection (no polling, no fake
  heuristic), shown as a banner across the top of the app. Genuinely
  useful for this product's real usage pattern: an agent on a phone with
  patchy mobile connectivity while out showing a property, where a
  failed save with no explanation is a real, common frustration - now
  they at least know *why*.
- **`errorLoggingInterceptor`** - logs the backend's real `traceId` to
  the console for any 5xx response, so a developer/support workflow can
  correlate a frontend-reported failure with the exact server-side log
  entry. Never swallows or rewrites the error; every caller's own
  handling is unaffected.

## Known gap (honestly scoped, not silently thin)

The `traceId` is logged to the console, not yet surfaced in every
component's own user-facing error message (that would mean touching
every `.subscribe({ error })` call site across the app individually).
`GlobalErrorHandler`'s toast is the one surface that's genuinely
end-user-visible today for uncaught errors; most HTTP-level failures
already show their own specific, already-existing error messages per
page (e.g. "Unable to load properties. Please try again.") rather than a
generic toast, which remains the right UX for those cases - this gap is
about `traceId` visibility specifically, not about error messaging
being missing.
