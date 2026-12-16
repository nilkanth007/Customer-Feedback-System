/** Production configuration. The SPA is expected to be served from the same origin as the API (a reverse proxy forwards /api). */
export const environment = {
  production: true,
  /** Base URL of the API; empty = same origin. */
  apiBaseUrl: '',
};
