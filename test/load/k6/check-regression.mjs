#!/usr/bin/env node
/**
 * Zero-dependency Node.js (>=18) performance regression checker for Evently k6 summaries.
 *
 * Usage:
 *   node test/load/k6/check-regression.mjs \
 *     --summary test/load/results/load-summary.json \
 *     --profile load \
 *     [--baselines test/load/k6/baselines.json] \
 *     [--markdown test/load/results/regression-report.md]
 */

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);

function parseArgs(argv) {
  const args = {
    summary: '',
    profile: '',
    baselines: path.join(__dirname, 'baselines.json'),
    markdown: '',
  };

  for (let i = 0; i < argv.length; i += 1) {
    const token = argv[i];
    const next = argv[i + 1];
    switch (token) {
      case '--summary':
      case '-s':
        args.summary = next || '';
        i += 1;
        break;
      case '--profile':
      case '-p':
        args.profile = next || '';
        i += 1;
        break;
      case '--baselines':
      case '-b':
        args.baselines = next || args.baselines;
        i += 1;
        break;
      case '--markdown':
      case '-m':
        args.markdown = next || '';
        i += 1;
        break;
      case '--help':
      case '-h':
        printUsage();
        process.exit(0);
      default:
        throw new Error(`Unknown argument: ${token}`);
    }
  }

  return args;
}

function printUsage() {
  console.log(`Usage:
  node test/load/k6/check-regression.mjs --summary <path> --profile <smoke|load|stress|spike> [--baselines <path>] [--markdown <path>]`);
}

function readJsonFile(filePath, label) {
  if (!fs.existsSync(filePath)) {
    throw new Error(`${label} file not found: ${filePath}`);
  }
  return JSON.parse(fs.readFileSync(filePath, 'utf8'));
}

function extractMetricStat(metrics, metricName, statKey) {
  const metric = metrics && metrics[metricName];
  if (!metric) {
    return null;
  }
  const source = metric.values || metric;
  const val = source[statKey];
  return typeof val === 'number' && Number.isFinite(val) ? val : null;
}

function extractOverallMetrics(summary) {
  if (summary.overall && typeof summary.overall === 'object') {
    return {
      p50Ms: summary.overall.p50Ms ?? null,
      p95Ms: summary.overall.p95Ms ?? null,
      p99Ms: summary.overall.p99Ms ?? null,
      errorRate: summary.overall.errorRate ?? null,
      rps: summary.overall.rps ?? null,
    };
  }

  const metrics = summary.metrics || {};
  return {
    p50Ms: extractMetricStat(metrics, 'http_req_duration', 'med'),
    p95Ms: extractMetricStat(metrics, 'http_req_duration', 'p(95)'),
    p99Ms: extractMetricStat(metrics, 'http_req_duration', 'p(99)'),
    errorRate:
      extractMetricStat(metrics, 'http_req_failed', 'rate') ??
      extractMetricStat(metrics, 'http_req_failed', 'value'),
    rps: extractMetricStat(metrics, 'http_reqs', 'rate'),
  };
}

function extractRouteMetrics(summary) {
  const routes = {};

  if (summary.routes && typeof summary.routes === 'object') {
    for (const [routeKey, values] of Object.entries(summary.routes)) {
      routes[routeKey] = {
        p50Ms: values.p50Ms ?? null,
        p95Ms: values.p95Ms ?? null,
        p99Ms: values.p99Ms ?? null,
      };
    }
  }

  const metrics = summary.metrics || {};
  for (const [metricName, metricObj] of Object.entries(metrics)) {
    const match = /^http_req_duration\{route:(.+)\}$/.exec(metricName);
    if (!match) {
      continue;
    }
    const routeKey = match[1];
    if (!routes[routeKey]) {
      const source = metricObj.values || metricObj;
      routes[routeKey] = {
        p50Ms: typeof source.med === 'number' ? source.med : null,
        p95Ms: typeof source['p(95)'] === 'number' ? source['p(95)'] : null,
        p99Ms: typeof source['p(99)'] === 'number' ? source['p(99)'] : null,
      };
    }
  }

  return routes;
}

