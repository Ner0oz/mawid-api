import '@fontsource-variable/readex-pro';
import './styles.css';
import { StrictMode, useEffect, useMemo, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { ApiError, loadSession, startSession, wakeUp, type Role } from './api';
import { Doctor } from './Doctor';
import { createTranslator, LanguageContext, type Lang } from './i18n';
import { Landing } from './Landing';
import { Patient } from './Patient';
import { describe, sessionEnded } from './ui';

type View = Role | 'home';

const readView = (): View => {
  const name = location.hash.replace('#/', '');
  return (name === 'patient' || name === 'doctor') && loadSession() ? name : 'home';
};

function App() {
  const [lang, setLang] = useState<Lang>(() => (localStorage.getItem('mawid-lang') === 'ar' ? 'ar' : 'en'));
  const [view, setView] = useState<View>(readView);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const text = useMemo(() => createTranslator(lang), [lang]);
  const { t } = text;

  useEffect(() => {
    document.documentElement.lang = lang;
    document.documentElement.dir = lang === 'ar' ? 'rtl' : 'ltr';
    localStorage.setItem('mawid-lang', lang);
  }, [lang]);

  useEffect(() => {
    const follow = () => { setView(readView()); scrollTo(0, 0); };
    addEventListener('hashchange', follow);
    return () => removeEventListener('hashchange', follow);
  }, []);

  useEffect(() => void wakeUp(), []);

  useEffect(() => {
    sessionEnded.notify = () => { setError(t('ended')); location.hash = '#/'; };
  }, [t]);

  const go = async (role: Role) => {
    if (busy) return;
    setError(null);
    if (!loadSession()) {
      setBusy(true);
      try {
        await startSession();
      } catch (e) {
        setError(e instanceof ApiError && e.status === 429 ? t('busy') : describe(e, t));
        return;
      } finally {
        setBusy(false);
      }
    }
    location.hash = `#/${role}`;
  };

  return (
    <LanguageContext value={text}>
      <header className={view === 'home' ? 'top over' : 'top'}>
        <a className="brand" href="#/" aria-label={t('home')}>
          <svg viewBox="0 0 32 32" aria-hidden="true"><path d="M12 5h8v7h7v8h-7v7h-8v-7H5v-8h7z" /></svg>Mawid + MedLog
        </a>
        {view !== 'home' && (
          <div className="roles" role="group" aria-label={t('viewAs')}>
            {(['patient', 'doctor'] as const).map((r) => <button key={r} aria-pressed={view === r} onClick={() => void go(r)}>{t(r)}</button>)}
          </div>
        )}
        <button className="lang" lang={lang === 'en' ? 'ar' : 'en'} onClick={() => setLang(lang === 'en' ? 'ar' : 'en')}>{t('language')}</button>
      </header>
      {view === 'home' && <Landing onTry={(r) => void go(r)} busy={busy} error={error} />}
      {view === 'patient' && <Patient />}
      {view === 'doctor' && <Doctor onSwitch={() => void go('patient')} />}
    </LanguageContext>
  );
}

createRoot(document.getElementById('root')!).render(<StrictMode><App /></StrictMode>);
