import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { ApiError, SessionEnded, type Medicine, type Status } from './api';
import { useText, type Translator } from './i18n';

/** Set by App: sends the visitor back to the start when the demo is over. */
export const sessionEnded = { notify: () => {} };

export function describe(error: unknown, { t, problem }: Translator): string {
  if (error instanceof SessionEnded) {
    sessionEnded.notify();
    return t('ended');
  }
  return error instanceof ApiError ? problem(error.message) : t('offline');
}

/** The server runs without MedLog, so trying again can't help. */
const isRecordsOff = (error: unknown) => error instanceof ApiError && error.body.reason === 'notConfigured';

/** Loads data when the page opens or `key` changes. Answers to an older request are ignored. */
export function useLoad<T>(load: () => Promise<T>, key: string) {
  const text = useText();
  const [state, setState] = useState<{ key: string; data?: T; error?: string; recordsOff?: boolean }>({ key });
  const latest = useRef(0);
  const loader = useRef(load);
  loader.current = load;

  const reload = useCallback(async () => {
    const request = ++latest.current;
    try {
      const data = await loader.current();
      if (request === latest.current) setState({ key, data });
    } catch (e) {
      if (request === latest.current) setState({ key, error: describe(e, text), recordsOff: isRecordsOff(e) });
    }
  }, [key, text]);

  useEffect(() => {
    void reload();
    return () => { latest.current++; };
  }, [reload]);

  // While another key loads, the old data must not show under the new heading.
  const current: typeof state = state.key === key ? state : { key };
  return { data: current.data, error: current.error, recordsOff: current.recordsOff, reload };
}

/** Runs one action at a time and keeps its error message. */
export function useAction() {
  const text = useText();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const run = async (action: () => Promise<void>) => {
    if (busy) return;
    setBusy(true);
    setError(null);
    try {
      await action();
    } catch (e) {
      setError(describe(e, text));
    } finally {
      setBusy(false);
    }
  };
  return { busy, error, run };
}

type Loading<T> = { data?: T; error?: string; recordsOff?: boolean; reload: () => void };

export function Loaded<T>({ from, children }: { from: Loading<T>; children: (data: T) => ReactNode }) {
  const { t } = useText();
  if (from.recordsOff) return <div className="closed" role="status"><h3>{t('recordsOff')}</h3><p>{t('recordsOffText')}</p></div>;
  if (from.error) return <div className="notice bad" role="alert">{from.error} <button className="link" onClick={from.reload}>{t('retry')}</button></div>;
  if (from.data === undefined) return <p className="quiet" role="status">{t('loading')}</p>;
  return children(from.data);
}

export const Problem = ({ children }: { children: string | null }) => children && <p className="notice bad" role="alert">{children}</p>;

export const StatusTag = ({ status }: { status: Status }) => <span className={`tag ${status}`}>{useText().t(status)}</span>;

export function MedicineList({ medicines }: { medicines: Medicine[] }) {
  const { t, sample, shortDay } = useText();
  if (medicines.length === 0) return <p className="quiet">{t('noMedicines')}</p>;
  return (
    <ul className="rows">
      {medicines.map((m) => (
        <li key={m.name}>
          <div>
            <strong><bdi>{m.name}</bdi></strong> <bdi>{m.dosage}</bdi>
            {m.instructions && <span className="quiet block"><bdi>{sample(m.instructions)}</bdi></span>}
            {m.prescribedBy && <span className="quiet block">{t('prescribedBy')} <bdi>{sample(m.prescribedBy)}</bdi></span>}
          </div>
          <div className="end quiet">
            {m.times && m.times.length > 0 && <span className="block">{m.times.join(' · ')}</span>}
            {m.endDate ? `${t('until')} ${shortDay(m.endDate)}` : t('ongoing')}
          </div>
        </li>
      ))}
    </ul>
  );
}
