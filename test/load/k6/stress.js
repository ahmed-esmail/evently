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

const PROFILE = 'stress';
const config = getConfig();

export const options = {
  stages: [
    { duration: '30s', target: 25 },
    { duration: '1m', target: 60 },
    { duration: '1m', target: 100 },
    { duration: '1m', target: 150 },
    { duration: '1m', target: 150 },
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

export default function stressTest(data) {
  const token = data ? data.token : null;
  const roll = Math.random();

  if (!token) {
    if (config.enableUserRegistration && roll < 0.1) {
      registerUser(config);
    } else {
      checkHealthReady(config);
    }
    sleep(0.2);
    return;
  }

  if (roll < 0.1) {
    checkHealthReady(config);
  } else if (roll < 0.55) {
    searchEvents(config, token, 1, 20);
  } else if (roll < 0.8) {
    getCategories(config, token);
  } else if (config.enableOrderWrites) {
    createIdempotentOrder(config, token, null, Math.random() < 0.25);
  } else {
    searchEvents(config, token, 2, 20);
  }

  sleep(0.2 + Math.random() * 0.3);
}

export const handleSummary = createSummaryHandler(PROFILE, config.summaryExportPath);
