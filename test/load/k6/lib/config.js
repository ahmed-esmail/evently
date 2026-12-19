/**
 * Shared configuration, baseline loader, and threshold builder for Evently k6 tests.
 */

const BASELINES = JSON.parse(open('../baselines.json'));

function parseBoolean(value, fallback = false) {
  if (value === undefined || value === null || value === '') {
    return fallback;
  }
  return ['1', 'true', 'yes', 'on'].includes(String(value).trim().toLowerCase());
}

export function getConfig() {
  const baseUrl = (__ENV.BASE_URL || 'http://localhost:5000').replace(/\/+$/, '');
  const apiVersion = __ENV.API_VERSION || '1';

  return {
    baseUrl,
    apiVersion,
    authToken: __ENV.AUTH_TOKEN || '',
    keycloakTokenUrl:
      __ENV.KEYCLOAK_TOKEN_URL ||
      'http://localhost:18080/realms/evently/protocol/openid-connect/token',
    keycloakClientId: __ENV.KEYCLOAK_CLIENT_ID || 'evently-public-client',
    keycloakClientSecret: __ENV.KEYCLOAK_CLIENT_SECRET || '',
    keycloakUsername: __ENV.KEYCLOAK_USERNAME || '',
    keycloakPassword: __ENV.KEYCLOAK_PASSWORD || '',
    summaryExportPath: __ENV.SUMMARY_EXPORT_PATH || '',
    enableOrderWrites: parseBoolean(__ENV.ENABLE_ORDER_WRITES, false),
    enableUserRegistration: parseBoolean(__ENV.ENABLE_USER_REGISTRATION, false),
    acceptRateLimitStatus: parseBoolean(__ENV.ACCEPT_RATE_LIMIT_STATUS, false),
    requestTimeout: __ENV.REQUEST_TIMEOUT || '15s',
  };
}

export function getAllBaselines() {
  return BASELINES;
}

export function loadBaseline(profileName) {
  const profile = BASELINES.profiles[profileName];
  if (!profile) {
    throw new Error(
      `Unknown load test profile "${profileName}". Available profiles: ${Object.keys(BASELINES.profiles).join(', ')}`
    );
  }
  return profile;
}

export function getRouteBaseline(routeKey) {
  const route = BASELINES.routes[routeKey];
  if (!route) {
    throw new Error(
      `Unknown route baseline "${routeKey}". Available routes: ${Object.keys(BASELINES.routes).join(', ')}`
    );
  }
  return route;
}

function allowedLatency(baseMs, maxRegressionPercent) {
  return Math.round(baseMs * (1 + maxRegressionPercent / 100));
}

/**
 * Builds k6 threshold rules from baselines.json for a given profile and optional route subset.
 */
export function buildThresholds(profileName, routeKeys = []) {
  const profile = loadBaseline(profileName);
  const regressionPct = profile.maxRegressionPercent || 0;

  const thresholds = {
    http_req_duration: [
      `p(50)<${allowedLatency(profile.p50Ms, regressionPct)}`,
      `p(95)<${allowedLatency(profile.p95Ms, regressionPct)}`,
      `p(99)<${allowedLatency(profile.p99Ms, regressionPct)}`,
    ],
    http_req_failed: [`rate<${profile.maxErrorRate}`],
    evently_business_errors: [`rate<${profile.maxErrorRate}`],
  };

  for (const routeKey of routeKeys) {
    const route = BASELINES.routes[routeKey];
    if (!route) {
      continue;
    }
    const routeRegPct = route.maxRegressionPercent || regressionPct;
    thresholds[`http_req_duration{route:${routeKey}}`] = [
      `p(50)<${allowedLatency(route.p50Ms, routeRegPct)}`,
      `p(95)<${allowedLatency(route.p95Ms, routeRegPct)}`,
      `p(99)<${allowedLatency(route.p99Ms, routeRegPct)}`,
    ];
  }

  return thresholds;
}
