import { t } from './i18n';
import type { Reply } from './protocol';

/** Codes the native host returns when the app cannot be reached (see src/Veylo.Bridge). */
export const BRIDGE_DOWN_CODES = new Set(['app_not_running', 'connection_disabled']);

/** True when a reply means the extension cannot reach a live bridge (not “no logins for this site”). */
export function isBridgeDown(reply: Pick<Reply, 'ok' | 'code' | 'error'> | null | undefined): boolean {
  if (!reply || reply.ok) return false;
  if (reply.code && BRIDGE_DOWN_CODES.has(reply.code)) return true;
  // A reply without `code`: the English sentences that say the same.
  const msg = reply.error ?? '';
  return /isn't running/i.test(msg) || /turned off in Settings/i.test(msg);
}

/**
 * The note shown when the app cannot be reached.
 *
 * Known `code` values are translated here into the browser's language; the `error` text that comes with them is not
 * shown. Other failures (denied, no matches, …) use the app's `error` text, which is in the app's language.
 */
export function bridgeDownMessage(reply: Pick<Reply, 'error' | 'code'> | null | undefined): string {
  if (reply?.code === 'connection_disabled') return t('bridge.connectionDisabled');
  if (reply?.code === 'app_not_running') return t('bridge.appNotRunning');
  // Without `code`: whatever the host said.
  if (reply?.error) return reply.error;
  return t('bridge.appNotRunning');
}

/** Prefer a code-translated bridge-down note; otherwise the reply error or a localized fallback. */
export function replyErrorMessage(
  reply: Pick<Reply, 'error' | 'code'> | null | undefined,
  fallbackKey = 'unavailable',
): string {
  if (reply?.code && BRIDGE_DOWN_CODES.has(reply.code)) return bridgeDownMessage(reply);
  return reply?.error || t(fallbackKey);
}
