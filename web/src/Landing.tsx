import type { Role } from './api';
import { useEffect, useState } from 'react';
import { useText } from './i18n';
import { Problem } from './ui';

const GITHUB = 'https://github.com/Ner0oz';
const PHONE_APP = 'https://mawid-medlog-app.onrender.com';

export function Landing({ onTry, busy, error }: { onTry: (role: Role) => void; busy: boolean; error: string | null }) {
  const { t } = useText();
  // Starting is quick once both servers are awake, so a longer wait gets an explanation.
  const [slow, setSlow] = useState(false);
  useEffect(() => {
    if (!busy) return;
    const timer = setTimeout(() => setSlow(true), 3000);
    return () => { clearTimeout(timer); setSlow(false); };
  }, [busy]);
  return (
    <main className="landing">
      <section className="hero">
        <div className="words">
          <h1>{t('title')}</h1>
          <p>{t('intro')}</p>
          <div className="actions">
            <button className="main" disabled={busy} onClick={() => onTry('patient')}>{t('tryPatient')}</button>
            <button className="other" disabled={busy} onClick={() => onTry('doctor')}>{t('tryDoctor')}</button>
          </div>
          <p className="small" role="status">{t(!busy ? 'noSignup' : slow ? 'waking' : 'starting')}</p>
          <Problem>{error}</Problem>
        </div>
        <PillBox />
      </section>
      <section className="band">
        <h2>{t('systems')}</h2>
        <div className="pair">
          <div><h3>Mawid <span lang="ar">موعد</span></h3><p>{t('mawidIs')}</p><a href={`${GITHUB}/mawid-api`}>{t('code')}</a></div>
          <div><h3>MedLog</h3><p>{t('medlogIs')}</p><p><a href={PHONE_APP}>{t('phoneApp')}</a></p><a href={`${GITHUB}/Medlog`}>{t('code')}</a></div>
        </div>
      </section>
      <section className="band tryout">
        <h2>{t('worth')}</h2>
        <ul><li>{t('worth1')}</li><li>{t('worth2')}</li><li>{t('worth3')}</li></ul>
      </section>
      <section className="band">
        <h2>{t('built')}</h2>
        <p className="lead">{t('builtText')}</p>
        <p className="quiet">{t('credit')}</p>
        <p className="quiet">{t('madeUp')}</p>
      </section>
    </main>
  );
}

const DAYS = [['Sun', 'أحد'], ['Mon', 'إثنين'], ['Tue', 'ثلاثاء'], ['Wed', 'أربعاء'], ['Thu', 'خميس'], ['Fri', 'جمعة'], ['Sat', 'سبت']];

/** A weekly pill box, lit from the top left. Two days are done, today is open, and the rest are full. */
function PillBox() {
  const { t, lang } = useText();
  const order = lang === 'ar' ? [6, 5, 4, 3, 2, 1, 0] : [0, 1, 2, 3, 4, 5, 6];
  return (
    <svg className="pillbox" viewBox="0 0 760 420" role="img" aria-label={t('pillbox')}>
      <defs>
        <linearGradient id="lid" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stopColor="#cfe9ff" stopOpacity=".95" /><stop offset="1" stopColor="#7fc0f2" stopOpacity=".9" /></linearGradient>
        <linearGradient id="case" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stopColor="#ffffff" /><stop offset="1" stopColor="#d7e6f3" /></linearGradient>
      </defs>
      <path d="M44 352 L716 352 L752 398 L88 398 Z" fill="#073f73" opacity=".55" />
      <rect x="20" y="168" width="720" height="190" rx="26" fill="url(#case)" />
      <path d="M20 316 h720 v16 a26 26 0 0 1 -26 26 h-668 a26 26 0 0 1 -26 -26 z" fill="#b4cde2" />
      {order.map((day, slot) => {
        const x = 34 + slot * 99;
        const open = day === 2;
        const empty = day < 2;
        return (
          <g key={day}>
            <rect x={x} y="184" width="92" height="118" rx="14" fill="#0a4f8c" />
            <path d={`M${x} 198 a14 14 0 0 1 14 -14 h64 a14 14 0 0 1 14 14 v10 h-92 z`} fill="#073f73" />
            {!empty && <Pills x={x} />}
            {open
              ? <>
                  <path d={`M${x + 2} 182 L${x + 12} 66 a12 12 0 0 1 12 -11 h48 a12 12 0 0 1 12 11 L${x + 90} 182 Z`} fill="url(#lid)" />
                  <path d={`M${x + 24} 72 h26 l-14 94 h-22 z`} fill="#fff" opacity=".45" />
                </>
              : <>
                  <rect x={x} y="184" width="92" height="118" rx="14" fill="url(#lid)" opacity={empty ? 0.5 : 0.62} />
                  <path d={`M${x + 12} 194 h30 l-22 98 h-8 a10 10 0 0 1 -8 -10 z`} fill="#fff" opacity=".35" />
                </>}
            <text x={x + 46} y="343" textAnchor="middle">{DAYS[day][lang === 'ar' ? 1 : 0]}</text>
          </g>
        );
      })}
    </svg>
  );
}

const Pills = ({ x }: { x: number }) => (
  <g>
    <g transform={`rotate(-28 ${x + 36} 246)`}>
      <rect x={x + 12} y="236" width="50" height="21" rx="10.5" fill="#fff" />
      <path d={`M${x + 37} 236 h14.5 a10.5 10.5 0 0 1 0 21 h-14.5 z`} fill="#ff6b4a" />
      <rect x={x + 18} y="239" width="38" height="4" rx="2" fill="#fff" opacity=".7" />
    </g>
    <circle cx={x + 62} cy="272" r="16" fill="#ffd34d" />
    <path d={`M${x + 50} 283 a16 16 0 0 0 28 -13 a18 18 0 0 1 -28 13`} fill="#e3a91c" />
    <path d={`M${x + 53} 266 l18 12`} stroke="#c98f0c" strokeWidth="2.5" />
    <circle cx={x + 26} cy="282" r="11" fill="#fff" />
    <path d={`M${x + 17} 289 a11 11 0 0 0 20 -8 a13 13 0 0 1 -20 8`} fill="#c3d5e5" />
  </g>
);
