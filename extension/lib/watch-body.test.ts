// @vitest-environment jsdom
import { expect, it } from 'vitest';
import { watchBody } from './watch-body';

it('moves the overlay once when a page replaces its body synchronously', async () => {
  const original = document.body;
  const host = document.createElement('veylo-overlay');
  const events: string[] = [];
  const stop = watchBody({
    mount() {
      events.push('mount');
      document.body.append(host);
    },
    remove() {
      events.push('remove');
      host.remove();
    },
  });
  try {
    const replacement = document.createElement('body');
    original.replaceWith(replacement);
    await Promise.resolve();
    expect(host.parentElement).toBe(replacement);
    replacement.append(document.createElement('form'));
    await Promise.resolve();
    expect(events).toEqual(['mount', 'remove', 'mount']);
    stop();
    replacement.replaceWith(original);
    await Promise.resolve();
    expect(host.parentElement).toBe(replacement);
  } finally {
    stop();
    host.remove();
    document.body = original;
  }
});

it('waits for a missing body and unmounts during a gap between bodies', async () => {
  const original = document.body;
  original.remove();
  const host = document.createElement('veylo-overlay');
  const stop = watchBody({ mount: () => document.body.append(host), remove: () => host.remove() });
  try {
    expect(host.parentElement).toBeNull();
    document.body = original;
    await Promise.resolve();
    expect(host.parentElement).toBe(original);
    original.remove();
    await Promise.resolve();
    expect(host.parentElement).toBeNull();
  } finally {
    stop();
    host.remove();
    document.body = original;
  }
});
