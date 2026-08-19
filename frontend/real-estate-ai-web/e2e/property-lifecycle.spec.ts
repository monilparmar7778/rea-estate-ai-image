import { expect, test } from '@playwright/test';

/**
 * Phase 32 ("Testing/E2E"): the real, full-stack journey - a real browser
 * driving the real Angular app, against the real backend API and a real
 * Postgres database. No layer here is mocked, unlike RealEstateAI.Tests
 * (real DB, but no browser) or the Karma specs (real components, but
 * HttpTestingController mocks every HTTP call). This is the one test
 * layer that proves the actual frontend and actual backend agree with
 * each other over the wire - a contract mismatch (a renamed field, a
 * changed status code) would pass every other test in this repo and only
 * fail here.
 */
test.describe('property lifecycle', () => {
  test('register, create a property, publish it, and see the real content on its public page', async ({ page, browser }) => {
    const unique = Date.now();
    const email = `e2e-${unique}@ahmedabadproperty.test`;

    // --- Register a brand-new real account ---
    await page.goto('/register');
    await page.getByPlaceholder('Ahmedabad Property Solutions').fill(`E2E Test Agency ${unique}`);
    await page.locator('input[formcontrolname="firstName"]').fill('Ravi');
    await page.locator('input[formcontrolname="lastName"]').fill('Patel');
    await page.locator('input[formcontrolname="email"]').fill(email);
    await page.locator('input[formcontrolname="password"]').fill('Passw0rd123');
    await page.getByRole('button', { name: 'Create Workspace' }).click();

    // A real registration redirects into the authenticated app shell.
    await expect(page).toHaveURL(/\/dashboard/);

    // --- Create a real property ---
    await page.goto('/properties/new');
    const title = `E2E 3 BHK Apartment ${unique}`;
    await page.locator('input[formcontrolname="title"]').fill(title);
    await page.locator('select[formcontrolname="propertyType"]').selectOption('Apartment');
    await page.locator('select[formcontrolname="transactionType"]').selectOption('Sale');
    await page.locator('input[formcontrolname="bhk"]').fill('3');
    await page.locator('input[formcontrolname="price"]').fill('12500000');
    await page.locator('input[formcontrolname="area"]').fill('1650');
    await page.locator('select[formcontrolname="areaUnit"]').selectOption('SqFt');
    await page.locator('input[formcontrolname="city"]').fill('Ahmedabad');
    await page.locator('input[formcontrolname="locality"]').fill('Satellite');
    await page.getByRole('button', { name: 'Add Property' }).click();

    // A real creation redirects to the new property's own detail page.
    await expect(page).toHaveURL(/\/properties\/[0-9a-f-]{36}$/);
    await expect(page.getByRole('heading', { name: title })).toBeVisible();

    // --- Publish it ---
    await page.getByRole('button', { name: 'Publish' }).click();
    await expect(page.getByRole('button', { name: 'Unpublish' })).toBeVisible();
    const publicLink = page.getByRole('link', { name: /View public page/ });
    await expect(publicLink).toBeVisible();
    const publicHref = await publicLink.getAttribute('href');
    expect(publicHref).toContain('/property/');

    // --- View the real public page, as a genuinely separate anonymous
    // visitor (a fresh browser context - no auth token, no cookies from
    // the agent's own session) ---
    const anonymousContext = await browser.newContext();
    const publicPage = await anonymousContext.newPage();
    await publicPage.goto(publicHref!);

    await expect(publicPage.getByRole('heading', { name: title })).toBeVisible();
    await expect(publicPage.getByText('Ahmedabad')).toBeVisible();
    await expect(publicPage.getByText('Satellite')).toBeVisible();

    await anonymousContext.close();
  });

  test('an unauthenticated visitor is redirected to /login for any authenticated route', async ({ page }) => {
    await page.goto('/properties');

    await expect(page).toHaveURL(/\/login/);
  });
});
