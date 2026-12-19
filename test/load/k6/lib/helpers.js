import http from 'k6/http';
import { check } from 'k6';
import { Counter, Rate, Trend } from 'k6/metrics';

export const businessErrorRate = new Rate('evently_business_errors');
export const rateLimitedResponses = new Counter('evently_rate_limited_responses');
export const idempotentReplayCount = new Counter('evently_idempotent_replays');
export const routeDurationHealth = new Trend('evently_duration_health_ready', true);
export const routeDurationEventsSearch = new Trend('evently_duration_events_search', true);
export const routeDurationCategories = new Trend('evently_duration_categories', true);
export const routeDurationRegister = new Trend('evently_duration_users_register', true);
export const routeDurationOrders = new Trend('evently_duration_orders', true);

/**
 * Generates an RFC 4122 v4 UUID without external network imports.
 */
export function generateUuidV4() {
  const bytes = [];
  for (let i = 0; i < 16; i += 1) {
    bytes.push(Math.floor(Math.random() * 256));
  }
  bytes[6] = (bytes[6] & 0x0f) | 0x40;
  bytes[8] = (bytes[8] & 0x3f) | 0x80;

  const hex = bytes.map((b) => b.toString(16).padStart(2, '0')).join('');
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}

/**
 * Acquires a bearer token either from AUTH_TOKEN or via Keycloak OIDC password/client_credentials grant.
 * Returns null if no credentials are configured (allowing public/health-only execution).
 */
export function acquireAccessToken(config) {
  if (config.authToken) {
    return config.authToken;
  }

  if (config.keycloakUsername && config.keycloakPassword) {
    const payload = {
      grant_type: 'password',
      client_id: config.keycloakClientId,
      scope: 'email openid',
      username: config.keycloakUsername,
      password: config.keycloakPassword,
    };

    const res = http.post(config.keycloakTokenUrl, payload, {
      headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
      tags: { route: '/auth/token', name: 'keycloak_password_token' },
      timeout: config.requestTimeout,
    });

    if (res.status === 200) {
      const parsed = res.json();
      if (parsed && parsed.access_token) {
        return parsed.access_token;
      }
    }

    console.warn(
      `[auth] Failed to acquire Keycloak password token (status=${res.status}). Authenticated routes will be skipped.`
    );
    return null;
  }

  if (config.keycloakClientSecret) {
    const payload = {
      grant_type: 'client_credentials',
      client_id: config.keycloakClientId,
      client_secret: config.keycloakClientSecret,
      scope: 'openid',
    };

    const res = http.post(config.keycloakTokenUrl, payload, {
      headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
      tags: { route: '/auth/token', name: 'keycloak_client_token' },
      timeout: config.requestTimeout,
    });

    if (res.status === 200) {
      const parsed = res.json();
      if (parsed && parsed.access_token) {
        return parsed.access_token;
      }
    }

    console.warn(
      `[auth] Failed to acquire Keycloak client_credentials token (status=${res.status}). Authenticated routes will be skipped.`
    );
  }

  return null;
}

export function buildHeaders(config, token, extraHeaders = {}) {
  const headers = {
    Accept: 'application/json',
    'Content-Type': 'application/json',
    'X-Api-Version': config.apiVersion,
    ...extraHeaders,
  };

  if (token) {
    headers.Authorization = `Bearer ${token}`;
  }

  return headers;
}

function recordOutcome(res, ok, config) {
  if (res.status === 429) {
    rateLimitedResponses.add(1);
    if (config.acceptRateLimitStatus) {
      businessErrorRate.add(false);
      return true;
    }
  }
  businessErrorRate.add(!ok);
  return ok;
}

export function checkHealthLive(config) {
  const res = http.get(`${config.baseUrl}/health/live`, {
    headers: buildHeaders(config, null),
    tags: { route: '/health/live', name: 'GET /health/live' },
    timeout: config.requestTimeout,
  });

  const ok = check(res, {
    'health/live status is 200': (r) => r.status === 200,
  });
  recordOutcome(res, ok, config);
  return res;
}

export function checkHealthReady(config) {
  const res = http.get(`${config.baseUrl}/health/ready`, {
    headers: buildHeaders(config, null),
    tags: { route: '/health/ready', name: 'GET /health/ready' },
    timeout: config.requestTimeout,
  });

  routeDurationHealth.add(res.timings.duration);
  const ok = check(res, {
    'health/ready status is 200': (r) => r.status === 200,
  });
  recordOutcome(res, ok, config);
  return res;
}

export function searchEvents(config, token, page = 1, pageSize = 15) {
  const url = `${config.baseUrl}/events/search?page=${page}&pageSize=${pageSize}`;
  const res = http.get(url, {
    headers: buildHeaders(config, token),
    tags: { route: '/events/search', name: 'GET /events/search' },
    timeout: config.requestTimeout,
  });

  routeDurationEventsSearch.add(res.timings.duration);
  const ok = check(res, {
    'events/search status is 200': (r) => r.status === 200,
    'events/search has json body': (r) => Boolean(r.body && r.body.length > 0),
  });
  recordOutcome(res, ok, config);
  return res;
}

export function getCategories(config, token) {
  const res = http.get(`${config.baseUrl}/categories`, {
    headers: buildHeaders(config, token),
    tags: { route: '/categories', name: 'GET /categories' },
    timeout: config.requestTimeout,
  });

  routeDurationCategories.add(res.timings.duration);
  const ok = check(res, {
    'categories status is 200': (r) => r.status === 200,
  });
  recordOutcome(res, ok, config);
  return res;
}

