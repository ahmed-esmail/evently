import { sleep } from 'k6';
import { buildThresholds, getConfig } from './lib/config.js';
import {
  acquireAccessToken,
  checkHealthReady,
  createIdempotentOrder,
  createSummaryHandler,
  getCategories,
  searchEvents,
} from './lib/helpers.js';

const PROFILE = 'spike';
const config = getConfig();

export const options = {
  stages: [
    { duration: '20s', target: 10 },
    { duration: '10s', target: 120 },
    { duration: '1m', target: 120 },
    { duration: '10s', target: 10 },
    { duration: '30s', target: 10 },
    { duration: '10s', target: 0 },
  ],
  thresholds: buildThresholds(PROFILE, ['/health/ready', '/events/search', '/categories']),
  summaryTrendStats: ['avg', 'min', 'med', 'max', 'p(90)', 'p(95)', 'p(99)'],
};

export function setup() {
  const token = acquireAccessToken(config);
  return { token };
}

export default function spikeTest(data) {
  const token = data ? data.token : null;
  const roll = Math.random();

  if (!token) {
    checkHealthReady(config);
    sleep(0.2);
    return;
  }

  if (roll < 0.15) {
    checkHealthReady(config);
  } else if (roll < 0.65) {
    searchEvents(config, token, 1, 15);
  } else if (roll < 0.88) {
    getCategories(config, token);
  } else if (config.enableOrderWrites) {
    createIdempotentOrder(config, token, null, false);
  } else {
    searchEvents(config, token, 1, 15);
  }

  sleep(0.15 + Math.random() * 0.25);
}

export const handleSummary = createSummaryHandler(PROFILE, config.summaryExportPath);
