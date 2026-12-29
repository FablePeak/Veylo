import { beforeAll, beforeEach, expect, test, vi } from 'vitest';

const { native, listeners } = vi.hoisted(() => ({
  native: vi.fn(async () => ({ ok: true, rows: [] })),
  listeners: [] as ((message: unknown, sender: unknown, reply: (value: unknown) => void) => unknown)[],
}));
vi.mock('wxt/browser', () => ({
  browser: {
    commands: { onCommand: { addListener: vi.fn() } },
    tabs: { onRemoved: { addListener: vi.fn() } },
    runtime: { sendNativeMessage: native, onMessage: { addListener: (f: (typeof listeners)[number]) => listeners.push(f) } },
  },
}));
vi.mock('./i18n', () => ({ t: (key: string) => key }));

beforeAll(async () => {
  vi.stubGlobal('defineBackground', (main: () => void) => main);
  const { default: main } = await import('../entrypoints/background');
  (main as unknown as () => void)();
});
beforeEach(() => native.mockClear());

const url = 'https://example.com/shared/page.html';
const ask = (origin?: string) =>
  new Promise((reply) => listeners[0]!({ command: 'fill', query: 'a', url: 'https://claimed.test/' }, { url, origin, frameId: 1, tab: { id: 7 } }, reply));

test('a page is asked about by the address the browser gives', async () => {
  await ask('https://example.com');
  expect(native).toHaveBeenCalledWith(expect.any(String), expect.objectContaining({ command: 'fill', url }));
  await ask(undefined); // An older browser does not say.
  expect(native).toHaveBeenCalledTimes(2);
});

test('a sandboxed frame does not speak for the site of its address', async () => {
  expect(await ask('null')).toMatchObject({ ok: false });
  expect(native).not.toHaveBeenCalled();
});
