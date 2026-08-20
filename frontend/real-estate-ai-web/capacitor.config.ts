import type { CapacitorConfig } from '@capacitor/cli';

/**
 * Packages the existing production Angular app (frontend/real-estate-ai-web)
 * for Android via Capacitor - see docs/ANDROID-APP.md. webDir must point at
 * the *Capacitor* build's output (`npm run build:capacitor`, which uses
 * environment.capacitor.ts's real, absolute production API URL - Capacitor's
 * WebView serves from its own local scheme, not the real server's origin, so
 * the relative '/api' the real web deployment relies on wouldn't resolve).
 * No UI, routing, or component code differs from the real web app - this is
 * the same Angular application, not a separate build.
 */
const config: CapacitorConfig = {
  appId: 'com.realestateai.india',
  appName: 'RealEstateAI',
  webDir: 'dist/real-estate-ai-web/browser',
};

export default config;