function evaluateLatency(scope, metricLabel, baselineMs, actualMs, maxRegressionPercent) {
  const limitMs = baselineMs * (1 + maxRegressionPercent / 100);
  if (actualMs === null) {
    return {
      scope,
      metric: metricLabel,
      baseline: `${baselineMs.toFixed(1)} ms`,
      limit: `<= ${limitMs.toFixed(1)} ms`,
      actual: 'n/a',
      delta: 'n/a',
      status: 'SKIP',
      failed: false,
    };
  }

  const deltaPct = baselineMs > 0 ? ((actualMs - baselineMs) / baselineMs) * 100 : 0;
  const failed = actualMs > limitMs;
  return {
    scope,
    metric: metricLabel,
    baseline: `${baselineMs.toFixed(1)} ms`,
    limit: `<= ${limitMs.toFixed(1)} ms`,
    actual: `${actualMs.toFixed(1)} ms`,
    delta: `${deltaPct >= 0 ? '+' : ''}${deltaPct.toFixed(1)}%`,
    status: failed ? 'FAIL' : 'PASS',
    failed,
  };
}

function evaluateErrorRate(scope, maxErrorRate, actualRate) {
  if (actualRate === null) {
    return {
      scope,
      metric: 'errorRate',
      baseline: `${(maxErrorRate * 100).toFixed(2)}%`,
      limit: `<= ${(maxErrorRate * 100).toFixed(2)}%`,
      actual: 'n/a',
      delta: 'n/a',
      status: 'SKIP',
      failed: false,
    };
  }

  const deltaPp = (actualRate - maxErrorRate) * 100;
  const failed = actualRate > maxErrorRate;
  return {
    scope,
    metric: 'errorRate',
    baseline: `${(maxErrorRate * 100).toFixed(2)}%`,
    limit: `<= ${(maxErrorRate * 100).toFixed(2)}%`,
    actual: `${(actualRate * 100).toFixed(2)}%`,
    delta: `${deltaPp >= 0 ? '+' : ''}${deltaPp.toFixed(2)} pp`,
    status: failed ? 'FAIL' : 'PASS',
    failed,
  };
}

function evaluateMinRps(scope, minRps, actualRps, maxRegressionPercent) {
  const minAllowed = minRps * (1 - maxRegressionPercent / 100);
  if (actualRps === null || minRps <= 0) {
    return {
      scope,
      metric: 'rps',
      baseline: `${minRps.toFixed(1)} req/s`,
      limit: `>= ${minAllowed.toFixed(1)} req/s`,
      actual: actualRps === null ? 'n/a' : `${actualRps.toFixed(2)} req/s`,
      delta: 'n/a',
      status: 'SKIP',
      failed: false,
    };
  }

  const deltaPct = ((actualRps - minRps) / minRps) * 100;
  const failed = actualRps < minAllowed;
  return {
    scope,
    metric: 'rps',
    baseline: `${minRps.toFixed(1)} req/s`,
    limit: `>= ${minAllowed.toFixed(1)} req/s`,
    actual: `${actualRps.toFixed(2)} req/s`,
    delta: `${deltaPct >= 0 ? '+' : ''}${deltaPct.toFixed(1)}%`,
    status: failed ? 'FAIL' : 'PASS',
    failed,
  };
}

function renderMarkdownTable(profileName, rows, failures) {
  const lines = [
    `### Performance Regression Report (${profileName})`,
    '',
    `Status: **${failures.length === 0 ? 'PASSED' : `FAILED (${failures.length} regression${failures.length === 1 ? '' : 's'})`}**`,
    '',
    '| Scope | Metric | Baseline | Allowed Limit | Actual | Delta | Status |',
    '| :--- | :--- | ---: | ---: | ---: | ---: | :---: |',
  ];

  for (const row of rows) {
    lines.push(
      `| \`${row.scope}\` | ${row.metric} | ${row.baseline} | ${row.limit} | ${row.actual} | ${row.delta} | ${row.status} |`
    );
  }

  lines.push('');
  return lines.join('\n');
}

