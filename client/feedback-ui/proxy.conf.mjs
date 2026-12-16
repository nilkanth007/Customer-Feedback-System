// Development proxy for `ng serve`: browser calls to /api go to the API gateway,
// so the app and the API share one origin (no CORS needed).
// The gateway port follows GATEWAY_PORT (set from .env by start-dev.bat), default 18100.
const gatewayPort = process.env.GATEWAY_PORT || '18100';

export default {
  '/api': {
    target: `http://localhost:${gatewayPort}`,
    secure: false,
    changeOrigin: true,
    logLevel: 'warn',
  },
};
