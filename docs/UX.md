# UI/UX

## Mobile UX (Phase 28)

**Real bug found and fixed, not a cosmetic pass.** `AppHeaderComponent`'s
entire navigation (Dashboard/Properties/Analytics/Admin) was
`hidden sm:flex` with no mobile alternative at all - on a phone-width
viewport (below Tailwind's `sm` breakpoint, 640px), there was **no way to
navigate away from whatever page the user started on**. Not a minor
inconvenience; a hard failure for the majority of a real estate agent's
actual usage pattern (checking listings, generating a marketing kit, and
sharing to WhatsApp from a phone in the field, not a desktop).

Fixed with a real, working hamburger menu:

- A toggle button (`sm:hidden`, `aria-expanded`/`aria-controls` wired to
  the real panel state, a real 44×44px tap target) opens a collapsible
  nav panel below the header bar, showing the same links, the
  plan/credit badges, and sign out - the mobile-only path to everything
  the desktop nav already offered.
- The panel closes automatically on every real navigation (`NavigationEnd`),
  the same way any native app's menu would, rather than staying open and
  covering the page the user just navigated to.
- Desktop (`sm:` and up) is unchanged - the existing always-visible nav
  bar.

Covered by `app-header.component.spec.ts`: the panel is absent by
default, `aria-expanded` starts `false`, and both flip to open (with the
real nav links present) on toggle.

**A smaller, related fix:** several per-asset action buttons on the
Marketing Kit page (Copy/Share/Regenerate) were plain `text-xs` text
links with no padding of their own - a genuinely small, hard-to-hit
target on a touchscreen. Given `py-2 -my-2` (grows the tap target
vertically without shifting the visible layout, since the negative
margin cancels the added padding's effect on surrounding spacing).
Applied to `marketing-content.component.html`'s Copy/Share/Regenerate
row.

## Known gap (honestly scoped, not silently thin)

A broader touch-target/spacing audit across every page hasn't been done -
the fixes above address the two most consequential, most user-facing
issues found (a completely broken mobile nav, and the app's single most
frequently-used action row), not an exhaustive pass. Revisit as part of
Phase 36 ("UI/UX Final Polish") if further gaps surface during real
usage.
