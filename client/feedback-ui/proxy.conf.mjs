// Proxy for `ng serve` (started by start.bat). The browser only talks to this web server, which forwards
// each /api call straight to the microservice that owns it - so there is one address and no CORS.
// Ports follow IDENTITY_PORT / FEEDBACK_PORT / ANALYTICS_PORT from .env (defaults 18101-18103).
const identity = `http://localhost:${process.env.IDENTITY_PORT || '18101'}`;
const feedback = `http://localhost:${process.env.FEEDBACK_PORT || '18102'}`;
const analytics = `http://localhost:${process.env.ANALYTICS_PORT || '18103'}`;

// xfwd adds X-Forwarded-For so the services see the real client address (used for rate limiting).
const route = (target) => ({ target, secure: false, changeOrigin: true, xfwd: true, logLevel: 'warn' });

export default {
  '/api/auth': route(identity),
  '/api/users': route(identity),
  '/api/feedback': route(feedback),
  '/api/stores': route(feedback),
  '/api/lookups': route(feedback),
  '/api/analytics': route(analytics),
};
