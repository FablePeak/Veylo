// Veylo content script: the vault fill overlay, generate on sign-up / change-password fields, and save.
import { render } from 'solid-js/web';
import { adoptShadowStyles, pinOverlayHost, pinToTopLayer } from '../../lib/overlay-layout';
import { watchForSubmits } from '../../lib/save';
import { watchSignInWith } from '../../lib/sign-in-with';
import GenerateOverlay from './GenerateOverlay';
import Overlay from './Overlay';
import SavePrompt from './SavePrompt';
import './overlay.css';

export default defineContentScript({
  matches: ['https://*/*', 'http://*/*'],
  allFrames: true,
  runAt: 'document_idle',
  // The overlay lives in a closed shadow root, so page styles can't touch it and ours don't leak out.
  cssInjectionMode: 'ui',

  async main(ctx) {
    watchForSubmits();
    watchSignInWith();
    const ui = await createShadowRootUi(ctx, {
      name: 'veylo-overlay',
      position: 'overlay',
      zIndex: 2147483647,
      // String selector (not Element) so autoMount can watch for body appearing / being replaced.
      anchor: 'body',
      mode: 'closed',
      onMount: (container) => {
        const dispose = render(
          () => (
            <>
              <Overlay />
              <GenerateOverlay />
              {/* One save card per tab, in the top frame; the background pings it whichever frame typed the login. */}
              {window === window.top && <SavePrompt />}
            </>
          ),
          container,
        );
        // After WXT's applyPosition: force a viewport-sized host, so that absolute menus are placed on
        // the field. Pin on every mount/remount (autoMount), not only once after createShadowRootUi.
        const root = container.getRootNode();
        const host = root instanceof ShadowRoot ? (root.host as HTMLElement) : null;
        if (host) pinOverlayHost(host, container);
        const unpin = host ? pinToTopLayer(host) : undefined;
        return () => {
          unpin?.();
          dispose();
        };
      },
      onRemove: (dispose) => dispose?.(),
    });
    // Adopt WXT's shadow styles via CSSOM before mounting so that a strict style-src CSP doesn't block them or log
    // a violation.
    adoptShadowStyles(ui.shadow);
    // One-shot mount() throws when body is missing at idle, and never remounts after SPA body swaps
    // (#182). autoMount waits for the anchor and remounts when it is removed/re-added.
    ui.autoMount();
  },
});
