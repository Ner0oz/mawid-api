import { useState, type FormEvent } from 'react';
import { api, ApiError, type Prescription, type Visit, type Warning } from './api';
import { PressureAndSugar } from './Chart';
import { riyadhDate, useText } from './i18n';
import { Loaded, MedicineList, Problem, StatusTag, useAction, useLoad } from './ui';

export function Doctor({ onSwitch }: { onSwitch: () => void }) {
  const { t, pick, sample, time } = useText();
  const [date, setDate] = useState(() => riyadhDate());
  const [selected, setSelected] = useState<string>();
  const visits = useLoad(() => api.doctorDay(date), date);
  const visit = visits.data?.find((v) => v.appointment.id === selected) ?? visits.data?.[0];
  return (
    <main className="page">
      <div className="desk">
        <aside>
          <h1>{t('visits')}</h1>
          <label className="date">{t('day')}<input type="date" value={date} required onChange={(e) => e.target.value && setDate(e.target.value)} /></label>
          <Loaded from={visits}>
            {(list) => list.length === 0 ? <p className="quiet">{t('noVisitsDay')}</p> : (
              <ul className="list">{list.map((v) => (
                <li key={v.appointment.id}>
                  <button aria-current={v === visit ? 'true' : undefined} onClick={() => setSelected(v.appointment.id)}>
                    <span className="clock">{time(v.appointment.startsAtUtc)}</span>
                    <span><strong><bdi>{sample(v.patientName)}</bdi></strong><span className="block">{pick(v.appointment.serviceNameEn, v.appointment.serviceNameAr)}</span></span>
                  </button>
                </li>))}</ul>)}
          </Loaded>
        </aside>
        {visit ? <VisitDetail key={visit.appointment.id} visit={visit} onChange={visits.reload} onSwitch={onSwitch} /> : <p className="quiet empty">{t('chooseVisit')}</p>}
      </div>
    </main>
  );
}

function VisitDetail({ visit, onChange, onSwitch }: { visit: Visit; onChange: () => Promise<void>; onSwitch: () => void }) {
  const { t, day, time, pick, sample, comma } = useText();
  const { appointment } = visit;
  const { busy, error, run } = useAction();
  const open = appointment.status === 'Confirmed' || appointment.status === 'CheckedIn';
  const change = (status: 'CheckedIn' | 'Completed') => void run(async () => { await api.setStatus(appointment.id, status); await onChange(); });
  return (
    <article>
      <header className="patient">
        <div>
          <h2><bdi>{sample(visit.patientName)}</bdi></h2>
          <p>{day(appointment.startsAtUtc)}{comma}{time(appointment.startsAtUtc)}. {pick(appointment.serviceNameEn, appointment.serviceNameAr)}</p>
          <StatusTag status={appointment.status} />
        </div>
        {appointment.status === 'Confirmed' && <button className="main" disabled={busy} onClick={() => change('CheckedIn')}>{t('checkIn')}</button>}
        {appointment.status === 'CheckedIn' && <button className="main" disabled={busy} onClick={() => change('Completed')}>{t('complete')}</button>}
      </header>
      <Problem>{error}</Problem>
      {!open && <div className="closed"><h3>{t('visitOver')}</h3><p>{t('visitOverText')}</p></div>}
      {open && !appointment.sharesHealthRecord && (
        <div className="closed"><h3>{t('notShared')}</h3><p>{t('notSharedText')}</p><button className="plain" onClick={onSwitch}>{t('tryPatient')}</button></div>
      )}
      {open && appointment.sharesHealthRecord && <Record visitId={appointment.id} canPrescribe={appointment.status === 'CheckedIn'} />}
    </article>
  );
}

function Record({ visitId, canPrescribe }: { visitId: string; canPrescribe: boolean }) {
  const { t, comma } = useText();
  const record = useLoad(() => api.record(visitId), visitId);
  return (
    <Loaded from={record}>
      {(r) => {
        const conditions = [r.hasDiabetes && t('diabetes'), r.hasHighBp && t('highBp')].filter(Boolean).join(comma);
        return (
          <>
            <section>
              <h3>{t('record')}</h3>
              <dl className="facts">
                <div><dt>{t('height')}</dt><dd>{r.heightCm ? <bdi>{r.heightCm} cm</bdi> : '–'}</dd></div>
                <div><dt>{t('weight')}</dt><dd>{r.weightKg ? <bdi>{r.weightKg} kg</bdi> : '–'}</dd></div>
                <div><dt>{t('conditions')}</dt><dd>{conditions || t('none')}</dd></div>
              </dl>
            </section>
            <section><h3>{t('medicines')}</h3><MedicineList medicines={r.medications} /></section>
            <section>
              <h3>{t('prescribe')}</h3>
              {canPrescribe ? <Prescribe visitId={visitId} onSaved={record.reload} /> : <p className="quiet">{t('prescribeWait')}</p>}
            </section>
            <PressureAndSugar pressure={r.bloodPressure} sugar={r.bloodSugar} />
          </>
        );
      }}
    </Loaded>
  );
}

