import { expect, test } from '@playwright/test';

/**
 * Real, live regression test for the reported bug: "every time I close and
 * reopen the app, it asks me to login again." A full page reload is the
 * closest thing a browser-driven E2E test can do to simulate a Capacitor
 * Android app being force-closed and reopened - it destroys and rebuilds
 * the entire Angular application (including AuthService.initialize()'s
 * provideAppInitializer, the actual fix - see app.config.ts), while
 * whatever the app persisted to storage survives, exactly like an Android
 * WebView surviving a process kill. No layer here is mocked - a real
 * browser, the real Angular app, the real backend API, a real database.
 */
test.describe('session persistence', () => {
  test('a restored session skips Login on reopen; explicit logout does not restore', async ({ page }) => {
    const unique = Date.now();
    const email = `e2e-session-${unique}@ahmedabadproperty.test`;

    // --- Register a brand-new real account (this also logs it in) ---
    await page.goto('/register');
    await page.getByPlaceholder('Ahmedabad Property Solutions').fill(`E2E Session Agency ${unique}`);
    await page.locator('input[formcontrolname="firstName"]').fill('Ravi');
    await page.locator('input[formcontrolname="lastName"]').fill('Patel');
    await page.locator('input[formcontrolname="email"]').fill(email);
    await page.locator('input[formcontrolname="password"]').fill('Passw0rd123');
    await page.getByRole('button', { name: 'Create Workspace' }).click();
    await expect(page).toHaveURL(/\/dashboard/);

    // --- "Close and reopen the app": a full reload, not a client-side
    // navigation - this is the actual scenario that was broken. ---
    await page.reload();
    await expect(page).toHaveURL(/\/dashboard/);
    await expect(page.getByRole('button', { name: 'Sign out' })).toBeVisible();

    // --- Reopening again after that must still work (force-close twice,
    // in the user's own reproduction steps) ---
    await page.reload();
    await expect(page).toHaveURL(/\/dashboard/);

    // --- Directly visiting /login while a session is restored must never
    // show the Login form again - it redirects straight back. ---
    await page.goto('/login');
    await expect(page).toHaveURL(/\/dashboard/);

    // --- Explicit logout ---
    await page.getByRole('button', { name: 'Sign out' }).click();
    await expect(page).toHaveURL(/\/login/);

    // --- "Close and reopen" after logout must show Login again - the
    // session must never be silently restored after an explicit logout. ---
    await page.reload();
    await expect(page).toHaveURL(/\/login/);

    // --- Nor can Back-button/direct navigation reach a protected page. ---
    await page.goto('/dashboard');
    await expect(page).toHaveURL(/\/login/);
  });
});
