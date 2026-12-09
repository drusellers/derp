// Offline project-reference audit only. Runtime module meaning belongs to C# IModule definitions.
import { execFileSync } from 'node:child_process';
import { mkdir, readFile, readdir, writeFile } from 'node:fs/promises';
import { dirname, join, relative, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const ignored = new Set(['bin', 'obj', 'node_modules', '.git', '.idea', 'dist', 'test-results', 'playwright-report']);
function evaluate(project, configuration) {
  const result = JSON.parse(execFileSync('dotnet', [
    'msbuild', project, '-nologo', '-verbosity:quiet', `-property:Configuration=${configuration}`,
    '-getProperty:Description,AssemblyName', '-getItem:ProjectReference',
  ], { encoding: 'utf8', maxBuffer: 4 * 1024 * 1024 }));
  return { name: result.Properties.AssemblyName, description: result.Properties.Description,
    references: (result.Items.ProjectReference ?? []).map(reference => reference.FullPath) };
}

/** Actual source/build facts, deliberately no inferred module keys, subsystem identity or runtime capabilities. */
export async function buildCatalog(sourceRoot, configuration = 'Debug', evaluateProject = evaluate) {
  const root = resolve(sourceRoot);
  const projects = [];
  async function discover(directory) {
    const entries = await readdir(directory, { withFileTypes: true });
    const files = entries.filter(entry => entry.isFile() && entry.name.endsWith('.csproj'));
    if (files.length > 1) throw new Error(`Expected one project per directory: ${directory}`);
    if (files.length === 1) { projects.push(join(directory, files[0].name)); return; }
    for (const entry of entries)
      if (entry.isDirectory() && !ignored.has(entry.name)) await discover(join(directory, entry.name));
  }
  await discover(root);
  projects.sort((a, b) => a.localeCompare(b, 'en'));
  const evaluated = projects.map(project => ({ project, ...evaluateProject(project, configuration) }));
  const names = new Map(evaluated.map(project => [resolve(project.project), project.name]));
  if (new Set(names.values()).size !== projects.length) throw new Error('Duplicate module assembly name');
  return evaluated.map(({ project, name, description, references }) => {
    if (!name?.trim()) throw new Error(`Missing AssemblyName in ${project}`);
    if (!description?.trim()) throw new Error(`Missing <Description> in ${project}`);
    const sourcePath = relative(root, project).split('\\').join('/');
    const dependencies = references.map(reference => {
      const dependency = names.get(resolve(dirname(project), reference));
      if (!dependency) throw new Error(`Project reference outside the catalog: ${reference}`);
      return dependency;
    });
    return { name, description: description.trim(), category: sourcePath.split('/')[0], sourcePath,
      dependencyKind: 'evaluated-project-reference', dependencies: [...new Set(dependencies)].sort() };
  }).sort((a, b) => a.name.localeCompare(b.name, 'en'));
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  const [sourceRoot, destination, configuration = 'Debug'] = process.argv.slice(2);
  if (!sourceRoot || !destination) throw new Error('Usage: node module-catalog.mjs SOURCE_ROOT AUDIT_OUTPUT [CONFIGURATION]');
  const output = JSON.stringify(await buildCatalog(sourceRoot, configuration), null, 2) + '\n';
  await mkdir(dirname(destination), { recursive: true });
  const previous = await readFile(destination, 'utf8').catch(error => {
    if (error.code !== 'ENOENT') throw error;
    return null;
  });
  if (previous !== output) await writeFile(destination, output);
}
