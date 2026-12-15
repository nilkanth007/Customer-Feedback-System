/** Production configuration. The SPA is served behind the same origin as the API gateway (nginx proxies /api). */
export const environment = {
  production: true,
  /** Base URL of the API gateway; empty = same origin. */
  apiBaseUrl: '',
};
