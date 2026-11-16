import { execFileSync } from 'node:child_process';
import { mkdir, readFile, readdir, writeFile } from 'node:fs/promises';
import { basename, dirname, join, resolve } from 'node:path';

// Evaluate projects, rather than parsing XML or inspecting compiler-pruned assembly references.
// This includes unreferenced modules and respects conditional/imported MSBuild metadata.
const [sourceRoot, destination, configuration = 'Debug'] = process.argv.slice(2);
if (!sourceRoot || !destination) throw new Error('Usage: node module-catalog.mjs SOURCE_ROOT OUTPUT [CONFIGURATION]');
const root = resolve(sourceRoot);
const projects = [];
for (const category of await readdir(root, { withFileTypes: true })) {
  if (!category.isDirectory()) continue;
  for (const directory of await readdir(join(root, category.name), { withFileTypes: true })) {
    if (!directory.isDirectory()) continue;
    const project = join(root, category.name, directory.name, `${directory.name}.csproj`);
    try {
      await readFile(project);
      projects.push({ project, category: category.name });
    } catch (error) {
      if (error.code !== 'ENOENT') throw error;
    }
  }
}
projects.sort((a, b) => a.project.localeCompare(b.project, 'en'));
const names = new Map(projects.map(({ project }) => [resolve(project), basename(project, '.csproj')]));
const catalog = projects.map(({ project, category }) => {
  const evaluated = JSON.parse(execFileSync('dotnet', [
    'msbuild', project, '-nologo', '-verbosity:quiet',
    `-property:Configuration=${configuration}`, '-getProperty:Description', '-getItem:ProjectReference',
  ], { encoding: 'utf8', maxBuffer: 4 * 1024 * 1024 }));
  const description = evaluated.Properties.Description.trim();
  if (!description) throw new Error(`Missing <Description> in ${project}`);
  const dependencies = (evaluated.Items.ProjectReference ?? []).map(reference => {
    const name = names.get(resolve(reference.FullPath));
    if (!name) throw new Error(`Project reference outside the catalog: ${reference.FullPath}`);
    return name;
  });
  return { name: names.get(project), description, category, dependencies: [...new Set(dependencies)].sort() };
}).sort((a, b) => a.name.localeCompare(b.name, 'en'));
const output = JSON.stringify(catalog, null, 2) + '\n';
await mkdir(dirname(destination), { recursive: true });
// Avoid rewriting an identical resource on every build.
const previous = await readFile(destination, 'utf8').catch(error => {
  if (error.code !== 'ENOENT') throw error;
  return null;
});
if (previous !== output) await writeFile(destination, output);
