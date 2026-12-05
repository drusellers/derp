import { execFileSync } from 'node:child_process';
import { mkdir, readFile, readdir, writeFile } from 'node:fs/promises';
import { dirname, join, relative, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const ignored = new Set(['bin', 'obj', 'node_modules', '.git', '.idea', 'dist', 'test-results', 'playwright-report']);
const stableKey = /^[a-z][a-z0-9]*(?:-[a-z0-9]+)*$/;
const moduleKey = name => name.replace(/^DERP\./, '').replace(/([a-z0-9])([A-Z])/g, '$1-$2').toLowerCase();

function evaluate(project, configuration) {
  // Evaluate MSBuild, not XML or compiler-pruned assembly references. Includes unhosted modules.
  const result = JSON.parse(execFileSync('dotnet', [
    'msbuild', project, '-nologo', '-verbosity:quiet', `-property:Configuration=${configuration}`,
    '-getProperty:Description,AssemblyName', '-getItem:ProjectReference',
  ], { encoding: 'utf8', maxBuffer: 4 * 1024 * 1024 }));
  return { name: result.Properties.AssemblyName, description: result.Properties.Description,
    references: (result.Items.ProjectReference ?? []).map(reference => reference.FullPath) };
}

export async function buildCatalog(sourceRoot, configuration = 'Debug', evaluateProject = evaluate) {
  const root = resolve(sourceRoot);
  const subsystems = JSON.parse(await readFile(join(root, 'subsystems/catalog.json'), 'utf8'));
  const membership = new Map();
  const subsystemKeys = new Set();
  const moduleKeys = new Set();
  if (!Array.isArray(subsystems)) throw new Error('Subsystem catalog must be an array');
  for (const subsystem of subsystems) {
    if (!stableKey.test(subsystem.key) || subsystemKeys.has(subsystem.key) || !subsystem.name?.trim()
      || !Array.isArray(subsystem.modules) || subsystem.modules.length === 0)
      throw new Error(`Invalid or duplicate subsystem: ${subsystem.key}`);
    subsystemKeys.add(subsystem.key);
    for (const module of subsystem.modules) {
      if (!stableKey.test(module.key) || moduleKeys.has(module.key) || !/^DERP\.[A-Za-z][A-Za-z0-9]*$/.test(module.assembly)
        || membership.has(module.assembly)) throw new Error(`Invalid or duplicate subsystem module: ${module.assembly}`);
      moduleKeys.add(module.key);
      membership.set(module.assembly, { key: module.key, subsystem: { key: subsystem.key, name: subsystem.name } });
    }
  }
  const projects = [];
  async function discover(directory) {
    const entries = await readdir(directory, { withFileTypes: true });
    const projectFiles = entries.filter(entry => entry.isFile() && entry.name.endsWith('.csproj'));
    if (projectFiles.length > 1) throw new Error(`Expected one project per directory: ${directory}`);
    if (projectFiles.length === 1) { projects.push(join(directory, projectFiles[0].name)); return; }
    for (const entry of entries)
      if (entry.isDirectory() && !ignored.has(entry.name)) await discover(join(directory, entry.name));
  }
  await discover(root);
  projects.sort((a, b) => a.localeCompare(b, 'en'));
  const evaluated = projects.map(project => ({ project, ...evaluateProject(project, configuration) }));
  const names = new Map(evaluated.map(project => [resolve(project.project), project.name]));
  if (new Set(names.values()).size !== projects.length) throw new Error('Duplicate module assembly name');
  const seenMembers = new Set();
  const seenKeys = new Set();
  const catalog = evaluated.map(({ project, name, description, references }) => {
    if (!description?.trim()) throw new Error(`Missing <Description> in ${project}`);
    const path = relative(root, project).split(/[\\/]/);
    const member = membership.get(name);
    if (path[0] === 'subsystems' && (!member || member.subsystem.key !== path[1])
      || member && (path[0] !== 'subsystems' || path[1] !== member.subsystem.key))
      throw new Error(`Subsystem membership does not match source location: ${name}`);
    if (member) seenMembers.add(name);
    const key = member?.key ?? moduleKey(name);
    if (!stableKey.test(key) || seenKeys.has(key)) throw new Error(`Invalid or duplicate module key: ${key}`);
    seenKeys.add(key);
    const dependencies = references.map(reference => {
      const dependency = names.get(resolve(dirname(project), reference));
      if (!dependency) throw new Error(`Project reference outside the catalog: ${reference}`);
      return dependency;
    });
    return { key, name, description: description.trim(), category: path[0], subsystem: member?.subsystem ?? null,
      dependencies: [...new Set(dependencies)].sort() };
  }).sort((a, b) => a.name.localeCompare(b.name, 'en'));
  for (const name of membership.keys())
    if (!seenMembers.has(name)) throw new Error(`Subsystem module has no source project: ${name}`);
  return catalog;
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  const [sourceRoot, destination, configuration = 'Debug'] = process.argv.slice(2);
  if (!sourceRoot || !destination) throw new Error('Usage: node module-catalog.mjs SOURCE_ROOT OUTPUT [CONFIGURATION]');
  const output = JSON.stringify(await buildCatalog(sourceRoot, configuration), null, 2) + '\n';
  await mkdir(dirname(destination), { recursive: true });
  // Avoid rewriting an identical embedded resource on every build.
  const previous = await readFile(destination, 'utf8').catch(error => {
    if (error.code !== 'ENOENT') throw error;
    return null;
  });
  if (previous !== output) await writeFile(destination, output);
}
