import { readdirSync } from 'node:fs';
import { relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

export const browserTestDir = fileURLToPath(new URL('./browser-tests/', import.meta.url));
export const lanes = ['preflight', 'safe', 'serial'] as const;
export type Lane = typeof lanes[number];
export type BrowserSpec = {
  file: string;
  owner: string;
  lane: Lane;
  requiresDatabase: boolean;
};

// Ownership is independent of execution safety. Admission to safe requires an audit.
// Omitted lane means serial, never automatically parallelize new coverage.
function specs(owner: string, names: string[], lane: Lane = 'serial', requiresDatabase = true): BrowserSpec[] {
  return names.map(name => ({ file: `${name}.spec.ts`, owner, lane, requiresDatabase }));
}

export const browserSpecs: BrowserSpec[] = [
  ...specs('oms', ['sales-documents']),
  ...specs('oms', ['sales-item-picker', 'ship-via'], 'safe'),
  ...specs('pms', ['purchase-documents']),
  ...specs('fms', ['account-picker', 'journal-account-dropdown', 'vendor-bills']),
  ...specs('ims', ['item-measurements']),
  ...specs('mdm', ['customer-tabs'], 'safe'),
  ...specs('wms', ['warehouse']),
  ...specs('operations', ['order-workspace']),
  ...specs('integrations', ['edi-upload', 'edi-workspace', 'vendor-edi']),
  ...specs('business-configuration', ['onboarding']),
  ...specs('processes', ['process-documentation', 'process-drawer', 'process-wizard'], 'safe'),
  ...specs('platform-ui', ['entity-anatomy', 'layout-editor', 'master-records', 'visual-layout-editor']),
  ...specs('platform-ui', ['module-widgets', 'screen-templates'], 'safe'),
  ...specs('platform-ui', ['composition-grid', 'saved-layout'], 'safe', false),
  ...specs('platform', ['events', 'authentication']),
  ...specs('platform', ['configuration', 'llm-management'], 'safe'),
  ...specs('platform', ['diagnostic-toggles', 'diagnostics'], 'safe', false),
  ...specs('documentation', ['api-reference', 'database-reference', 'erd', 'modules', 'viewer'], 'safe'),
  ...specs('shell', ['open-work-queues'], 'preflight'),
  ...specs('shell', ['workspace-navigation']),
  ...specs('shell', ['learning-panel', 'open-work', 'role-picker', 'sidebar-footer'], 'safe'),
  ...specs('shell', ['role-handoff', 'sidebar'], 'safe', false),
];

export const owners = [...new Set(browserSpecs.map(spec => spec.owner))];

export function discoverSpecFiles(directory = browserTestDir): string[] {
  return readdirSync(directory, { recursive: true, withFileTypes: true })
    .filter(entry => entry.isFile() && /\.(spec|test)\.[cm]?[jt]sx?$/.test(entry.name))
    .map(entry => relative(directory, resolve(entry.parentPath, entry.name)).split(sep).join('/'))
    .sort();
}

export function validateManifest(files = discoverSpecFiles(), entries = browserSpecs): void {
  const seen = new Set<string>();
  for (const spec of entries) {
    if (seen.has(spec.file)) throw new Error(`Duplicate browser spec: ${spec.file}`);
    if (!spec.owner || !lanes.includes(spec.lane)) throw new Error(`Invalid browser classification: ${spec.file}`);
    if (!files.includes(spec.file)) throw new Error(`Missing browser spec: ${spec.file}`);
    seen.add(spec.file);
  }
  for (const file of files) {
    if (!seen.has(file)) throw new Error(`Unclassified browser spec: ${file}. Add its owner; default to serial until audited.`);
  }
}

// Keep every owner available in every lane so --project selection stays stable.
// A never-matching regex prevents empty projects from accidentally matching all files.
export function browserProjects(lane?: Lane) {
  return owners.map(name => {
    const files = browserSpecs.filter(spec => spec.owner === name && (!lane || spec.lane === lane));
    const testMatch: (string | RegExp)[] = files.map(spec => `**/${spec.file}`);
    if (testMatch.length === 0) testMatch.push(/$^/);
    return { name, testMatch };
  });
}