function renderConsoleTable(profileName, rows, failures) {
  const headers = ['Scope', 'Metric', 'Baseline', 'Allowed Limit', 'Actual', 'Delta', 'Status'];
  const keys = ['scope', 'metric', 'baseline', 'limit', 'actual', 'delta', 'status'];
  const widths = keys.map((k, idx) =>
    Math.max(headers[idx].length, ...rows.map((r) => String(r[k]).length))
  );

  const formatRow = (cols) =>
    cols.map((c, idx) => String(c).padEnd(widths[idx])).join(' | ');

  const divider = widths.map((w) => '-'.repeat(w)).join('-+-');
  const lines = [
    `Performance Regression Report [profile=${profileName}]`,
    divider,
    formatRow(headers),
    divider,
    ...rows.map((r) => formatRow(keys.map((k) => r[k]))),
    divider,
    failures.length === 0
      ? 'RESULT: PASS (no performance regressions detected)'
      : `RESULT: FAIL (${failures.length} performance regression${failures.length === 1 ? '' : 's'} detected)`,
  ];

  return lines.join('\n');
}

function main() {
  const args = parseArgs(process.argv.slice(2));
  if (!args.summary || !args.profile) {
    printUsage();
    process.exit(2);
  }

  const baselinesDoc = readJsonFile(args.baselines, 'Baselines');
  const profileBaseline = baselinesDoc.profiles?.[args.profile];
  if (!profileBaseline) {
    throw new Error(
      `Profile "${args.profile}" not found in ${args.baselines}. Available: ${Object.keys(baselinesDoc.profiles || {}).join(', ')}`
    );
  }

  const summary = readJsonFile(args.summary, 'k6 summary');
  const overall = extractOverallMetrics(summary);
  const routeMetrics = extractRouteMetrics(summary);
  const maxReg = profileBaseline.maxRegressionPercent ?? 0;

  const rows = [
    evaluateLatency(`profile:${args.profile}`, 'p50Ms', profileBaseline.p50Ms, overall.p50Ms, maxReg),
    evaluateLatency(`profile:${args.profile}`, 'p95Ms', profileBaseline.p95Ms, overall.p95Ms, maxReg),
    evaluateLatency(`profile:${args.profile}`, 'p99Ms', profileBaseline.p99Ms, overall.p99Ms, maxReg),
    evaluateErrorRate(`profile:${args.profile}`, profileBaseline.maxErrorRate, overall.errorRate),
    evaluateMinRps(`profile:${args.profile}`, profileBaseline.minRps, overall.rps, maxReg),
  ];

  for (const [routeKey, actualRoute] of Object.entries(routeMetrics)) {
    const routeBaseline = baselinesDoc.routes?.[routeKey];
    if (!routeBaseline) {
      continue;
    }
    const routeMaxReg = routeBaseline.maxRegressionPercent ?? maxReg;
    rows.push(
      evaluateLatency(`route:${routeKey}`, 'p50Ms', routeBaseline.p50Ms, actualRoute.p50Ms, routeMaxReg),
      evaluateLatency(`route:${routeKey}`, 'p95Ms', routeBaseline.p95Ms, actualRoute.p95Ms, routeMaxReg),
      evaluateLatency(`route:${routeKey}`, 'p99Ms', routeBaseline.p99Ms, actualRoute.p99Ms, routeMaxReg)
    );
  }

  const failures = rows.filter((r) => r.failed);
  console.log(renderConsoleTable(args.profile, rows, failures));

  if (args.markdown) {
    const md = renderMarkdownTable(args.profile, rows, failures);
    fs.mkdirSync(path.dirname(path.resolve(args.markdown)), { recursive: true });
    fs.writeFileSync(args.markdown, md, 'utf8');
  }

  process.exit(failures.length === 0 ? 0 : 1);
}

try {
  main();
} catch (error) {
  console.error(`[check-regression] Error: ${error.message}`);
  process.exit(2);
}
