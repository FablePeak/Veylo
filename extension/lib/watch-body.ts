/** WXT autoMount checks whether a body exists. A single replaceWith keeps that true throughout the swap. */
export function watchBody(ui: { mount(): void; remove(): void }): () => void {
  let body: HTMLBodyElement | null = null;
  let root: Element | null = null;
  const observer = new MutationObserver(sync);

  function sync() {
    // Watch only the direct children of the document and html, avoiding mutations inside the page.
    if (root !== document.documentElement) {
      root = document.documentElement;
      observer.disconnect();
      observer.observe(document, { childList: true });
      if (root) observer.observe(root, { childList: true });
    }
    const next = document.querySelector('body');
    if (body === next) return;
    if (body) ui.remove();
    body = next;
    if (body) ui.mount();
  }

  sync();
  return () => observer.disconnect();
}
