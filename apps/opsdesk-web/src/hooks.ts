import { useCallback, useEffect, useState } from 'react';
import { api, type TicketDetailDto, type TicketDto } from './api';

export type LoadStatus = 'loading' | 'ready' | 'error';

export function useTickets() {
  const [status, setStatus] = useState<LoadStatus>('loading');
  const [tickets, setTickets] = useState<TicketDto[]>([]);
  const [error, setError] = useState<unknown>(null);
  const [nonce, setNonce] = useState(0);

  const reload = useCallback(() => setNonce((n) => n + 1), []);

  useEffect(() => {
    const controller = new AbortController();
    let active = true;
    setStatus('loading');
    setError(null);
    api
      .getTickets(controller.signal)
      .then((data) => {
        if (active) {
          setTickets(data);
          setStatus('ready');
        }
      })
      .catch((err: unknown) => {
        if (!active || (err instanceof DOMException && err.name === 'AbortError')) {
          return;
        }
        setError(err);
        setStatus('error');
      });
    return () => {
      active = false;
      controller.abort();
    };
  }, [nonce]);

  return { status, tickets, error, reload };
}

export function useTicketDetail(id: string) {
  const [status, setStatus] = useState<LoadStatus>('loading');
  const [detail, setDetail] = useState<TicketDetailDto | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [nonce, setNonce] = useState(0);

  const reload = useCallback(() => setNonce((n) => n + 1), []);
  const updateDetail = useCallback((next: TicketDetailDto) => {
    setDetail(next);
    setStatus('ready');
    setError(null);
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    let active = true;
    setStatus('loading');
    setError(null);
    api
      .getTicket(id, controller.signal)
      .then((data) => {
        if (active) {
          setDetail(data);
          setStatus('ready');
        }
      })
      .catch((err: unknown) => {
        if (!active || (err instanceof DOMException && err.name === 'AbortError')) {
          return;
        }
        setDetail(null);
        setError(err);
        setStatus('error');
      });
    return () => {
      active = false;
      controller.abort();
    };
  }, [id, nonce]);

  return { status, detail, error, reload, updateDetail };
}
