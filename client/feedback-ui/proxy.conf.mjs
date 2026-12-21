// Proxy for `ng serve`. The browser only talks to this web server, which forwards each /api call straight
// to the microservice that owns it - so there is one address and no CORS.
// Each service's address is read from its own Properties/launchSettings.json (applicationUrl), so a port
// changed there is picked up here too. The website's own port is in angular.json (serve > options > port).
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const servicesFolder = fileURLToPath(new URL('../../src/Services/', import.meta.url));

function serviceAddress(service) {
  const file = `${servicesFolder}${service}/${service}.Api/Properties/launchSettings.json`;
  // The first http:// address in applicationUrl (it may also list an https:// one).
  const match = readFileSync(file, 'utf8').match(/"applicationUrl"\s*:\s*"[^"]*?(http:\/\/[^";\s]+)/);
  if (!match) throw new Error(`No http:// applicationUrl found in ${file}`);
  return match[1];
}

// xfwd adds X-Forwarded-For so the services see the real client address (used for rate limiting).
const route = (service) => ({ target: serviceAddress(service), secure: false, changeOrigin: true, xfwd: true, logLevel: 'warn' });

export default {
  '/api/auth': route('Identity'),
  '/api/users': route('Identity'),
  '/api/feedback': route('Feedback'),
  '/api/stores': route('Feedback'),
  '/api/lookups': route('Feedback'),
  '/api/analytics': route('Analytics'),
};
