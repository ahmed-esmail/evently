import { sleep } from 'k6';
import { buildThresholds, getConfig } from './lib/config.js';
import {
  acquireAccessToken,
  checkHealthLive,
  checkHealthReady,
  createIdempotentOrder,
  createSummaryHandler,
  getCategories,
  searchEvents,
} from './lib/helpers.js';

const PROFILE = 'smoke';
const config = getConfig();

export const options = {
  vus: 2,
  duration: '30s',
  thresholds: buildThresholds(PROFILE, ['/health/ready', '/events/search', '/categories']),
  summaryTrendStats: ['avg', 'min', 'med', 'max', 'p(90)', 'p(95)', 'p(99)'],
};

export function setup() {
  const token = acquireAccessToken(config);
  return { token };
}

export default function smokeTest(data) {
  checkHealthLive(config);
  checkHealthReady(config);

  if (data && data.token) {
    searchEvents(config, data.token, 1, 15);
    getCategories(config, data.token);

    if (config.enableOrderWrites) {
      createIdempotentOrder(config, data.token, null, true);
    }
  }

  sleep(1);
}

export const handleSummary = createSummaryHandler(PROFILE, config.summaryExportPath);
