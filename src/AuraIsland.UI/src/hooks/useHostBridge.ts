import { useCallback, useEffect } from 'react';

declare global {
  interface Window {
    chrome?: {
      webview?: {
        postMessage: (message: unknown) => void;
        postMessageWithAdditionalObjects?: (message: unknown, additionalObjects: unknown[]) => void;
        addEventListener: (type: 'message', listener: (ev: { data: unknown }) => void) => void;
        removeEventListener: (type: 'message', listener: (ev: { data: unknown }) => void) => void;
      };
    };
  }
}

export interface HostMessage {
  type: string;
  payload: unknown;
}

export function postToHost(type: string, payload: unknown = {}): void {
  try {
    window.chrome?.webview?.postMessage({ type, payload });
  } catch {
    // Ignore when previewing outside WebView2
  }
}

export function postFilesToHost(files: File[]): void {
  try {
    const wv = window.chrome?.webview;
    if (wv?.postMessageWithAdditionalObjects && files.length > 0) {
      wv.postMessageWithAdditionalObjects({ type: 'shelf:dropFiles', payload: {} }, files);
    }
  } catch {
    // Ignore outside WebView2
  }
}

export function isWebViewHost(): boolean {
  return Boolean(window.chrome?.webview);
}

export function useHostEvents(handler: (msg: HostMessage) => void): void {
  const stableHandler = useCallback(
    (ev: { data: unknown }) => {
      try {
        const raw = typeof ev.data === 'string' ? JSON.parse(ev.data) : ev.data;
        if (raw && typeof raw === 'object' && 'type' in raw) {
          handler(raw as HostMessage);
        }
      } catch {
        // Ignore malformed messages
      }
    },
    [handler]
  );

  useEffect(() => {
    const wv = window.chrome?.webview;
    if (!wv) return;
    wv.addEventListener('message', stableHandler);
    return () => wv.removeEventListener('message', stableHandler);
  }, [stableHandler]);
}
