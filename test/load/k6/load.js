import { sleep } from 'k6';
import { buildThresholds, getConfig } from './lib/config.js';
import {
  acquireAccessToken,
  checkHealthReady,
  createIdempotentOrder,
  createSummaryHandler,
  getCategories,
  registerUser,
  searchEvents,
} from './lib/helpers.js';

const PROFILE = 'load';
const config = getConfig();

export const options = {
  stages: [
    { duration: '30s', target: 10 },
    { duration: '30s', target: 20 },
    { duration: '2m', target: 20 },
    { duration: '30s', target: 0 },
  ],
  thresholds: buildThresholds(PROFILE, [
    '/health/ready',
    '/events/search',
    '/categories',
    '/orders',
  ]),
  summaryTrendStats: ['avg', 'min', 'med', 'max', 'p(90)', 'p(95)', 'p(99)'],
};

export function setup() {
  const token = acquireAccessToken(config);
  return { token };
}

export default function loadTest(data) {
  const token = data ? data.token : null;
  const roll = Math.random();

  if (!token) {
    // Public-only traffic mix when no bearer token is configured.
    if (config.enableUserRegistration && roll < 0.15) {
      registerUser(config);
    } else {
      checkHealthReady(config);
    }
    sleep(0.5);
    return;
  }

  if (roll < 0.15) {
    checkHealthReady(config);
  } else if (roll < 0.6) {
    const page = (Math.floor(Math.random() * 5) % 5) + 1;
    searchEvents(config, token, page, 15);
  } else if (roll < 0.85) {
    getCategories(config, token);
  } else if (config.enableOrderWrites) {
    createIdempotentOrder(config, token, null, Math.random() < 0.35);
  } else if (config.enableUserRegistration) {
    registerUser(config);
  } else {
    searchEvents(config, token, 1, 15);
  }

  sleep(0.5 + Math.random() * 0.5);
}

export const handleSummary = createSummaryHandler(PROFILE, config.summaryExportPath);
