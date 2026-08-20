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
// This points at the same real server + nginx `/api/` proxy the web
// app itself uses (see infrastructure/docker/nginx.conf) - not a
// separate/mock endpoint, and never localhost/127.0.0.1/10.0.2.2.
//
// KNOWN, DOCUMENTED LIMITATION (see docs/ANDROID-APP.md "HTTPS"):
// this production server does not yet have a domain or TLS certificate
// configured, so this is plain HTTP. This is NOT production-secure and
// is called out explicitly, not silently shipped - the Android
// network security config (android/app/src/main/res/xml/network_security_config.xml)
// narrowly allows cleartext ONLY to this one specific host, not
// globally, specifically so this can be swapped to https://realestateai.in
// (or whichever real domain is provisioned) the moment one exists,
// with no other code change required.
export const environment = {
  production: true,
  apiBaseUrl: 'http://89.40.10.190/api',
};