// The medicines in MedLog's sample interaction list.
const KNOWN = ['Aspirin', 'Calcium carbonate', 'Clarithromycin', 'Ibuprofen', 'Levothyroxine', 'Lisinopril', 'Metformin', 'Nitroglycerin',
  'Paracetamol', 'Sildenafil', 'Simvastatin', 'Spironolactone', 'Warfarin'];
const TIMES = ['08:00', '13:00', '18:00', '21:00'];

function Prescribe({ visitId, onSaved }: { visitId: string; onSaved: () => Promise<void> }) {
  const { t, sample } = useText();
  const [name, setName] = useState('Aspirin');
  const [dosage, setDosage] = useState('100 mg');
  const [instructions, setInstructions] = useState('');
  const [times, setTimes] = useState(['08:00']);
  const [ongoing, setOngoing] = useState(false);
  const [days, setDays] = useState('7');
  const [stop, setStop] = useState<{ warnings: Warning[]; notChecked: string[] } | null>(null);
  const [saved, setSaved] = useState(false);
  const { busy, error, run } = useAction();

  // Accepting covers exactly what was checked, so any change asks again.
  const edit = <T,>(set: (value: T) => void) => (value: T) => { set(value); setStop(null); setSaved(false); };

  const send = (acceptWarnings: boolean) => void run(async () => {
    setSaved(false);
    const prescription: Prescription = {
      name: name.trim(), dosage: dosage.trim(), instructions: instructions.trim() || null, times, days: ongoing ? null : Number(days), acceptWarnings,
    };
    try {
      await api.prescribe(visitId, prescription);
    } catch (e) {
      if (e instanceof ApiError && Array.isArray(e.body.warnings)) {
        setStop({ warnings: e.body.warnings as Warning[], notChecked: (e.body.notChecked ?? []) as string[] });
        return;
      }
      throw e;
    }
    setStop(null);
    setSaved(true);
    await onSaved();
  });

  return (
    <form className="prescribe" onSubmit={(e: FormEvent) => { e.preventDefault(); send(false); }}>
      <label>{t('medicine')}<input dir="auto" list="known-medicines" value={name} required maxLength={200} onChange={(e) => edit(setName)(e.target.value)} /></label>
      <datalist id="known-medicines">{KNOWN.map((k) => <option key={k} value={k} />)}</datalist>
      <label>{t('dosage')}<input dir="auto" value={dosage} required maxLength={100} onChange={(e) => edit(setDosage)(e.target.value)} /></label>
      <fieldset>
        <legend>{t('times')}</legend>
        <div className="chips">{TIMES.map((x) => (
          <button type="button" key={x} aria-pressed={times.includes(x)}
            onClick={() => edit(setTimes)(times.includes(x) ? times.filter((y) => y !== x) : [...times, x].sort())}>{x}</button>))}</div>
      </fieldset>
      <div className="length">
        <label>{t('days')}<input type="number" inputMode="numeric" min={1} max={90} required={!ongoing} disabled={ongoing} value={days} onChange={(e) => edit(setDays)(e.target.value)} /></label>
        <label className="tick"><input type="checkbox" checked={ongoing} onChange={(e) => edit(setOngoing)(e.target.checked)} />{t('ongoingTick')}</label>
      </div>
      <label className="wide">{t('instructions')}<input dir="auto" value={instructions} maxLength={500} onChange={(e) => edit(setInstructions)(e.target.value)} /></label>
      {!stop && <button className="main" disabled={busy || times.length === 0}>{t('checkSave')}</button>}
      {stop && (
        <div className="stop wide" role="alert">
          <h4>{t('warnTitle')}</h4>
          <ul>
            {stop.warnings.map((w, i) => (
              <li key={i}><strong>{t(w.severity === 'high' ? 'severityHigh' : w.severity === 'moderate' ? 'severityModerate' : 'severityLow')}: <bdi>{name} + {w.with}</bdi></strong>
                {w.summary && <span className="block" dir="auto">{sample(w.summary)}</span>}</li>))}
            {stop.notChecked.length > 0 && <li>{t('notChecked')} <bdi>{stop.notChecked.join(', ')}</bdi></li>}
          </ul>
          <p>{t('nothingSaved')}</p>
          <button type="button" className="plain" onClick={() => setStop(null)}>{t('change')}</button>
          <button type="button" className="danger" disabled={busy} onClick={() => send(true)}>{t('anyway')}</button>
        </div>
      )}
      {saved && <p className="notice good wide" role="status">{t('prescribed')}</p>}
      <Problem>{error}</Problem>
    </form>
  );
}
