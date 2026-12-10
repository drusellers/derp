import { request, type FullConfig } from '@playwright/test';
import { mkdirSync } from 'node:fs';
import { dirname, resolve } from 'node:path';

export const disposablePassword = process.env.DERP_BROWSER_PASSWORD ?? 'Disposable browser test password only';
export function browserAuthenticationState(): string | undefined {
  return process.env.DERP_BROWSER_NO_SERVER === '1' ? undefined
    : resolve('test-results', process.env.DERP_BROWSER_LANE ?? 'all', 'authentication.json');
}

// Explicit real login, never a host-side auth bypass. Disposable databases only.
export default async function authenticate(_config: FullConfig) {
  const state = browserAuthenticationState();
  if (!state) return;
  if (process.env.DERP_BROWSER_DISPOSABLE !== '1' || !process.env.ConnectionStrings__Derp)
    throw new Error('Browser authentication setup requires an explicitly disposable migrated database.');
  const client = await request.newContext({ baseURL: 'http://127.0.0.1:5278' });
  async function submit(path: string, values: Record<string, string>) {
    const page = await client.get(path);
    const html = await page.text();
    const token = html.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/)?.[1];
    if (!token) throw new Error('Authentication form unavailable: ' + path);
    return client.post(path, { form: { ...values, __RequestVerificationToken: token }, maxRedirects: 0 });
  }
  try {
    const status = await client.get('/api/status');
    const lifecycle = status.status() === 401 || status.status() === 503 ? await status.json() : null;
    if (status.status() !== 401 && lifecycle?.code !== 'engine_setup_required')
      throw new Error('Authentication readiness rejected: ' + status.status() + ' ' + (lifecycle?.code ?? 'unexpected response'));
    if (lifecycle?.code === 'engine_setup_required') {
      const initialized = await submit('/authentication/setup', { Password: disposablePassword, Confirmation: disposablePassword });
      if (initialized.status() !== 302) throw new Error('Disposable authentication initialization failed.');
    }
    const login = await submit('/authentication/login', { UserName: 'sa', Password: disposablePassword });
    if (login.status() !== 302) throw new Error('Disposable browser login failed; never reset an existing password implicitly.');
    mkdirSync(dirname(state), { recursive: true });
    await client.storageState({ path: state });
  } finally { await client.dispose(); }
}
