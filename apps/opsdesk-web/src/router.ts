import { useSyncExternalStore } from 'react';

export type Route =
  | { name: 'login' }
  | { name: 'dashboard' }
  | { name: 'tickets' }
  | { name: 'ticket-detail'; id: string }
  | { name: 'approvals' }
  | { name: 'reports' }
  | { name: 'not-found'; path: string };

/** 极简 hash 路由：无需改后端路由，静态托管在 /app/ 下即可直接刷新。 */
export function parseHash(hash: string): Route {
  const raw = hash.replace(/^#/, '');
  const path = raw.length === 0 ? '/dashboard' : raw;
  const segments = path.split('?')[0].split('/').filter(Boolean);
  if (segments.length === 0) {
    return { name: 'dashboard' };
  }
  switch (segments[0]) {
    case 'login':
      return { name: 'login' };
    case 'dashboard':
      return segments.length === 1 ? { name: 'dashboard' } : { name: 'not-found', path };
    case 'tickets':
      if (segments.length === 1) {
        return { name: 'tickets' };
      }
      if (segments.length === 2) {
        return { name: 'ticket-detail', id: decodeURIComponent(segments[1]) };
      }
      return { name: 'not-found', path };
    case 'approvals':
      return segments.length === 1 ? { name: 'approvals' } : { name: 'not-found', path };
    case 'reports':
      return segments.length === 1 ? { name: 'reports' } : { name: 'not-found', path };
    default:
      return { name: 'not-found', path };
  }
}

export function navigate(path: string): void {
  const target = path.startsWith('/') ? path : `/${path}`;
  if (window.location.hash !== `#${target}`) {
    window.location.hash = target;
  }
}

export function ticketPath(id: string): string {
  return `/tickets/${encodeURIComponent(id)}`;
}

function subscribe(onStoreChange: () => void): () => void {
  window.addEventListener('hashchange', onStoreChange);
  return () => window.removeEventListener('hashchange', onStoreChange);
}

function getSnapshot(): string {
  return window.location.hash;
}

export function useHashRoute(): { route: Route; hash: string } {
  const hash = useSyncExternalStore(subscribe, getSnapshot, getSnapshot);
  return { route: parseHash(hash), hash };
}
