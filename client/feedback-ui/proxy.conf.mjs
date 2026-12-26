// Proxy for `ng serve`. The browser only talks to this web server, which forwards every /api call to the
// API gateway; the gateway checks the login token and the rate limits and sends each call to the right
// microservice. One address for the browser, so no CORS.
// The gateway's address is read from its own Properties/launchSettings.json (applicationUrl), so a port
// changed there is picked up here too. The website's own port is in angular.json (serve > options > port).
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const launchSettings = fileURLToPath(new URL('../../src/Gateway/ApiGateway/Properties/launchSettings.json', import.meta.url));

// The first http:// address in applicationUrl (it may also list an https:// one).
const match = readFileSync(launchSettings, 'utf8').match(/"applicationUrl"\s*:\s*"[^"]*?(http:\/\/[^";\s]+)/);
if (!match) throw new Error(`No http:// applicationUrl found in ${launchSettings}`);

export default {
  // xfwd adds X-Forwarded-For so the gateway sees the real client address (used for rate limiting).
  '/api': { target: match[1], secure: false, changeOrigin: true, xfwd: true, logLevel: 'warn' },
};
