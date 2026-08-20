// Used only for the Android (Capacitor) build - see angular.json's
// "capacitor" configuration and capacitor.config.ts's webDir.
//
// Capacitor's WebView serves the bundled app from its own local scheme
// (https://localhost on Android by default), never from the real
// server's own origin - so, unlike environment.ts's relative '/api'
// (which works for the real web deployment because nginx proxies /api
// on the same origin as the page itself), the Android build needs a
// real, absolute URL to the actual production backend.
//
// A real domain (anylazer.in) and a real Let's Encrypt certificate now
// exist (see docs/DEPLOYMENT.md) - this points at the real HTTPS
// origin, not the bare IP. Using the IP here was a real, confirmed bug:
// once HTTPS was configured, nginx's plain-HTTP listener started
// redirecting every request (including /api/*) to https://<host>, and
// a certificate for anylazer.in does not - and never will - validate
// for the IP address itself, so every API call from the app failed
// TLS validation before ever reaching the backend. Never
// localhost/127.0.0.1/10.0.2.2, and never the bare IP again.
export const environment = {
  production: true,
  apiBaseUrl: 'https://anylazer.in/api',
};
