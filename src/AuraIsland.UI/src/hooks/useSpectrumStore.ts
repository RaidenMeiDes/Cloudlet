import { useSyncExternalStore } from 'react';

const EMPTY_BANDS: number[] = [];

let currentBands: number[] = EMPTY_BANDS;
const listeners = new Set<() => void>();

export function emitSpectrum(bands: number[]): void {
  currentBands = Array.isArray(bands) ? bands : EMPTY_BANDS;
  listeners.forEach((listener) => listener());
}

function subscribe(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

function getSnapshot(): number[] {
  return currentBands;
}

export function useSpectrum(): number[] {
  return useSyncExternalStore(subscribe, getSnapshot, getSnapshot);
}
