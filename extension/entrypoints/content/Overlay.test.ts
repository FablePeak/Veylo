// @vitest-environment jsdom
import { createComponent, render } from 'solid-js/web';
import { afterEach, describe, expect, it, vi } from 'vitest';

const app = vi.hoisted(() => ({ autoShow: true, unlocked: true, requests: [] as Record<string, unknown>[] }));
vi.mock('../../lib/send', () => ({
  send: vi.fn(async (request: Record<string, unknown>) => {
    app.requests.push(request);
    if (request.command === 'fill') return { ok: true, username: 'me@example.com', password: 'made-up' };
    if (!app.unlocked) return { ok: false, code: 'vault_locked', error: 'locked', autoShow: app.autoShow };
    return { ok: true, autoShow: app.autoShow, rows: [{ id: 'a', name: 'Mail', detail: 'me@example.com' }, { id: 'b', name: 'Mail 2' }] };
  }),
}));
vi.stubGlobal('browser', { runtime: { id: 'veylo', onMessage: { addListener: vi.fn(), removeListener: vi.fn() } } });
const { default: Overlay } = await import('./Overlay');

HTMLElement.prototype.getBoundingClientRect = function () {
  return new DOMRect(0, 200, 300, 40);
};
const tick = (ms = 5) => new Promise((r) => setTimeout(r, ms));
let dispose: (() => void) | undefined;
const mount = async (autofocus = false) => {
  document.body.innerHTML = '<form><input type=email name=u><input type=password name=p></form><input name=other id=other type=checkbox>';
  const host = document.createElement('div');
  document.body.append(host);
  if (autofocus) field('u').focus();
  dispose = render(() => createComponent(Overlay, {}), host);
  await tick();
  return host;
};
const field = (name: string) => document.querySelector<HTMLInputElement>(`[name=${name}]`)!;
const rows = (host: Element) => host.querySelectorAll('.menu .row').length;
afterEach(() => {
  dispose?.();
  document.body.innerHTML = '';
  Object.assign(app, { autoShow: true, unlocked: true, requests: [] });
});

describe('Overlay when a login field takes focus', () => {
  it('shows the logins without asking the app to come to the front, and closes when focus leaves', async () => {
    const host = await mount();
    expect(rows(host)).toBe(0);
    field('u').focus();
    await tick();
    expect(rows(host)).toBe(2);
    expect(host.querySelector('.row[data-active="true"]')).toBeNull();
    expect(app.requests).toEqual([{ command: 'match', codes: false, reveal: false, silent: true }]);
    field('other').focus();
    await tick();
    expect(rows(host)).toBe(0);
  });

  it('shows them for a field that had the focus from the start', async () => {
    expect(rows(await mount(true))).toBe(2);
  });

  it('shows nothing when the setting is off, and follows it when it is turned on', async () => {
    app.autoShow = false;
    const host = await mount();
    field('u').focus();
    await tick();
    expect(rows(host)).toBe(0);
    app.autoShow = true;
    field('p').focus();
    await tick();
    expect(rows(host)).toBe(2);
  });

  it('shows nothing while the vault is locked', async () => {
    app.unlocked = false;
    const host = await mount();
    field('u').focus();
    await tick();
    expect(host.querySelector('.menu')).toBeNull();
  });

  it('stays closed after a fill, also when the page changes', async () => {
    const host = await mount();
    field('u').focus();
    await tick();
    host.querySelector<HTMLElement>('.row')!.click();
    await tick();
    expect(field('p').value).toBe('made-up');
    document.body.append(document.createElement('p'));
    await tick(300); // the page is looked at again after a change
    expect(rows(host)).toBe(0);
    expect(app.requests.filter((request) => request.command === 'match')).toHaveLength(1);
  });
});

describe('Overlay on a sign-in that asks for the password on its next step', () => {
  const twoSteps = async () => {
    document.body.innerHTML =
      '<form><input type=email name=u autocomplete="username webauthn"><input type=password name=p style="display:none"><input type=submit value=Next></form>';
    const host = document.createElement('div');
    document.body.append(host);
    dispose = render(() => createComponent(Overlay, {}), host);
    field('u').focus();
    await tick();
    return host;
  };

  it('shows the logins on the username field and fills only the username', async () => {
    const host = await twoSteps();
    expect(host.querySelectorAll('.key')).toHaveLength(1);
    expect(rows(host)).toBe(2);
    host.querySelector<HTMLElement>('.row')!.click();
    await tick();
    expect(field('u').value).toBe('me@example.com');
    expect(field('p').value).toBe('');
    // The one-time code is copied with the password, not before it.
    expect(app.requests.at(-1)).toMatchObject({ command: 'fill', query: 'a', copyTotp: false });
  });

  it('offers the password once the page shows its field', async () => {
    const host = await twoSteps();
    host.querySelector<HTMLElement>('.row')!.click();
    await tick(450); // the fill has let go of the focus
    field('u').style.display = 'none';
    field('p').style.display = '';
    field('p').focus();
    await tick(300);
    expect(rows(host)).toBe(2);
    host.querySelector<HTMLElement>('.row')!.click();
    await tick();
    expect(field('p').value).toBe('made-up');
    expect(app.requests.at(-1)).toMatchObject({ command: 'fill', copyTotp: true });
  });
});

const keys = async (html: string) => {
  document.body.innerHTML = html;
  const host = document.createElement('div');
  document.body.append(host);
  dispose = render(() => createComponent(Overlay, {}), host);
  await tick();
  const count = host.querySelectorAll('.key').length;
  dispose();
  dispose = undefined;
  return count;
};

it('leaves sign-up fields to the generate overlay and still offers vault fill on a login', async () => {
  expect(await keys(`<form><input name=user><input type=password name=pass><button type=submit>Sign up</button></form>`)).toBe(0);
  expect(await keys(`<form><input name=user><input type=password name=pass><button type=submit>Log in</button></form>`)).toBe(2);
});