export function registerUser(config, uniqueTag) {
  const suffix = uniqueTag || generateUuidV4().slice(0, 12);
  const payload = JSON.stringify({
    email: `loadtest+${suffix}@evently.test`,
    password: 'LoadTestPassword123!',
    firstName: 'Load',
    lastName: 'Tester',
  });

  const res = http.post(`${config.baseUrl}/users/register`, payload, {
    headers: buildHeaders(config, null),
    tags: { route: '/users/register', name: 'POST /users/register' },
    timeout: config.requestTimeout,
  });

  routeDurationRegister.add(res.timings.duration);
  const ok = check(res, {
    'users/register status is 200': (r) => r.status === 200,
  });
  recordOutcome(res, ok, config);
  return res;
}

/**
 * Executes POST /orders with an X-Idempotency-Key GUID header.
 * Optionally replays the exact same key to verify IdempotencyFilter caching behavior.
 */
export function createIdempotentOrder(config, token, idempotencyKey = null, verifyReplay = false) {
  const key = idempotencyKey || generateUuidV4();
  const params = {
    headers: buildHeaders(config, token, {
      'X-Idempotency-Key': key,
    }),
    tags: { route: '/orders', name: 'POST /orders' },
    timeout: config.requestTimeout,
  };

  const firstRes = http.post(`${config.baseUrl}/orders`, null, params);
  routeDurationOrders.add(firstRes.timings.duration);

  const firstOk = check(firstRes, {
    'orders create status is 200 or 400 (empty cart)': (r) =>
      r.status === 200 || r.status === 400,
  });
  recordOutcome(firstRes, firstOk, config);

  if (verifyReplay && firstRes.status === 200) {
    const replayRes = http.post(`${config.baseUrl}/orders`, null, params);
    routeDurationOrders.add(replayRes.timings.duration);

    const replayedHeader =
      replayRes.headers['X-Idempotent-Replayed'] ||
      replayRes.headers['x-idempotent-replayed'] ||
      '';

    if (String(replayedHeader).toLowerCase() === 'true') {
      idempotentReplayCount.add(1);
    }

    const replayOk = check(replayRes, {
      'orders replay returns 200': (r) => r.status === 200,
      'orders replay includes X-Idempotent-Replayed header': () =>
        String(replayedHeader).toLowerCase() === 'true',
    });
    recordOutcome(replayRes, replayOk, config);
    return replayRes;
  }

  return firstRes;
}

function getMetricValue(metrics, name, stat) {
  const metric = metrics && metrics[name];
  if (!metric || !metric.values) {
    return null;
  }
  const value = metric.values[stat];
  return typeof value === 'number' ? value : null;
}

/**
 * Creates a k6 handleSummary function that exports structured JSON for check-regression.mjs
 * and prints a concise console summary.
 */
export function createSummaryHandler(profileName, summaryExportPath) {
  return function handleSummary(data) {
    const metrics = data.metrics || {};
    const summary = {
      profile: profileName,
      timestampUtc: new Date().toISOString(),
      overall: {
        p50Ms: getMetricValue(metrics, 'http_req_duration', 'med'),
        p95Ms: getMetricValue(metrics, 'http_req_duration', 'p(95)'),
        p99Ms: getMetricValue(metrics, 'http_req_duration', 'p(99)'),
        avgMs: getMetricValue(metrics, 'http_req_duration', 'avg'),
        errorRate: getMetricValue(metrics, 'http_req_failed', 'rate'),
        businessErrorRate: getMetricValue(metrics, 'evently_business_errors', 'rate'),
        rps: getMetricValue(metrics, 'http_reqs', 'rate'),
        totalRequests: getMetricValue(metrics, 'http_reqs', 'count'),
      },
      routes: {},
      metrics,
    };

    for (const [metricName, metricObj] of Object.entries(metrics)) {
      const match = /^http_req_duration\{route:(.+)\}$/.exec(metricName);
      if (match && metricObj && metricObj.values) {
        summary.routes[match[1]] = {
          p50Ms: metricObj.values.med ?? null,
          p95Ms: metricObj.values['p(95)'] ?? null,
          p99Ms: metricObj.values['p(99)'] ?? null,
          avgMs: metricObj.values.avg ?? null,
        };
      }
    }

    const p50 = summary.overall.p50Ms !== null ? summary.overall.p50Ms.toFixed(1) : 'n/a';
    const p95 = summary.overall.p95Ms !== null ? summary.overall.p95Ms.toFixed(1) : 'n/a';
    const p99 = summary.overall.p99Ms !== null ? summary.overall.p99Ms.toFixed(1) : 'n/a';
    const errPct =
      summary.overall.errorRate !== null ? (summary.overall.errorRate * 100).toFixed(2) : 'n/a';
    const rps = summary.overall.rps !== null ? summary.overall.rps.toFixed(2) : 'n/a';

    const banner = [
      '',
      `=== Evently k6 Summary [${profileName}] ===`,
      `Requests : ${summary.overall.totalRequests ?? 0} (${rps} req/s)`,
      `Latency  : p50=${p50}ms | p95=${p95}ms | p99=${p99}ms`,
      `Errors   : ${errPct}%`,
      '',
    ].join('\n');

    const outputs = {
      stdout: banner,
    };

    if (summaryExportPath) {
      outputs[summaryExportPath] = JSON.stringify(summary, null, 2);
    }

    return outputs;
  };
}
